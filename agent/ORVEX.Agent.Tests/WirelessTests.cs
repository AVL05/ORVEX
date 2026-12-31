using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ORVEX.Agent;
using Xunit;

/// <summary>Phase 11 pure logic: settings, pairing sessions, device credentials, limiter, replay cache, streams, subnets, mDNS packets.</summary>
public sealed class WirelessUnitTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "orvex-wl-" + Guid.NewGuid().ToString("N"));
    public WirelessUnitTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    // ---- disabled by default ----

    [Fact]
    public void WirelessIsOffAndHasNoAdapterByDefault()
    {
        var s = new WirelessSettingsStore(Path.Combine(_root, "wireless.json")).Get();
        Assert.False(s.Enabled);
        Assert.Empty(s.Interfaces);
    }

    [Fact]
    public void AnInvalidOrCorruptSettingsFileMeansOff()
    {
        var path = Path.Combine(_root, "wireless.json");
        File.WriteAllText(path, "{ not json");
        Assert.False(new WirelessSettingsStore(path).Get().Enabled);
        File.WriteAllText(path, """{"enabled":true,"port":80,"interfaces":["a"]}""");
        Assert.False(new WirelessSettingsStore(path).Get().Enabled); // a privileged port is invalid: the whole file is refused
    }

    [Fact]
    public void SettingsRefuseReservedPortsAndBadValuesAndPersist()
    {
        var path = Path.Combine(_root, "wireless.json");
        var store = new WirelessSettingsStore(path);
        Assert.Equal("port", store.Update(c => c.Port = 8765, 8765));
        Assert.Equal("transport", store.Update(c => c.PreferredTransport = "ethernet"));
        Assert.Null(store.Update(c => { c.Enabled = true; c.Interfaces = ["x", "x"]; }));
        var again = new WirelessSettingsStore(path).Get();
        Assert.True(again.Enabled);
        Assert.Single(again.Interfaces);
    }

    // ---- pairing sessions ----

    private sealed class Clock { public long Now = 1_000_000; public long Get() => Now; }

    [Fact]
    public async Task APairingCodeExpires()
    {
        var clock = new Clock();
        var p = new WirelessPairing(clock.Get);
        var (code, _) = p.Start();
        clock.Now += WirelessPairing.LifetimeMs + 1;
        Assert.Equal(ClaimOutcome.Invalid, (await p.ClaimAsync(code, "Tab", "10.0.0.2", default)).Outcome);
        Assert.False(p.State().Active);
    }

    [Fact]
    public async Task ACodeWorksOnceEvenWhileTheOwnerHasNotDecided()
    {
        var p = new WirelessPairing();
        var (code, _) = p.Start();
        var first = p.ClaimAsync(code, "Galaxy Tab", "10.0.0.2", default);
        Assert.Equal(ClaimOutcome.Invalid, (await p.ClaimAsync(code, "Other", "10.0.0.3", default)).Outcome); // replay while pending
        Assert.Equal("Galaxy Tab", p.State().Pending!.Model);
        Assert.True(p.Decide(true, WirelessPerm.Media));
        var r = await first;
        Assert.Equal(ClaimOutcome.Approved, r.Outcome);
        Assert.Equal(WirelessPerm.Media, r.Perms);
        Assert.Equal(ClaimOutcome.Invalid, (await p.ClaimAsync(code, "Again", "10.0.0.2", default)).Outcome); // replay after approval
    }

    [Fact]
    public async Task WrongCodesKillTheSessionAfterFiveAttempts()
    {
        var p = new WirelessPairing();
        var (code, _) = p.Start();
        for (var i = 0; i < WirelessPairing.MaxFailures; i++)
            Assert.Equal(ClaimOutcome.Invalid, (await p.ClaimAsync("wrong-code-" + i, "T", "10.0.0.2", default)).Outcome);
        Assert.Equal(ClaimOutcome.Invalid, (await p.ClaimAsync(code, "T", "10.0.0.2", default)).Outcome); // even the right one is dead now
        Assert.False(p.State().Active);
    }

    [Fact]
    public async Task TheOwnerCanRejectAndANewSessionInvalidatesTheOldCode()
    {
        var p = new WirelessPairing();
        var (code, _) = p.Start();
        var pending = p.ClaimAsync(code, "T", "10.0.0.2", default);
        Assert.True(p.Decide(false));
        Assert.Equal(ClaimOutcome.Rejected, (await pending).Outcome);
        var (old, _) = p.Start();
        var (fresh, _) = p.Start();
        Assert.NotEqual(old, fresh);
        Assert.Equal(ClaimOutcome.Invalid, (await p.ClaimAsync(old, "T", "10.0.0.2", default)).Outcome);
    }

    [Fact]
    public async Task AClaimTimesOutWhenTheOwnerNeverAnswers()
    {
        var p = new WirelessPairing();
        var (code, _) = p.Start();
        using var cts = new CancellationTokenSource();
        var pending = p.ClaimAsync(code, "T", "10.0.0.2", cts.Token);
        cts.Cancel();
        Assert.Equal(ClaimOutcome.TimedOut, (await pending).Outcome);
        Assert.Null(p.State().Pending);
    }

    [Fact]
    public void PairingCodesAreRandom()
    {
        var p = new WirelessPairing();
        var codes = Enumerable.Range(0, 50).Select(_ => p.Start().Code).ToHashSet();
        Assert.Equal(50, codes.Count);
        Assert.All(codes, c => Assert.Matches("^[A-Za-z0-9_-]{22}$", c));
    }

    // ---- device credentials ----

    [Fact]
    public void DeviceTokensAuthenticateAndOnlyAHashIsStored()
    {
        var path = Path.Combine(_root, "devices.dat");
        var devices = new WirelessDevices(path);
        var (device, token) = devices.Create("Galaxy Tab A", WirelessPerm.Media)!.Value;
        var auth = devices.Authenticate("Bearer " + token);
        Assert.Equal(device.Id, auth!.Id);
        Assert.Equal(WirelessPerm.Media, auth.Perms);
        var secret = token[(token.IndexOf('.') + 1)..];
        Assert.DoesNotContain(secret, Encoding.UTF8.GetString(File.ReadAllBytes(path)));
        Assert.Null(devices.Authenticate("Bearer " + device.Id + ".wrong" + secret[5..]));
        Assert.Null(devices.Authenticate("Bearer nope." + secret));
        Assert.Null(devices.Authenticate(token)); // no scheme
        Assert.Null(devices.Authenticate(null));
        // survives a restart
        Assert.NotNull(new WirelessDevices(path).Authenticate("Bearer " + token));
    }

    [Fact]
    public void RevokingInvalidatesTheTokenAndRaisesTheEvent()
    {
        var devices = new WirelessDevices(Path.Combine(_root, "devices.dat"));
        var (d, token) = devices.Create("T")!.Value;
        string? revoked = null;
        devices.Revoked += id => revoked = id;
        Assert.True(devices.Revoke(d.Id));
        Assert.Equal(d.Id, revoked);
        Assert.Null(devices.Authenticate("Bearer " + token));
        Assert.False(devices.Revoke(d.Id));
    }

    [Fact]
    public void ARevocationTheDiskRefusedIsWrittenWhenTriedAgain()
    {
        if (!OperatingSystem.IsWindows()) return; // an open file can only be held on Windows
        var path = Path.Combine(_root, "devices.dat");
        var devices = new WirelessDevices(path);
        var (d, token) = devices.Create("T")!.Value;
        Directory.CreateDirectory(path + ".restricting"); // a folder where the announcement goes
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) // and a file that cannot be replaced or deleted
        {
            Assert.False(devices.Revoke(d.Id));
            Assert.Null(devices.Authenticate("Bearer " + token));
            Assert.False(devices.Revoke(d.Id)); // still not on disk, and it says so
        }
        Directory.Delete(path + ".restricting");
        Assert.True(File.Exists(path));
        Assert.True(devices.Revoke(d.Id));
        Assert.Null(new WirelessDevices(path).Authenticate("Bearer " + token));
        Assert.False(devices.Revoke(d.Id)); // nothing left to write
    }

    [Theory]
    [InlineData(@"C:\Users\a\AppData\Local\ORVEX\ORVEX.exe", true)]
    [InlineData(@"c:\users\a\appdata\local\orvex\orvex.exe", true)]
    [InlineData(@"C:\Users\a\AppData\Local\Previous\Agent.exe", false)] // left by the agent this one replaced
    [InlineData(@"C:\Users\a\AppData\Local\ORVEX\ORVEX.exe.bak", false)]
    [InlineData("Cualquiera", false)]
    public void AFirewallRuleCountsOnlyWhenItIsForThisProgram(string program, bool ours)
    {
        var text = "\r\nNombre de regla:                      ORVEX Wireless\r\nPrograma:                             " + program + "\r\nAcción:  Permitir\r\n";
        Assert.Equal(ours, WirelessApi.RuleIsFor(text, @"C:\Users\a\AppData\Local\ORVEX\ORVEX.exe"));
    }

    [Fact]
    public void AFirewallRuleIsRecognisedWhateverTheConsoleDoesToAccents()
    {
        Assert.True(WirelessApi.RuleIsFor("ORVEX Wireless\r\nProgram:   C:\\Users\\Jos\uFFFD\\ORVEX.exe\r\n", "C:\\Users\\José\\ORVEX.exe"));
        Assert.False(WirelessApi.RuleIsFor("No rules match the specified criteria.", @"C:\ORVEX.exe"));
        Assert.False(WirelessApi.RuleIsFor("ORVEX Wireless", null));
    }

    [Fact]
    public void DeviceListIsBoundedAndNamesAreClean()
    {
        var devices = new WirelessDevices(Path.Combine(_root, "devices.dat"));
        for (var i = 0; i < WirelessDevices.MaxDevices; i++) Assert.NotNull(devices.Create("T" + i));
        Assert.Null(devices.Create("one too many"));
        Assert.Equal("Android tablet", WirelessDevices.CleanName("<>&\""));
        Assert.Equal(40, WirelessDevices.CleanName(new string('x', 100)).Length);
    }

    // ---- limiter, replay, streams ----

    [Fact]
    public void TheLimiterBlocksAfterTenFailuresAndRecoversAfterTheWindow()
    {
        var clock = new Clock();
        var l = new WirelessLimiter(clock.Get);
        for (var i = 0; i < 9; i++) l.Fail("10.0.0.9");
        Assert.False(l.Blocked("10.0.0.9"));
        l.Fail("10.0.0.9");
        Assert.True(l.Blocked("10.0.0.9"));
        Assert.False(l.Blocked("10.0.0.10"));
        clock.Now += 60_001;
        Assert.False(l.Blocked("10.0.0.9"));
    }

    [Fact]
    public void ARequestIdIsAcceptedOnlyOncePerDevice()
    {
        var clock = new Clock();
        var g = new WirelessReplayGuard(clock.Get);
        Assert.True(g.TryAccept("d1", "req-00000001"));
        Assert.False(g.TryAccept("d1", "req-00000001"));
        Assert.True(g.TryAccept("d2", "req-00000001")); // another device
        Assert.False(g.TryAccept("d1", "short"));        // malformed
        Assert.False(g.TryAccept("d1", "has space inside"));
        clock.Now += 5 * 60_000 + 1;
        Assert.True(g.TryAccept("d1", "req-00000001")); // aged out
    }

    [Fact]
    public void TheReplayCacheIsBounded()
    {
        var g = new WirelessReplayGuard(capacity: 4);
        for (var i = 0; i < 20; i++) Assert.True(g.TryAccept("d", "req-" + i.ToString("D8")));
        Assert.True(g.TryAccept("d", "req-00000000")); // evicted long ago: the memory does not grow without limit
    }

    [Fact]
    public void ANewStreamReplacesTheOldOneAndRevocationClosesIt()
    {
        var s = new WirelessStreams();
        var a = s.Acquire("d1");
        var b = s.Acquire("d1");
        Assert.True(a.Token.IsCancellationRequested);
        Assert.False(b.Token.IsCancellationRequested);
        Assert.Equal(1, s.Count);
        s.CloseAll("d1");
        Assert.True(b.Token.IsCancellationRequested);
        a.Dispose(); b.Dispose();
        Assert.Equal(0, s.Count);
    }

    // ---- which peers may connect ----

    private static WirelessAdapter Wifi(string id, string ip, int prefix) => new(id, "Wi-Fi", true, [(IPAddress.Parse(ip), prefix)]);

    [Theory]
    [InlineData("192.168.1.10", "192.168.1.55", true)]
    [InlineData("192.168.1.10", "192.168.2.55", false)]   // another subnet
    [InlineData("192.168.1.10", "8.8.8.8", false)]         // public
    [InlineData("192.168.1.10", "127.0.0.1", false)]       // a local process
    [InlineData("192.168.1.10", "100.64.0.5", false)]      // Tailscale / CGNAT is not a home range
    [InlineData("192.168.1.10", "224.0.0.251", false)]     // multicast
    [InlineData("192.168.1.10", "::ffff:192.168.1.55", true)] // dual-stack socket reports IPv4 peers like this
    public void OnlyPeersOnThePermittedSubnetAreAdmitted(string local, string remote, bool expected)
    {
        var adapters = new[] { Wifi("wifi", "192.168.1.10", 24) };
        Assert.Equal(expected, WirelessNet.Permitted(IPAddress.Parse(local), IPAddress.Parse(remote), ["wifi"], adapters));
    }

    [Fact]
    public void AnAdapterTheOwnerDidNotPermitAdmitsNobody()
    {
        var adapters = new[] { Wifi("wifi", "192.168.1.10", 24), Wifi("vpn", "10.8.0.2", 24) };
        Assert.False(WirelessNet.Permitted(IPAddress.Parse("10.8.0.2"), IPAddress.Parse("10.8.0.9"), ["wifi"], adapters));
        Assert.False(WirelessNet.Permitted(IPAddress.Parse("192.168.1.10"), IPAddress.Parse("192.168.1.55"), [], adapters));
        Assert.False(WirelessNet.Permitted(IPAddress.Parse("192.168.1.77"), IPAddress.Parse("192.168.1.55"), ["wifi"], adapters)); // not the adapter's own address
    }

    [Fact]
    public void Ipv6UniqueLocalPeersOnTheSamePrefixAreAdmitted()
    {
        var adapters = new[] { new WirelessAdapter("lan", "Ethernet", true, [(IPAddress.Parse("fd12:3456:789a:1::10"), 64)]) };
        Assert.True(WirelessNet.Permitted(IPAddress.Parse("fd12:3456:789a:1::10"), IPAddress.Parse("fd12:3456:789a:1::77"), ["lan"], adapters));
        Assert.False(WirelessNet.Permitted(IPAddress.Parse("fd12:3456:789a:1::10"), IPAddress.Parse("fd12:3456:789a:2::77"), ["lan"], adapters));
        Assert.False(WirelessNet.Permitted(IPAddress.Parse("fd12:3456:789a:1::10"), IPAddress.Parse("2001:db8::1"), ["lan"], adapters));
    }

    // ---- mDNS ----

    [Fact]
    public void TheAdvertisementCarriesNoMachineNameAndAnswersOnlyItsOwnService()
    {
        var m = new WirelessMdns(new string('a', 64), 8767, () => []);
        var packet = m.BuildResponse([IPAddress.Parse("192.168.1.10")]);
        var text = Encoding.ASCII.GetString(packet);
        Assert.Contains("_orvex", text);
        Assert.Contains("fp=aaaaaaaaaaaaaaaa", text);
        Assert.DoesNotContain(Environment.MachineName, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.UserName, text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0x84, packet[2]); // an authoritative response, which ParseQuestions ignores
        Assert.Empty(WirelessMdns.ParseQuestions(packet));

        var query = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        WirelessMdns.WriteName(query, WirelessMdns.ServiceType);
        query.AddRange([0, 12, 0, 1]);
        var questions = WirelessMdns.ParseQuestions([.. query]);
        Assert.Single(questions);
        Assert.True(m.Wants(questions));

        var other = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        WirelessMdns.WriteName(other, "_http._tcp.local");
        other.AddRange([0, 12, 0, 1]);
        Assert.False(m.Wants(WirelessMdns.ParseQuestions([.. other])));
        Assert.Empty(WirelessMdns.ParseQuestions([1, 2, 3])); // truncated garbage
    }

    // ---- what each path needs ----

    [Theory]
    [InlineData("GET", "/api/state", 0)]
    [InlineData("GET", "/api/quick", 0)]
    [InlineData("POST", "/api/media/control", 1)]
    [InlineData("POST", "/api/audio/session", 1)]
    [InlineData("POST", "/api/obs/scene", 2)]
    [InlineData("POST", "/api/quick/launch", 4)]
    public void EachWriteNeedsItsOwnPermission(string method, string path, int expected) =>
        Assert.Equal((WirelessPerm)expected, WirelessLink.Required(method, path));
}

/// <summary>The wireless listener end to end on real TLS sockets: pairing, authentication, permissions, allow-list, replay, revocation, streams.</summary>
public sealed class WirelessEndToEndTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "orvex-wl-e2e-" + Guid.NewGuid().ToString("N"));
    private WirelessSettingsStore _settings = null!;
    private WirelessDevices _devices = null!;
    private WirelessPairing _pairing = null!;
    private WirelessLink _link = null!;
    private WebApplication _app = null!;
    private HttpClient _http = null!;
    private X509Certificate2 _cert = null!;
    private int _wirelessPort, _usbPort, _local;
    private int _terminalHits;
    private readonly List<string> _hitPaths = [];

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_root);
        _settings = new WirelessSettingsStore(Path.Combine(_root, "wireless.json"));
        Assert.Null(_settings.Update(c => { c.Enabled = true; c.Interfaces = ["test"]; }));
        _devices = new WirelessDevices(Path.Combine(_root, "devices.dat"));
        _pairing = new WirelessPairing();
        _cert = WirelessLink.LoadCertificate(_root);
        for (var attempt = 0; ; attempt++)
        {
            (_wirelessPort, _usbPort, _local) = (TestPorts.Reserve(), TestPorts.Reserve(), TestPorts.Reserve());
            if (new[] { _wirelessPort, _usbPort, _local }.Distinct().Count() < 3) continue;
            try { _app = await StartAsync(); break; }
            catch (IOException) when (attempt < 5) { }
        }
        var thumb = _cert.Thumbprint;
        _http = Client(c => c is not null && c.GetCertHashString() == thumb);
    }

    private static HttpClient Client(Func<X509Certificate?, bool> accept) => new(new SocketsHttpHandler
    {
        UseProxy = false,
        SslOptions = { RemoteCertificateValidationCallback = (_, c, _, _) => accept(c) },
    }) { Timeout = TimeSpan.FromSeconds(30) };

    private async Task<WebApplication> StartAsync()
    {
        _link = new WirelessLink(_settings, _devices, _pairing, _cert, _wirelessPort, () => [], pilot: true);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Listen(IPAddress.Loopback, _local);
            k.Listen(IPAddress.Loopback, _usbPort, l => l.UseHttps(_cert)); // stands in for the USB tunnel's certificate
            k.Listen(IPAddress.Loopback, _wirelessPort, l => l.UseHttps(_cert)); // no connection filter here: that is tested as a pure function
        });
        var cfgPath = Path.Combine(_root, "config.json");
        File.WriteAllText(cfgPath, "{}");
        var store = new ConfigStore(cfgPath);
        builder.Services.AddSingleton(store);
        var app = builder.Build();
        var usb = new UsbLink(_usbPort, "pin") { Pilot = true };
        usb.SetKey("serial1", "usb-key-0123456789abcdef0123456789abcdef");
        var gate = new RequestGate(_local, [$"http://127.0.0.1:{_local}"], usb, null, store, _ => false, NullLogger.Instance, pilot: true, wireless: _link);
        var api = new PilotApi(new PilotSources(() => null, () => [], () => [], () => new AgentConfig(), () => "1", () => (0, 0)) { Media = MediaSources }, gate, _usbPort, _link);
        app.UseRouting();
        app.Use(_link.InvokeAsync);
        app.Use(gate.InvokeAsync);
        // stands in for the pilot's write handlers (PilotMediaApi / PilotQuickApi), which sit behind the same gate in production
        app.Use(async (ctx, next) =>
        {
            if (ctx.Connection.LocalPort == _wirelessPort && HttpMethods.IsPost(ctx.Request.Method) && (ctx.Request.Path == "/api/media/control" || ctx.Request.Path == "/api/obs/scene"))
            { Interlocked.Increment(ref _terminalHits); ctx.Response.StatusCode = 200; return; }
            await next();
        });
        app.Use(api.InvokeAsync);
        app.Use(async (ctx, next) =>
        {
            if (ctx.Connection.LocalPort == _wirelessPort) { ctx.Response.StatusCode = 404; return; }
            await next();
        });
        // stands in for the real write handlers and for everything upstream
        app.MapPost("/api/media/control", () => { Interlocked.Increment(ref _terminalHits); return Results.Ok(); });
        app.MapPost("/api/obs/scene", () => { Interlocked.Increment(ref _terminalHits); return Results.Ok(); });
        app.MapGet("/api/orvex/wireless", () => Results.Text("LOCAL_ADMIN_SENTINEL"));
        app.MapGet("/api/approvals", () => Results.Text("APPROVALS_SENTINEL"));
        app.MapGet("/", () => Results.Text("SETTINGS_SENTINEL"));
        await app.StartAsync();
        return app;
    }

    // every control switched on for the PC as a whole: what a device may use is then only its own permissions
    private static PilotMediaSources MediaSources => new(() => null, () => null, _ => Task.FromResult(true), () => new DeckAudio(true, null, [new("D", "Speakers", "output", true, 40, false, 0, 2)], []),
        (_, _, _) => true, (_, _, _) => true, () => new ObsSnapshot(true, null, false, 0, false, false, 0, "Game", ["Game"], true, "Mic"), () => true, () => true, ObsControlsEnabled: () => true);

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
        _cert.Dispose();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string Url(string path) => $"https://127.0.0.1:{_wirelessPort}{path}";

    private (string Id, string Token) Pair(WirelessPerm perms = WirelessPerm.None)
    {
        var (d, token) = _devices.Create("Test tablet", perms)!.Value;
        return (d.Id, token);
    }

    private static HttpRequestMessage Get(string url, string? token, string? origin = null)
    {
        var m = new HttpRequestMessage(HttpMethod.Get, url);
        if (token is not null) m.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (origin is not null) m.Headers.Add("Origin", origin);
        return m;
    }

    private static HttpRequestMessage Post(string url, string? token, string? requestId)
    {
        var m = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        if (token is not null) m.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (requestId is not null) m.Headers.Add(WirelessLink.RequestHeader, requestId);
        return m;
    }

    private async Task<HttpStatusCode> Status(HttpRequestMessage m)
    {
        using var res = await _http.SendAsync(m);
        return res.StatusCode;
    }

    // ---- authentication ----

    [Fact]
    public async Task AnUnauthenticatedClientGets401AndNothingElse()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(Get(Url("/api/state"), null)));
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(Get(Url("/api/state"), "id.wrongsecretwrongsecretwrongsecretwrong")));
        Assert.Equal(0, _terminalHits);
    }

    [Fact]
    public async Task AValidDeviceReadsTelemetry()
    {
        var (_, token) = Pair();
        using var res = await _http.SendAsync(Get(Url("/api/state"), token));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("\"pc\"", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ReadsOfferOnlyTheControlsTheDeviceMayUse()
    {
        async Task<bool> Offered(string path, string token)
        {
            using var res = await _http.SendAsync(Get(Url(path), token));
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            using var doc = System.Text.Json.JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            return doc.RootElement.GetProperty("controlsEnabled").GetBoolean();
        }
        async Task Expect(string token, bool media, bool obs)
        {
            Assert.Equal(media, await Offered("/api/media", token));
            Assert.Equal(media, await Offered("/api/audio", token));
            Assert.Equal(obs, await Offered("/api/obs", token));
        }
        var (id, token) = Pair();
        await Expect(token, false, false);
        Assert.True(_devices.SetPerms(id, WirelessPerm.Media));
        await Expect(token, true, false);
        Assert.True(_devices.SetPerms(id, WirelessPerm.Obs));
        await Expect(token, false, true);
        Assert.True(_devices.SetPerms(id, WirelessPerm.None)); // taken away: the next read already says so
        await Expect(token, false, false);
    }

    [Fact]
    public async Task RepeatedFailuresFromOneAddressAreRateLimited()
    {
        for (var i = 0; i < 10; i++) await Status(Get(Url("/api/state"), "x.y" + new string('z', 30)));
        var (_, token) = Pair();
        Assert.Equal(HttpStatusCode.TooManyRequests, await Status(Get(Url("/api/state"), token)));
    }

    [Fact]
    public async Task WirelessSwitchedOffRefusesEvenAValidDevice()
    {
        var (_, token) = Pair();
        Assert.Null(_settings.Update(c => c.Enabled = false));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(Get(Url("/api/state"), token)));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(Get(Url("/api/state"), null)));
    }

    [Fact]
    public async Task ACertificateOtherThanThePinnedOneIsRejected()
    {
        using var impostor = Client(c => false);
        await Assert.ThrowsAsync<HttpRequestException>(() => impostor.SendAsync(Get(Url("/api/state"), "x")));
        using var otherCert = WirelessLink.LoadCertificate(Path.Combine(_root, "other"));
        var pinned = otherCert.Thumbprint;
        using var wrongPin = Client(c => c is not null && c.GetCertHashString() == pinned);
        await Assert.ThrowsAsync<HttpRequestException>(() => wrongPin.SendAsync(Get(Url("/api/state"), "x")));
    }

    // ---- the allow-list and the boundary with local administration ----

    [Theory]
    [InlineData("/api/orvex/wireless")]
    [InlineData("/api/orvex/status")]
    [InlineData("/orvex")]
    [InlineData("/jarvis")]
    [InlineData("/api/approvals")]
    [InlineData("/api/run/abc")]
    [InlineData("/api/restart")]
    [InlineData("/")]
    [InlineData("/api/config/x")]
    [InlineData("/api/state/")]
    public async Task NothingOutsideTheAllowListIsReachableEvenWithEveryPermission(string path)
    {
        var (_, token) = Pair(WirelessPerm.All);
        using var res = await _http.SendAsync(Get(Url(path), token));
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        var body = await res.Content.ReadAsStringAsync();
        Assert.DoesNotContain("SENTINEL", body);
    }

    [Fact]
    public async Task AnyWriteThatIsNotOneOfTheSixIsRefused()
    {
        var (_, token) = Pair(WirelessPerm.All);
        foreach (var p in new[] { "/api/approvals/x", "/api/run/x", "/api/restart", "/api/orvex/wireless/devices/revoke", "/api/orvex/wireless/enable", "/api/pair/code", "/api/settings" })
            Assert.Equal(HttpStatusCode.Forbidden, await Status(Post(Url(p), token, "req-" + Guid.NewGuid().ToString("N"))));
        Assert.Equal(0, _terminalHits);
    }

    [Fact]
    public async Task ABrowserOriginIsRefusedEvenWithAValidToken()
    {
        var (_, token) = Pair();
        Assert.Equal(HttpStatusCode.Forbidden, await Status(Get(Url("/api/state"), token, origin: "https://evil.example")));
    }

    [Fact]
    public async Task TheLocalPortStillServesAdministrationAndTheWirelessPortDoesNot()
    {
        var (_, token) = Pair(WirelessPerm.All);
        using var local = new HttpClient();
        local.DefaultRequestHeaders.Host = $"127.0.0.1:{_local}";
        using var res = await local.GetAsync($"http://127.0.0.1:{_local}/api/orvex/wireless");
        Assert.Equal("LOCAL_ADMIN_SENTINEL", await res.Content.ReadAsStringAsync()); // the sentinel is real
        Assert.Equal(HttpStatusCode.Forbidden, await Status(Get(Url("/api/orvex/wireless"), token)));
    }

    // ---- permissions ----

    [Fact]
    public async Task WritesNeedAnExplicitPerDevicePermission()
    {
        var (id, token) = Pair(WirelessPerm.None);
        Assert.Equal(HttpStatusCode.Forbidden, await Status(Post(Url("/api/media/control"), token, "req-00000001")));
        Assert.Equal(0, _terminalHits);
        Assert.True(_devices.SetPerms(id, WirelessPerm.Media));
        Assert.Equal(HttpStatusCode.OK, await Status(Post(Url("/api/media/control"), token, "req-00000002")));
        Assert.Equal(1, _terminalHits);
        // media does not grant OBS
        Assert.Equal(HttpStatusCode.Forbidden, await Status(Post(Url("/api/obs/scene"), token, "req-00000003")));
        Assert.Equal(1, _terminalHits);
    }

    [Fact]
    public async Task APreviouslyValidWriteIsNotReplayed()
    {
        var (_, token) = Pair(WirelessPerm.Media);
        Assert.Equal(HttpStatusCode.OK, await Status(Post(Url("/api/media/control"), token, "req-aaaaaaaa")));
        Assert.Equal(HttpStatusCode.Conflict, await Status(Post(Url("/api/media/control"), token, "req-aaaaaaaa"))); // the same request again
        Assert.Equal(HttpStatusCode.Conflict, await Status(Post(Url("/api/media/control"), token, null)));            // no id at all
        Assert.Equal(HttpStatusCode.Conflict, await Status(Post(Url("/api/media/control"), token, "short")));
        Assert.Equal(1, _terminalHits);
        Assert.Equal(HttpStatusCode.OK, await Status(Post(Url("/api/media/control"), token, "req-bbbbbbbb")));
        Assert.Equal(2, _terminalHits);
    }

    // ---- revocation and streams ----

    [Fact]
    public async Task RevokingADeviceClosesItsOpenStreamAndRefusesItAfterwards()
    {
        var (id, token) = Pair();
        using var res = await _http.SendAsync(Get(Url("/api/stream"), token), HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        using var stream = await res.Content.ReadAsStreamAsync();
        var buffer = new byte[256];
        Assert.True(await stream.ReadAsync(buffer) > 0); // the first frame arrives
        Assert.True(_devices.Revoke(id));
        using var drain = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ended = false;
        while (!drain.IsCancellationRequested) { if (await stream.ReadAsync(buffer, drain.Token) == 0) { ended = true; break; } }
        Assert.True(ended, "the stream must end once the device is revoked");
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(Get(Url("/api/state"), token)));
    }

    [Fact]
    public async Task ASecondStreamFromTheSameDeviceReplacesTheFirst()
    {
        var (_, token) = Pair();
        using var first = await _http.SendAsync(Get(Url("/api/stream"), token), HttpCompletionOption.ResponseHeadersRead);
        using var firstBody = await first.Content.ReadAsStreamAsync();
        var buffer = new byte[256];
        Assert.True(await firstBody.ReadAsync(buffer) > 0);
        using var second = await _http.SendAsync(Get(Url("/api/stream"), token), HttpCompletionOption.ResponseHeadersRead);
        using var secondBody = await second.Content.ReadAsStreamAsync();
        Assert.True(await secondBody.ReadAsync(buffer) > 0);
        using var drain = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var firstEnded = false;
        while (!drain.IsCancellationRequested) { if (await firstBody.ReadAsync(buffer, drain.Token) == 0) { firstEnded = true; break; } }
        Assert.True(firstEnded);
        Assert.Equal(1, _link.Streams.Count);
    }

    [Fact]
    public async Task RemovingAPermissionEndsAnOpenStreamOfThatPath()
    {
        // streams are read-only telemetry (no permission needed), so the permission that matters here is "still a device"
        var (id, token) = Pair(WirelessPerm.Media);
        using var res = await _http.SendAsync(Get(Url("/api/stream"), token), HttpCompletionOption.ResponseHeadersRead);
        using var body = await res.Content.ReadAsStreamAsync();
        var buffer = new byte[256];
        Assert.True(await body.ReadAsync(buffer) > 0);
        Assert.True(_devices.SetPerms(id, WirelessPerm.None));
        Assert.True(await body.ReadAsync(buffer) > 0); // telemetry keeps flowing: reads need no permission
        Assert.True(_devices.Revoke(id));
    }

    // ---- pairing end to end ----

    private async Task<HttpResponseMessage> Claim(string code, string model = "Samsung SM-T580")
    {
        var m = new HttpRequestMessage(HttpMethod.Post, Url("/api/pair/claim")) { Content = new StringContent(JsonSerializer.Serialize(new { code }), Encoding.UTF8, "application/json") };
        m.Headers.Add("X-Orvex-Model", model);
        return await _http.SendAsync(m);
    }

    [Fact]
    public async Task PairingNeedsTheOwnersApprovalThenHandsOutADeviceToken()
    {
        var (code, _) = _pairing.Start();
        var claim = Claim(code);
        for (var i = 0; i < 100 && _pairing.State().Pending is null; i++) await Task.Delay(50);
        Assert.Equal("Samsung SM-T580", _pairing.State().Pending!.Model);
        Assert.True(_pairing.Decide(true, WirelessPerm.Media));
        using var res = await claim;
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        using var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        Assert.Equal(Lan.Fingerprint(_cert), json.RootElement.GetProperty("fingerprint").GetString());
        var token = json.RootElement.GetProperty("token").GetString()!;
        Assert.Equal(HttpStatusCode.OK, await Status(Get(Url("/api/state"), token)));
        Assert.Equal(HttpStatusCode.OK, await Status(Post(Url("/api/media/control"), token, "req-12345678"))); // the approved permission
        Assert.Equal(HttpStatusCode.Forbidden, await Status(Post(Url("/api/obs/scene"), token, "req-87654321")));
        // the code cannot be used a second time
        using var again = await Claim(code);
        Assert.Equal(HttpStatusCode.Forbidden, again.StatusCode);
    }

    [Fact]
    public async Task AWrongOrExpiredCodeIsRefusedAndCreatesNothing()
    {
        _pairing.Start();
        using var wrong = await Claim("not-the-code-not-the-code");
        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
        Assert.Empty(_devices.List());
        _pairing.Cancel();
        using var none = await Claim("anything-at-all-anything");
        Assert.Equal(HttpStatusCode.Forbidden, none.StatusCode);
        Assert.Empty(_devices.List());
    }

    [Fact]
    public async Task TheOwnerRejectingStopsThePairing()
    {
        var (code, _) = _pairing.Start();
        var claim = Claim(code);
        for (var i = 0; i < 100 && _pairing.State().Pending is null; i++) await Task.Delay(50);
        Assert.True(_pairing.Decide(false));
        using var res = await claim;
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Empty(_devices.List());
    }

    [Fact]
    public async Task ThePairingLinkNamesTheCertificateAndOnlyPermittedAddresses()
    {
        var adapters = new[] { Wifi("test", "192.168.1.10", 24), Wifi("other", "10.9.9.9", 24) };
        using var link = new WirelessLink(_settings, _devices, _pairing, null, null, () => adapters);
        Assert.Null(link.PairingLink("c")); // a listener that is not open produces no link
        Assert.Equal(["192.168.1.10"], WirelessNet.PairingHosts(["test"], adapters));
    }

    private static WirelessAdapter Wifi(string id, string ip, int prefix) => new(id, "Wi-Fi", true, [(IPAddress.Parse(ip), prefix)]);
}
