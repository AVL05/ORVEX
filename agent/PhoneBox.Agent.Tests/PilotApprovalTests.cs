using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>Phase 13B: remote approvals for the pilot tablet, end to end on real sockets and at the hook, with negative tests first.</summary>
public sealed class PilotApprovalTests : IAsyncLifetime
{
    private const string UsbKey = "usb-key-0123456789abcdef0123456789abcdef";
    private const string SessionId = "0a1b2c3d-1111-4222-8333-444455556666";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pb-approvals-" + Guid.NewGuid().ToString("N"));
    private ConfigStore _store = null!;
    private SessionMonitor _sessions = null!;
    private ApprovalStore _approvals = null!;
    private WebApplication? _app;
    private X509Certificate2? _cert;
    private HttpClient _http = null!;
    private int _usbPort;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_root);
        var cfgPath = Path.Combine(_root, "config.json");
        File.WriteAllText(cfgPath, "{}");
        _store = new ConfigStore(cfgPath);
        _sessions = new SessionMonitor(NullLogger<SessionMonitor>.Instance)
        {
            Sessions = [new("claude:" + SessionId, "claude", "n", "ORVEX", "waiting", null, 1, 1, Cwd: @"C:\w\ORVEX"),
                        new("codex:rollout-2026-12-09T10-00-00-0b1b2c3d-1111-4222-8333-444455556666.jsonl", "codex", "n", "ORVEX", "waiting", null, 1, 2)],
        };
        _cert = Lan.Certificate(_root);
        var local = UsbLink.FreeLoopbackPort();
        do _usbPort = UsbLink.FreeLoopbackPort(); while (_usbPort == local);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(k => { k.Listen(System.Net.IPAddress.Loopback, local); k.Listen(System.Net.IPAddress.Loopback, _usbPort, l => l.UseHttps(_cert!)); });
        builder.Services.AddSingleton(_store);
        builder.Services.AddSingleton(_sessions);
        builder.Services.AddSingleton(new SystemMonitor(NullLogger<SystemMonitor>.Instance));
        builder.Services.AddSingleton(sp => new ProcessMonitor(NullLogger<ProcessMonitor>.Instance, _sessions));
        builder.Services.AddSingleton(_ => new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_root, "push.json")));
        builder.Services.AddSingleton(sp => new ApprovalStore(sp.GetRequiredService<PushStore>(), NullLogger<ApprovalStore>.Instance) { Pilot = true });
        var app = builder.Build();
        _approvals = app.Services.GetRequiredService<ApprovalStore>();
        var usb = new UsbLink(_usbPort, "pin") { Pilot = true };
        usb.SetKey("serial1", UsbKey);
        var gate = new RequestGate(local, [$"http://127.0.0.1:{local}"], usb, null, _store, _ => false, NullLogger.Instance, pilot: true);
        var api = PilotApi.FromServices(app.Services, gate, _usbPort);
        app.UseRouting(); app.Use(gate.InvokeAsync); app.Use(api.InvokeAsync);
        await app.StartAsync();
        _app = app;
        var thumb = _cert.Thumbprint;
        _http = new HttpClient(new SocketsHttpHandler { UseProxy = false, SslOptions = { RemoteCertificateValidationCallback = (_, c, _, _) => c is not null && c.GetCertHashString() == thumb } });
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        if (_app is not null) { await _app.StopAsync(); await _app.DisposeAsync(); }
        _cert?.Dispose();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private void Controls(Action<PilotControlsConfig> change)
    {
        var copy = JsonSerializer.Deserialize<AgentConfig>(JsonSerializer.Serialize(_store.Get(), ConfigStore.WriteOpts), ConfigStore.WriteOpts)!;
        change(copy.PilotControls);
        Assert.Null(_store.Save(JsonSerializer.Serialize(copy, ConfigStore.WriteOpts), _store.Version));
    }

    private async Task<(HttpStatusCode Code, string Body)> Send(HttpMethod m, string path, string? json = null, string? key = UsbKey)
    {
        using var req = new HttpRequestMessage(m, $"https://127.0.0.1:{_usbPort}{path}");
        if (key is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (json is not null) req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        using var res = await _http.SendAsync(req);
        return (res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    private static JsonElement Hook(string tool, object input, string session = SessionId) =>
        JsonSerializer.SerializeToElement(new { session_id = session, cwd = @"C:\w\ORVEX", tool_name = tool, tool_input = input });

    private Task<object?> Ask(JsonElement input, CancellationToken ct = default) =>
        ClaudeHook.HandlePermissionAsync(input, _store, _approvals, _sessions, ct, "Claude Code", "claude:", allowQuestions: false);

    private async Task<JsonElement> PendingOne()
    {
        for (var i = 0; i < 100; i++)
        {
            var (_, body) = await Send(HttpMethod.Get, "/api/approvals");
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.GetProperty("pending").GetArrayLength() == 1) return doc.RootElement.GetProperty("pending")[0].Clone();
            await Task.Delay(20);
        }
        throw new Xunit.Sdk.XunitException("no pending request appeared");
    }

    // ---- everything is closed until the owner opens it ----

    [Fact]
    public async Task ClosedByDefaultOnEveryRoute()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, "/api/approvals")).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, "/api/approvals/decide", """{"id":"0123456789ab","digest":"0123456789abcdef","decision":"allow"}""")).Code);
        var work = await Send(HttpMethod.Get, "/api/work");
        using var doc = JsonDocument.Parse(work.Body);
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("approvals").ValueKind);
    }

    [Fact]
    public async Task TheMasterSwitchAloneDoesNotOpenUsb()
    {
        Controls(c => c.RemoteApprovals = true);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, "/api/approvals")).Code);
        Controls(c => c.RemoteApprovalsUsb = true);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "/api/approvals")).Code);
    }

    [Fact]
    public async Task WithoutTheUsbKeyThereIsNoAnswer()
    {
        Controls(c => { c.RemoteApprovals = true; c.RemoteApprovalsUsb = true; });
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "/api/approvals", key: null)).Code);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, "/api/approvals/decide", "{}", key: "wrong")).Code);
    }

    [Fact]
    public async Task AHookRequestIsNotOfferedWhileTheSwitchOrTheTabletIsMissing()
    {
        // switch off
        Assert.Null(await Ask(Hook("Bash", new { command = "git status" })));
        // switch on, but no tablet has asked for approvals lately (it is not there to answer)
        Controls(c => { c.RemoteApprovals = true; c.RemoteApprovalsUsb = true; });
        Assert.Null(await Ask(Hook("Bash", new { command = "git status" })));
        Assert.Empty(_approvals.Snapshot());
    }

    // ---- what is offered ----

    [Theory]
    [InlineData("Write", """{"file_path":"C:\\w\\a.txt","content":"x"}""")]
    [InlineData("Edit", """{"file_path":"C:\\w\\a.txt","old_string":"a","new_string":"b"}""")]
    [InlineData("Bash", """{"command":"curl -H 'Authorization: Bearer abc' https://x"}""")]
    [InlineData("Bash", """{"command":"export API_KEY=1"}""")]
    [InlineData("SomethingNew", """{"x":1}""")]
    public async Task ThingsThatCannotBeShownWhollyOrSafelyStayOnThePc(string tool, string input)
    {
        Controls(c => { c.RemoteApprovals = true; c.RemoteApprovalsUsb = true; });
        await Send(HttpMethod.Get, "/api/approvals"); // the tablet is there
        Assert.Null(await Ask(Hook(tool, JsonDocument.Parse(input).RootElement)));
        Assert.Empty(_approvals.Snapshot());
    }

    [Fact]
    public async Task ALongCommandAndAnUnknownSessionStayOnThePc()
    {
        Controls(c => { c.RemoteApprovals = true; c.RemoteApprovalsUsb = true; });
        await Send(HttpMethod.Get, "/api/approvals");
        Assert.Null(await Ask(Hook("Bash", new { command = "echo " + new string('a', 900) })));
        Assert.Null(await Ask(Hook("Bash", new { command = "git status" }, session: "00000000-dead-beef-0000-000000000000")));
        Assert.Empty(_approvals.Snapshot());
    }

    // ---- the happy path and every way it can go wrong ----

    [Fact]
    public async Task AllowOnceIsTiedToTheRequestAndCannotBeReplayed()
    {
        Controls(c => { c.RemoteApprovals = true; c.RemoteApprovalsUsb = true; });
        await Send(HttpMethod.Get, "/api/approvals");
        var ask = Ask(Hook("Bash", new { command = "git status" }));
        var p = await PendingOne();
        Assert.Equal("git status", p.GetProperty("detail").GetString());
        Assert.Equal("claude", p.GetProperty("tool").GetString());
        Assert.Equal("Project 1", p.GetProperty("project").GetString()); // 13A aliases still apply
        Assert.DoesNotContain("ORVEX", p.GetRawText()); Assert.DoesNotContain(@"C:\w", p.GetRawText());
        var id = p.GetProperty("id").GetString()!; var digest = p.GetProperty("digest").GetString()!;
        string Body(string d, string decision) => JsonSerializer.Serialize(new { id, digest = d, decision });
        // wrong digest, "always", a made-up id and an oversized body are all refused and leave the request pending
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, "/api/approvals/decide", Body("0000000000000000", "allow"))).Code);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, "/api/approvals/decide", Body(digest, "always"))).Code);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, "/api/approvals/decide", JsonSerializer.Serialize(new { id = "ffffffffffff", digest, decision = "allow" }))).Code);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, "/api/approvals/decide", Body(digest, "allow") + new string(' ', 600))).Code);
        Assert.False(ask.IsCompleted);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/approvals/decide", Body(digest, "allow"))).Code);
        var output = JsonSerializer.Serialize(await ask);
        Assert.Contains("\"behavior\":\"allow\"", output);
        // the same answer again, or the opposite one, finds nothing to decide
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, "/api/approvals/decide", Body(digest, "allow"))).Code);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, "/api/approvals/decide", Body(digest, "deny"))).Code);
        var recent = _approvals.Recent();
        Assert.Equal("approved", Assert.Single(recent).Outcome);
        Assert.DoesNotContain("git status", JsonSerializer.Serialize(recent));
    }

    [Fact]
    public async Task DenyReturnsADenyAndResolvingOnThePcWithdrawsTheCard()
    {
        Controls(c => { c.RemoteApprovals = true; c.RemoteApprovalsUsb = true; });
        await Send(HttpMethod.Get, "/api/approvals");
        var ask = Ask(Hook("WebFetch", new { url = "https://example.com/a" }));
        var p = await PendingOne();
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/approvals/decide",
            JsonSerializer.Serialize(new { id = p.GetProperty("id").GetString(), digest = p.GetProperty("digest").GetString(), decision = "deny" }))).Code);
        Assert.Contains("\"behavior\":\"deny\"", JsonSerializer.Serialize(await ask));

        var second = Ask(Hook("Bash", new { command = "dir" }));
        var q = await PendingOne();
        Assert.Equal(1, _approvals.Withdraw("Claude Code", SessionId)); // the user answered in Claude Code's own window
        Assert.Null(await second);
        // and the tablet's late answer finds nothing
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, "/api/approvals/decide",
            JsonSerializer.Serialize(new { id = q.GetProperty("id").GetString(), digest = q.GetProperty("digest").GetString(), decision = "allow" }))).Code);
        Assert.Equal(["denied", "local"], _approvals.Recent().Select(o => o.Outcome).ToArray());
    }

    [Fact]
    public async Task AnExpiredRequestCannotBeAnsweredAndIsReportedAsExpired()
    {
        Controls(c => { c.RemoteApprovals = true; c.RemoteApprovalsUsb = true; });
        await Send(HttpMethod.Get, "/api/approvals");
        var now = _approvals.AgentNow();
        var a = new Approval("abcdef012345", "Claude Code", SessionId, "ORVEX", "", "Run a command", "git status", null, now, now + 300, ToolName: "Bash");
        var ask = _approvals.AskAsync(a, CancellationToken.None);
        await Task.Delay(500);
        Assert.Null(await ask);
        Assert.False(_approvals.DecidePilot("abcdef012345", ApprovalStore.Digest(a), "allow"));
        Assert.Equal("expired", Assert.Single(_approvals.Recent()).Outcome);
    }

    [Fact]
    public async Task ARestartLeavesNothingToAnswer()
    {
        Controls(c => { c.RemoteApprovals = true; c.RemoteApprovalsUsb = true; });
        await Send(HttpMethod.Get, "/api/approvals");
        _ = Ask(Hook("Bash", new { command = "git status" }));
        var p = await PendingOne();
        // a new agent process starts with an empty store: the old id and digest decide nothing
        var fresh = new ApprovalStore(new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_root, "push2.json")), NullLogger<ApprovalStore>.Instance) { Pilot = true };
        Assert.False(fresh.DecidePilot(p.GetProperty("id").GetString()!, p.GetProperty("digest").GetString()!, "allow"));
        Assert.Empty(fresh.Snapshot());
    }

    [Fact]
    public void ThePilotStoreNeverTakesAnAlwaysOrAQuestion()
    {
        var a = new Approval("111111111111", "Claude Code", SessionId, "p", "", "Run a command", "ls", null, 0, long.MaxValue, ToolName: "Bash");
        Assert.Null(ApprovalStore.PilotRefusal(a));
        Assert.NotNull(ApprovalStore.PilotRefusal(a with { Always = true }));
        Assert.NotNull(ApprovalStore.PilotRefusal(a with { Kind = "question" }));
        Assert.NotNull(ApprovalStore.PilotRefusal(a with { Source = "WorkBuddy" }));
        Assert.NotNull(ApprovalStore.PilotRefusal(a with { Source = "OpenCode" }));
        Assert.NotNull(ApprovalStore.PilotRefusal(a with { Detail = "" }));
        Assert.Null(ApprovalStore.PilotRefusal(a with { ToolName = "mcp__srv__tool", Detail = "{\"q\":1}" }));
    }

    [Fact]
    public void ApprovalPermissionIsPerDeviceAndGatesEvenReading()
    {
        Assert.Equal(WirelessPerm.Approvals, WirelessLink.Required("GET", "/api/approvals"));
        Assert.Equal(WirelessPerm.Approvals, WirelessLink.Required("POST", "/api/approvals/decide"));
        Assert.Equal(WirelessPerm.None, WirelessLink.Required("GET", "/api/work"));
        Assert.True(PilotProfile.PhoneAllowed("GET", "/api/approvals"));
        Assert.True(PilotProfile.PhoneAllowed("POST", "/api/approvals/decide"));
        Assert.False(PilotProfile.PhoneAllowed("POST", "/api/approvals"));
        Assert.False(PilotProfile.PhoneAllowed("GET", "/api/approvals/decide"));
        Assert.False(PilotProfile.PhoneAllowed("DELETE", "/api/approvals/decide"));
    }
}
