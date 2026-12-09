using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// F02-03 / F02-07: the tablet's USB responses as the agent builds them in production (<see cref="PilotApi.FromServices"/>
/// behind the real <see cref="RequestGate"/>), on real sockets, with sentinel values planted in every source. A sentinel
/// must never appear in a complete HTTP body or SSE stream; control assertions prove each sentinel is really in the source.
/// </summary>
public sealed class PilotApiWiringTests : IAsyncLifetime
{
    private const string UsbKey = "usb-key-0123456789abcdef0123456789abcdef";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pb-pilot-api-" + Guid.NewGuid().ToString("N"));
    private ConfigStore _store = null!;
    private SessionMonitor _sessions = null!;
    private SystemMonitor _system = null!;
    private UsbLink _usb = null!;
    private PilotApi _api = null!;
    private WebApplication? _app;
    private X509Certificate2? _cert;
    private HttpClient _http = null!;
    private int _local, _usbPort;

    private const string ConfigJson = """
    {
      "lan": { "enabled": true, "token": "SENTINEL_LAN_TOKEN", "webhookToken": "SENTINEL_WEBHOOK_TOKEN" },
      "mqtt": { "enabled": true, "password": "SENTINEL_MQTT_PASSWORD" },
      "shortcuts": [ { "id": "sc1", "label": "SENTINEL_SHORTCUT_LABEL", "cmd": "SENTINEL_SHORTCUT_CMD" } ],
      "rules": [ { "id": "r1", "name": "SENTINEL_RULE_NAME", "when": "always", "then": "notify" } ],
      "pages": [ { "id": "p1", "title": "Desk", "enabled": true, "widgets": [
          { "id": "w1", "type": "clock", "x": 0, "y": 0, "w": 3, "h": 2, "options": { "status": false, "date": true, "align": "center", "weather": true, "style": "digital", "note": "SENTINEL_LONG_", "title": "SENTINEL_OPT_TITLE", "url": "https://SENTINEL_PRIVATE_URL/x", "path": "C:/SENTINEL_OPT_PATH", "apiKey": "SENTINEL_KEY" } },
          { "id": "w2", "type": "weather", "x": 3, "y": 0, "w": 3, "h": 2, "options": { "city": "SENTINEL_CITY" } },
          { "id": "w3", "type": "command", "x": 6, "y": 0, "w": 3, "h": 2, "options": { "command": "SENTINEL_WIDGET_CMD", "title": "SENTINEL_CMD_TITLE" } },
          { "id": "w4", "type": "github", "x": 9, "y": 0, "w": 3, "h": 2 },
          { "id": "w5", "type": "stat", "x": 0, "y": 2, "w": 2, "h": 2, "options": { "metric": "ram", "title": "SENTINEL_STAT_TITLE" } },
          { "id": "w6", "type": "stat", "x": 2, "y": 2, "w": 2, "h": 2, "options": { "metric": "SENTINEL_METRIC_NAME" } },
          { "id": "w7", "type": "gauge", "x": 4, "y": 2, "w": 2, "h": 2, "options": { "metric": 7 } },
          { "id": "w8", "type": "chart", "x": 6, "y": 2, "w": 2, "h": 2, "options": { "metrics": ["cpu", "gpu"], "extra": "SENTINEL_EXTRA" } },
          { "id": "w9", "type": "chart", "x": 8, "y": 2, "w": 2, "h": 2, "options": { "metrics": ["cpu", "https://SENTINEL_CHART_URL"] } },
          { "id": "w10", "type": "gpu", "x": 0, "y": 4, "w": 2, "h": 2, "options": { "adapter": 2 } },
          { "id": "w11", "type": "gpu", "x": 2, "y": 4, "w": 2, "h": 2, "options": { "adapter": 9 } },
          { "id": "w12", "type": "topprocs", "x": 4, "y": 4, "w": 2, "h": 2, "options": { "sort": "mem" } },
          { "id": "w13", "type": "processes", "x": 6, "y": 4, "w": 2, "h": 2, "options": { "allowKill": true, "ids": ["SENTINEL_PROC_ID"] } },
          { "id": "w14", "type": "sessions", "x": 8, "y": 4, "w": 2, "h": 2, "options": { "layout": "list", "provider": "SENTINEL_PROVIDER" } },
          { "id": "w15", "type": "label", "x": 0, "y": 6, "w": 2, "h": 1, "options": { "text": "SENTINEL_LABEL_TEXT", "title": "SENTINEL_LABEL_TITLE" } },
          { "id": "w16", "type": "analog", "x": 2, "y": 6, "w": 2, "h": 2, "options": { "seconds": false, "numbers": "yes", "zone": "SENTINEL_ZONE", "label": "SENTINEL_ANALOG_LABEL" } },
          { "id": "w17", "type": "meters", "x": 4, "y": 6, "w": 2, "h": 2, "options": { "providers": "SENTINEL_PROVIDERS", "rotate": "SENTINEL_ROTATE" } }
      ] } ]
    }
    """;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_root);
        var cfgPath = Path.Combine(_root, "config.json");
        File.WriteAllText(cfgPath, ConfigJson.Replace("SENTINEL_LONG_", new string('x', 200) + "SENTINEL_LONG"));
        _store = new ConfigStore(cfgPath);
        _sessions = new SessionMonitor(NullLogger<SessionMonitor>.Instance) { Sessions = Sessions };
        _system = new SystemMonitor(NullLogger<SystemMonitor>.Instance);
        _system.PublishSample(new PcSnapshot(12.5, 55, "Test CPU", 8, 32, new GpuInfo("Test GPU", 10, 40, 30, 180, 2, 8, 30, 1000), 1000, 2000,
            [new DiskInfo(@"C:\SENTINEL_PATH\private", 100, 500)], 3600));
        _cert = Lan.Certificate(_root);
        for (var attempt = 0; ; attempt++)
        {
            (_local, _usbPort) = (UsbLink.FreeLoopbackPort(), UsbLink.FreeLoopbackPort());
            if (_local == _usbPort) continue;
            try { _app = await StartAsync(); break; }
            catch (IOException) when (attempt < 5) { }
        }
        var thumb = _cert.Thumbprint;
        _http = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            SslOptions = { RemoteCertificateValidationCallback = (_, c, _, _) => c is not null && c.GetCertHashString() == thumb },
        }) { Timeout = TimeSpan.FromSeconds(30) };
    }

    private static IReadOnlyList<AgentSession> Sessions =>
    [
        new("claude:SENTINEL_SESSION_ID", "claude", "SENTINEL_SESSION_NAME", "SENTINEL_PROJECT", "busy", "SENTINEL_WAITING_FOR_COMMAND", 5, 4, Pid: 31337,
            Title: "SENTINEL_TITLE", Model: "SENTINEL_MODEL", LastTool: "SENTINEL_LAST_TOOL", TotalTokens: 123456),
        new("codex:rollout-SENTINEL.jsonl", "codex", "sentinel-codex-name", "SENTINEL_CODEX_PROJECT", "idle", null, 7, 6, Outcome: "completed"),
        new("cursor:SENTINEL_CURSOR", "cursor", "SENTINEL_CURSOR_NAME", "SENTINEL_CURSOR_PROJECT", "busy", null, 1, 1),
        new("workbuddy:SENTINEL_WB", "workbuddy", "SENTINEL_WB_NAME", "SENTINEL_WB_PROJECT", "busy", null, 1, 1),
    ];

    private async Task<WebApplication> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Listen(IPAddress.Loopback, _local);
            k.Listen(IPAddress.Loopback, _usbPort, l => l.UseHttps(_cert!));
        });
        builder.Services.AddSingleton(_store);
        builder.Services.AddSingleton(_sessions);
        builder.Services.AddSingleton(_system);
        builder.Services.AddSingleton(sp => new ProcessMonitor(NullLogger<ProcessMonitor>.Instance, _sessions));
        builder.Services.AddSingleton(_ => new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_root, "push.json")));
        var app = builder.Build();
        _usb = new UsbLink(_usbPort, "pin") { Pilot = true };
        _usb.SetKey("serial1", UsbKey);
        var gate = new RequestGate(_local, [$"http://127.0.0.1:{_local}"], _usb, null, _store, _ => false, NullLogger.Instance, pilot: true);
        _api = PilotApi.FromServices(app.Services, gate, _usbPort);
        app.UseRouting();
        app.Use(gate.InvokeAsync);
        app.Use(_api.InvokeAsync);
        // what upstream would answer: it must never be what the tablet sees
        app.MapGet("/api/state", () => Results.Text("UPSTREAM_SENTINEL_STATE"));
        app.MapGet("/api/config", () => Results.Text("UPSTREAM_SENTINEL_CONFIG"));
        app.MapGet("/api/approvals", () => Results.Text("UPSTREAM_SENTINEL_APPROVALS"));
        await app.StartAsync();
        return app;
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        if (_app is not null) { await _app.StopAsync(); await _app.DisposeAsync(); }
        _cert?.Dispose();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private HttpRequestMessage Usb(string path, string? key = UsbKey, string? host = null)
    {
        var m = new HttpRequestMessage(HttpMethod.Get, $"https://127.0.0.1:{_usbPort}{path}");
        if (key is not null) m.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (host is not null) m.Headers.Host = host;
        return m;
    }

    private async Task<string> Body(string path, string? host = null)
    {
        using var res = await _http.SendAsync(Usb(path, host: host));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadAsStringAsync();
    }

    private static void AssertClean(string body)
    {
        Assert.DoesNotContain("SENTINEL", body, StringComparison.Ordinal);
        Assert.DoesNotContain("31337", body, StringComparison.Ordinal); // the process id
        Assert.DoesNotContain("rollout-", body, StringComparison.Ordinal);
    }

    // ---- the sources really carry the sentinels (so the assertions below are not vacuous) ----

    [Fact]
    public void ControlTheUpstreamProjectionsDoCarryTheSentinels()
    {
        var publicConfig = JsonSerializer.Serialize(_store.Get().ToPublic());
        Assert.Contains("SENTINEL_SHORTCUT_LABEL", publicConfig);
        Assert.Contains("SENTINEL_RULE_NAME", publicConfig);
        Assert.Contains("SENTINEL_CITY", publicConfig);
        var work = JsonSerializer.Serialize(WorkFeed.Build(_sessions, new GitHubMonitor(NullLogger<GitHubMonitor>.Instance)));
        Assert.Contains("SENTINEL_SESSION_NAME", work);
        Assert.Contains("SENTINEL_WAITING_FOR_COMMAND", work);
        Assert.Contains("31337", work);
        Assert.Contains("SENTINEL_CURSOR_NAME", work);
        Assert.Contains("SENTINEL_PATH", JsonSerializer.Serialize(_system.Snapshot()));
    }

    // ---- actual serialized USB responses ----

    private static Dictionary<string, JsonElement> WidgetOptions(JsonDocument doc, string id) =>
        doc.RootElement.GetProperty("config").GetProperty("pages")[0].GetProperty("widgets").EnumerateArray()
            .Single(w => w.GetProperty("id").GetString() == id).GetProperty("options").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());

    [Fact]
    public async Task WidgetOptionsFollowTheExplicitPerWidgetSchemas()
    {
        var body = await Body("/api/config");
        AssertClean(body); // no sentinel string (credential, URL, path, unknown key's value, wrong-typed or out-of-range value) is anywhere in it
        using var doc = JsonDocument.Parse(body);

        // permitted settings still work (positive)
        var clock = WidgetOptions(doc, "w1");
        Assert.Equal(["align", "date", "status", "weather"], clock.Keys.Order().ToArray());
        Assert.False(clock["status"].GetBoolean());
        Assert.True(clock["date"].GetBoolean());
        Assert.Equal("center", clock["align"].GetString());
        Assert.False(clock["weather"].GetBoolean());              // fixed by the pilot even though the saved config says true
        Assert.Equal("ram", WidgetOptions(doc, "w5")["metric"].GetString());
        Assert.Equal(["cpu", "gpu"], WidgetOptions(doc, "w8")["metrics"].EnumerateArray().Select(x => x.GetString()).ToArray());
        Assert.Equal(2, WidgetOptions(doc, "w10")["adapter"].GetInt32());
        Assert.Equal("mem", WidgetOptions(doc, "w12")["sort"].GetString());
        Assert.Equal("list", WidgetOptions(doc, "w14")["layout"].GetString());
        Assert.False(WidgetOptions(doc, "w16")["seconds"].GetBoolean());

        // rejected: unknown keys, strings outside the enumeration, wrong types, out-of-range numbers, free text
        Assert.Empty(WidgetOptions(doc, "w6"));                   // metric not in the table
        Assert.Empty(WidgetOptions(doc, "w7"));                   // number where a name is expected
        Assert.Equal(["metrics"], WidgetOptions(doc, "w8").Keys.ToArray()); // "extra" dropped
        Assert.Empty(WidgetOptions(doc, "w9"));                   // one bad element rejects the whole list
        Assert.Empty(WidgetOptions(doc, "w11"));                  // adapter 9 is out of 0..3
        Assert.Equal(["allowKill"], WidgetOptions(doc, "w13").Keys.ToArray());
        Assert.False(WidgetOptions(doc, "w13")["allowKill"].GetBoolean()); // never lets the panel offer "end process"
        Assert.Equal(["layout"], WidgetOptions(doc, "w14").Keys.ToArray());
        Assert.Empty(WidgetOptions(doc, "w15"));                  // label text is free text: fixed empty default
        Assert.Equal(["seconds"], WidgetOptions(doc, "w16").Keys.ToArray()); // "numbers":"yes" is not a boolean; zone and label are free strings
        Assert.Empty(WidgetOptions(doc, "w17"));
    }

    [Fact]
    public async Task ConfigIsTheMinimalProjection()
    {
        var body = await Body("/api/config");
        AssertClean(body);
        using var doc = JsonDocument.Parse(body);
        var pages = doc.RootElement.GetProperty("config").GetProperty("pages");
        Assert.Equal("Desk", pages[0].GetProperty("title").GetString());
        var types = pages[0].GetProperty("widgets").EnumerateArray().Select(w => w.GetProperty("type").GetString()).ToArray();
        Assert.DoesNotContain("weather", types); Assert.DoesNotContain("command", types); Assert.DoesNotContain("github", types);
        Assert.Equal(0, doc.RootElement.GetProperty("config").GetProperty("shortcuts").GetArrayLength());
        Assert.Equal(0, doc.RootElement.GetProperty("config").GetProperty("rules").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("config").GetProperty("wallpaperRev").ValueKind);
        Assert.Equal("off", doc.RootElement.GetProperty("config").GetProperty("display").GetProperty("standby").GetString());
    }

    [Fact]
    public async Task StateCarriesTelemetryOnly()
    {
        var body = await Body("/api/state");
        AssertClean(body);
        Assert.DoesNotContain("UPSTREAM", body);
        using var doc = JsonDocument.Parse(body);
        var pc = doc.RootElement.GetProperty("pc");
        Assert.Equal(12.5, pc.GetProperty("cpu").GetDouble());
        Assert.Equal("Disk 1", pc.GetProperty("disks")[0].GetProperty("name").GetString());
        Assert.Equal("pc", doc.RootElement.GetProperty("host").GetString());
        Assert.Equal(0, doc.RootElement.GetProperty("events").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("media").ValueKind);
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("update").ValueKind);
    }

    [Fact]
    public async Task WorkHasClaudeAndCodexSessionsWithOpaqueIdsAndGenericLabels()
    {
        var body = await Body("/api/work");
        AssertClean(body);
        using var doc = JsonDocument.Parse(body);
        var rows = doc.RootElement.GetProperty("sessions").EnumerateArray().ToArray();
        Assert.Equal(["claude", "codex"], rows.Select(r => r.GetProperty("tool").GetString()).ToArray());
        Assert.All(rows, r => Assert.Matches("^s[0-9a-f]{12}$", r.GetProperty("id").GetString()!));
        Assert.Equal("Claude Code 1", rows[0].GetProperty("name").GetString());
        Assert.Equal("Project 1", rows[0].GetProperty("project").GetString());
        Assert.Equal("busy", rows[0].GetProperty("status").GetString());
        Assert.Equal(5, rows[0].GetProperty("since").GetInt64());
        Assert.Equal(JsonValueKind.Null, rows[0].GetProperty("waitingFor").ValueKind);
        Assert.Equal(JsonValueKind.Null, rows[0].GetProperty("title").ValueKind);
        Assert.Equal("completed", rows[1].GetProperty("outcome").GetString());
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("github").ValueKind);
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("workbuddy").ValueKind);
    }

    [Fact]
    public void OpaqueIdsAreStableWithinARunAndDoNotRevealTheSessionId()
    {
        var a = _api.Work().Sessions.Select(s => s.Id).ToArray();
        var b = _api.Work().Sessions.Select(s => s.Id).ToArray();
        Assert.Equal(a, b);
        Assert.DoesNotContain(a, id => id.Contains("SENTINEL", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ProcessTelemetryHasNoPidsTitlesOrCommandLines()
    {
        var body = await Body("/api/procs");
        AssertClean(body);
        var dto = new PilotApi(new PilotSources(() => null, () => [], () => [new ProcGroup("chrome", "Google Chrome", 3, 4.5, 700, false, true)],
            () => _store.Get(), () => "v", () => (0, 0)), new RequestGate(1, [], _usb, null, _store, _ => false, NullLogger.Instance, pilot: true), _usbPort).Procs(10);
        var json = JsonSerializer.Serialize(dto, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"name\":\"chrome\"", json);
        Assert.Contains("\"locked\":true", json);
        Assert.DoesNotContain("pid", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("args", json, StringComparison.OrdinalIgnoreCase);
    }

    // ---- authorization at the production wiring, never the upstream handler ----

    [Theory]
    [InlineData("127.0.0.1:8765")]
    [InlineData("localhost")]
    [InlineData("evil.example")]
    public async Task ASpoofedHostHeaderNeverReachesAnUpstreamHandler(string host)
    {
        Assert.DoesNotContain("UPSTREAM", await Body("/api/state", host));
        Assert.DoesNotContain("UPSTREAM", await Body("/api/config", host));
        using var denied = await _http.SendAsync(Usb("/api/approvals", host: host));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task TheLocalPortStillGetsUpstreamsOwnAnswer()
    {
        using var res = await _http.GetAsync($"http://127.0.0.1:{_local}/api/state");
        Assert.Equal("UPSTREAM_SENTINEL_STATE", await res.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-key-0123456789abcdef0123456789abcd")]
    public async Task InvalidCredentialsGetNothingFromThePilotApi(string? key)
    {
        foreach (var path in new[] { "/api/state", "/api/config", "/api/work", "/api/procs", "/api/stream" })
        {
            using var res = await _http.SendAsync(Usb(path, key), HttpCompletionOption.ResponseHeadersRead);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }
    }

    // ---- actual SSE payloads, revocation and transport loss ----

    private async Task<(HttpResponseMessage Res, StreamReader Reader)> OpenStream()
    {
        var res = await _http.SendAsync(Usb("/api/stream"), HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (res, new StreamReader(await res.Content.ReadAsStreamAsync()));
    }

    /// <summary>Reads without ever cancelling a read (cancelling one tears the connection down): a pending read is awaited against a timer.</summary>
    private sealed class Pump(StreamReader reader)
    {
        private Task<int>? _pending;
        private readonly char[] _buf = new char[4096];
        public bool Eof;
        public readonly StringBuilder Text = new();

        /// <summary>Reads until <paramref name="stop"/> holds for the text so far, the stream ends, or the time is up.</summary>
        public async Task<string> Until(Func<string, bool> stop, TimeSpan span)
        {
            var end = DateTime.UtcNow + span;
            while (!Eof && !stop(Text.ToString()))
            {
                var left = end - DateTime.UtcNow;
                if (left <= TimeSpan.Zero) break;
                _pending ??= reader.ReadAsync(_buf.AsMemory()).AsTask();
                if (await Task.WhenAny(_pending, Task.Delay(left)) != _pending) break;
                var n = await _pending; _pending = null;
                if (n == 0) Eof = true; else Text.Append(_buf, 0, n);
            }
            return Text.ToString();
        }
    }

    private static async Task<string> ReadFor(StreamReader reader, TimeSpan span) => await new Pump(reader).Until(_ => false, span);

    [Fact]
    public async Task TheStreamCarriesOnlyTheTypedStateAndWorkFrames()
    {
        var (res, reader) = await OpenStream();
        using (res)
        {
            var text = await ReadFor(reader, TimeSpan.FromSeconds(2.5));
            Assert.Contains("event: state", text);
            Assert.Contains("event: work", text);
            Assert.DoesNotContain("event: event", text);
            Assert.DoesNotContain("event: spectrum", text);
            AssertClean(text);
            Assert.DoesNotContain("UPSTREAM", text);
        }
    }

    [Fact]
    public async Task TheStreamEndsWhenTheKeyIsRevoked()
    {
        var (res, reader) = await OpenStream();
        using (res)
        {
            var pump = new Pump(reader);
            Assert.Contains("event: state", await pump.Until(t => t.Contains("event: state"), TimeSpan.FromSeconds(10)));
            Assert.Equal(1, _api.OpenStreams);
            var before = pump.Text.Length;
            _usb.Forget("serial1"); // the phone was unplugged / a new key was made
            await pump.Until(_ => false, TimeSpan.FromSeconds(6));
            Assert.True(pump.Eof, "the server must end the stream by itself after the revocation");
            var until = DateTime.UtcNow.AddSeconds(5);
            while (_api.OpenStreams != 0 && DateTime.UtcNow < until) await Task.Delay(50);
            Assert.Equal(0, _api.OpenStreams);
            Assert.DoesNotContain("SENTINEL", pump.Text.ToString(before, pump.Text.Length - before));
        }
    }

    [Fact]
    public async Task TheStreamEndsWhenTheTransportIsLost()
    {
        var (res, reader) = await OpenStream();
        var pump = new Pump(reader);
        Assert.Contains("event: state", await pump.Until(t => t.Contains("event: state"), TimeSpan.FromSeconds(10)));
        Assert.Equal(1, _api.OpenStreams);
        res.Dispose(); // the client goes away
        var until = DateTime.UtcNow.AddSeconds(8);
        while (_api.OpenStreams != 0 && DateTime.UtcNow < until) await Task.Delay(50);
        Assert.Equal(0, _api.OpenStreams);
    }
}
