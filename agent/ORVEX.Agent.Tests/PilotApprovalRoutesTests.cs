using System.Net;
using System.Net.Http.Headers;
using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ORVEX.Agent;

/// <summary>Phase 13B.1: authorization through the real USB and Wi-Fi routes of the pilot (real Kestrel, TLS, device tokens), with a fake approval source.</summary>
public sealed class PilotApprovalRoutesTests : IAsyncLifetime
{
    private const string UsbKey = "usb-key-0123456789abcdef0123456789abcdef";
    private const string SessionKey = "claude:" + PilotApprovalCoreTests.Sid;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "orvex-aprv-" + Guid.NewGuid().ToString("N"));
    private readonly AgentConfig _cfg = new();
    private readonly PilotApprovals _store = new();
    private WirelessDevices _devices = null!;
    private WebApplication _app = null!;
    private X509Certificate2 _cert = null!;
    private HttpClient _http = null!;
    private int _usb, _wifi;
    private int _req;
    private UsbLink _usbLink = null!;
    private PilotApi _api = null!;
    private long _tick = 1_000_000;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_root);
        var settings = new WirelessSettingsStore(Path.Combine(_root, "wireless.json"));
        Assert.Null(settings.Update(c => { c.Enabled = true; c.Interfaces = ["test"]; }));
        _devices = new WirelessDevices(Path.Combine(_root, "devices.dat"));
        _cert = WirelessLink.LoadCertificate(_root);
        int local;
        (_wifi, _usb, local) = (TestPorts.Reserve(), TestPorts.Reserve(), TestPorts.Reserve());
        var link = new WirelessLink(settings, _devices, new WirelessPairing(), _cert, _wifi, () => [], pilot: true);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Listen(IPAddress.Loopback, local);
            k.Listen(IPAddress.Loopback, _usb, l => l.UseHttps(_cert));
            k.Listen(IPAddress.Loopback, _wifi, l => l.UseHttps(_cert));
        });
        var cfgPath = Path.Combine(_root, "config.json"); File.WriteAllText(cfgPath, "{}");
        var store = new ConfigStore(cfgPath);
        _app = builder.Build();
        var usb = _usbLink = new UsbLink(_usb, "pin") { Pilot = true };
        usb.SetKey("serial1", UsbKey);
        var gate = new RequestGate(local, [$"http://127.0.0.1:{local}"], usb, null, store, _ => false, NullLogger.Instance, pilot: true, wireless: link);
        var session = new AgentSession(SessionKey, "claude", "n", "ORVEX", "waiting", null, 1, 1, Pid: 500);
        var api = new PilotApi(new PilotSources(() => null, () => [session], () => [], () => _cfg, () => "1", () => (0, 0), Approvals: _store), gate, _usb, link) { UsbMayDecide = true };
        api.Tick = () => Interlocked.Read(ref _tick);
        _api = api;
        api.WireApprovals();
        _app.UseRouting(); _app.Use(link.InvokeAsync); _app.Use(gate.InvokeAsync); _app.Use(api.InvokeAsync);
        _app.Use(async (HttpContext ctx, RequestDelegate next) => { ctx.Response.StatusCode = 404; await Task.CompletedTask; });
        await _app.StartAsync();
        var thumb = _cert.Thumbprint;
        _http = new HttpClient(new SocketsHttpHandler { UseProxy = false, SslOptions = { RemoteCertificateValidationCallback = (_, c, _, _) => c is not null && c.GetCertHashString() == thumb } });
    }

    public async Task DisposeAsync() { _http.Dispose(); await _app.StopAsync(); await _app.DisposeAsync(); _cert.Dispose(); try { Directory.Delete(_root, true); } catch (IOException) { } }

    private PilotControlsConfig C => _cfg.PilotControls;

    private async Task<(HttpStatusCode Code, string Body)> Send(int port, string method, string path, string token, string? json = null)
    {
        using var req = new HttpRequestMessage(new HttpMethod(method), $"https://127.0.0.1:{port}{path}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (port == _wifi && method == "POST") req.Headers.Add(WirelessLink.RequestHeader, "req-" + (++_req).ToString("D8"));
        if (json is not null) req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        using var res = await _http.SendAsync(req);
        return (res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    private (string Id, string Token) Device(WirelessPerm perms) { var (d, t) = _devices.Create("tablet", perms)!.Value; return (d.Id, t); }

    private static PilotRequest Req(string id = "aaaaaaaaaaaa", long ttl = 60_000)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return new(id, "1111111111111111", "claude", SessionKey, new ApprovalSpec("bash", @"C:\w\ORVEX", Command: "git status"), now, now + ttl);
    }

    private static string Body(PilotRequest r, string decision, string? digest = null) =>
        JsonSerializer.Serialize(new { id = r.Id, digest = digest ?? PilotApprovals.Digest(r), decision });

    private async Task<(Task<PilotAnswer> Ask, PilotRequest R)> Offer(int port, string token)
    {
        await Send(port, "GET", "/api/approvals", token); // the tablet is there
        var r = Req(); var ask = _store.RequestAsync(r, CancellationToken.None);
        await Send(port, "GET", "/api/approvals", token); // and has been shown this request: only then may it answer
        return (ask, r);
    }

    // ---------------- USB: the owner's two switches, the key ----------------

    [Fact]
    public async Task UsbIsClosedUntilBothSwitchesAreOnAndNeverWithoutTheKey()
    {
        var r = Req();
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_usb, "GET", "/api/approvals", UsbKey)).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_usb, "POST", "/api/approvals/decide", UsbKey, Body(r, "allow"))).Code);
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse((await Send(_usb, "GET", "/api/work", UsbKey)).Body).RootElement.GetProperty("approvals").ValueKind);
        C.RemoteApprovals = true;
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_usb, "GET", "/api/approvals", UsbKey)).Code); // the master switch alone does not open USB
        C.RemoteApprovalsUsb = true;
        Assert.Equal(HttpStatusCode.OK, (await Send(_usb, "GET", "/api/approvals", UsbKey)).Code);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(_usb, "GET", "/api/approvals", "wrong")).Code);
    }

    [Fact]
    public async Task AFullDecisionOverUsbIsBoundToDigestAndConsumedOnce()
    {
        C.RemoteApprovals = true; C.RemoteApprovalsUsb = true;
        var (ask, r) = await Offer(_usb, UsbKey);
        var list = JsonDocument.Parse((await Send(_usb, "GET", "/api/approvals", UsbKey)).Body).RootElement.GetProperty("pending");
        Assert.Equal(1, list.GetArrayLength());
        var card = list[0];
        Assert.Contains(@"C:\w\ORVEX", card.GetProperty("detail").GetString()); Assert.Contains("git status", card.GetProperty("detail").GetString());
        Assert.Equal(PilotApprovals.Digest(r), card.GetProperty("digest").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await Send(_usb, "POST", "/api/approvals/decide", UsbKey, Body(r, "allow", "0000000000000000"))).Code);   // another digest
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(_usb, "POST", "/api/approvals/decide", UsbKey, Body(r, "always"))).Code);                    // never "always"
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(_usb, "POST", "/api/approvals/decide", UsbKey, Body(r, "allow") + new string(' ', 600))).Code);
        Assert.False(ask.IsCompleted);
        Assert.Equal(HttpStatusCode.OK, (await Send(_usb, "POST", "/api/approvals/decide", UsbKey, Body(r, "allow"))).Code);
        Assert.Equal("allow", (await ask).Decision);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(_usb, "POST", "/api/approvals/decide", UsbKey, Body(r, "allow"))).Code); // replay
        Assert.Equal(HttpStatusCode.Conflict, (await Send(_usb, "POST", "/api/approvals/decide", UsbKey, Body(r, "deny"))).Code);
    }

    [Fact]
    public async Task TurningTheSwitchOffRefusesTheAnswerAndClosesWhatIsPending()
    {
        C.RemoteApprovals = true; C.RemoteApprovalsUsb = true;
        var (ask, r) = await Offer(_usb, UsbKey);
        C.RemoteApprovals = false; // revoked between the tablet looking and answering
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_usb, "POST", "/api/approvals/decide", UsbKey, Body(r, "allow"))).Code);
        Assert.Empty(_store.Pending()); // refused, and with nobody authorized any more every read closes it (the agent also sweeps each second)
        Assert.Null((await ask).Decision);
        Assert.Equal("cancelled", _store.Recent().Last().Outcome);
    }

    // ---------------- Wi-Fi: the same rules through the real device tokens ----------------

    [Fact]
    public async Task AWifiDeviceNeedsItsOwnApprovalsPermissionEvenToLook()
    {
        C.RemoteApprovals = true; // USB stays off: Wi-Fi does not depend on it
        var (id, token) = Device(WirelessPerm.Media | WirelessPerm.Obs | WirelessPerm.Quick); // every permission but approvals
        var r = Req();
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_wifi, "GET", "/api/approvals", token)).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_wifi, "POST", "/api/approvals/decide", token, Body(r, "allow"))).Code);
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse((await Send(_wifi, "GET", "/api/work", token)).Body).RootElement.GetProperty("approvals").ValueKind);
        Assert.True(_devices.SetPerms(id, WirelessPerm.Approvals));
        Assert.Equal(HttpStatusCode.OK, (await Send(_wifi, "GET", "/api/approvals", token)).Code);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(_wifi, "GET", "/api/approvals", "not-a-device-token")).Code);
    }

    [Fact]
    public async Task AWifiDeviceRevokedWhileAnAnswerIsInFlightCannotCompleteIt()
    {
        C.RemoteApprovals = true;
        var (id, token) = Device(WirelessPerm.Approvals);
        var (ask, r) = await Offer(_wifi, token);
        Assert.Equal(1, JsonDocument.Parse((await Send(_wifi, "GET", "/api/approvals", token)).Body).RootElement.GetProperty("pending").GetArrayLength());
        Assert.True(_devices.SetPerms(id, WirelessPerm.None)); // the owner revokes it
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_wifi, "POST", "/api/approvals/decide", token, Body(r, "allow"))).Code);
        // another authorized device may still answer it
        var (_, other) = Device(WirelessPerm.Approvals); // not present until it looks: presence is per device
        Assert.Empty(_store.Pending());
        Assert.Null((await ask).Decision);
    }

    [Fact]
    public async Task AUsbKeyIsNotAWifiDeviceAndAWifiTokenIsNotAUsbKey()
    {
        C.RemoteApprovals = true; C.RemoteApprovalsUsb = true;
        var (_, token) = Device(WirelessPerm.Approvals);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(_wifi, "GET", "/api/approvals", UsbKey)).Code);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(_usb, "GET", "/api/approvals", token)).Code);
    }

    [Fact]
    public async Task TheWorkFrameCarriesOnlyWhatTheCardShowsAndHistoryWithoutContent()
    {
        C.RemoteApprovals = true; C.RemoteApprovalsUsb = true;
        var (ask, r) = await Offer(_usb, UsbKey);
        _store.Delegate("claude", SessionKey, "Change a file", "this kind of action stays on the PC");
        var work = JsonDocument.Parse((await Send(_usb, "GET", "/api/work", UsbKey)).Body).RootElement.GetProperty("approvals");
        Assert.Equal(1, work.GetProperty("pending").GetArrayLength());
        var recent = work.GetProperty("recent")[0];
        Assert.Equal("delegated", recent.GetProperty("outcome").GetString()); Assert.False(recent.GetProperty("confirmed").GetBoolean());
        Assert.DoesNotContain("git status", recent.GetRawText());
        _store.CancelAll("test"); await ask;
    }

    // ---------------- audit findings M1: device identity ----------------

    [Fact]
    public async Task InProductionTheUsbKeyNeverDecidesWhateverTheSwitchesSay()
    {
        _api.UsbMayDecide = false;
        C.RemoteApprovals = true; C.RemoteApprovalsUsb = true;
        var r = Req();
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_usb, "GET", "/api/approvals", UsbKey)).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_usb, "POST", "/api/approvals/decide", UsbKey, Body(r, "allow"))).Code);
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse((await Send(_usb, "GET", "/api/work", UsbKey)).Body).RootElement.GetProperty("approvals").ValueKind);
    }

    [Fact]
    public async Task ARequestThatWasNeverShownToTheDeviceCannotBeAnsweredByIt()
    {
        C.RemoteApprovals = true;
        var (_, a) = Device(WirelessPerm.Approvals); var (_, b) = Device(WirelessPerm.Approvals);
        var (ask, r) = await Offer(_wifi, a); // B never listed it
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_wifi, "POST", "/api/approvals/decide", b, Body(r, "allow"))).Code);
        Assert.False(ask.IsCompleted);
        _store.CancelAll("test"); await ask;
    }

    [Fact]
    public async Task PermissionTakenAwayAndGivenBackDoesNotReviveWhatWasShownBefore()
    {
        C.RemoteApprovals = true;
        var (id, a) = Device(WirelessPerm.Approvals); var (_, b) = Device(WirelessPerm.Approvals);
        var (ask, r) = await Offer(_wifi, a);
        await Send(_wifi, "GET", "/api/approvals", b); // keeps the request alive while A changes
        Assert.True(_devices.SetPerms(id, WirelessPerm.None));
        Assert.True(_devices.SetPerms(id, WirelessPerm.Approvals));
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_wifi, "POST", "/api/approvals/decide", a, Body(r, "allow"))).Code);
        await Send(_wifi, "GET", "/api/approvals", a); // shown again, under the new permission
        Assert.Equal(HttpStatusCode.OK, (await Send(_wifi, "POST", "/api/approvals/decide", a, Body(r, "deny"))).Code);
        Assert.Equal("deny", (await ask).Decision);
    }

    // ---------------- the body of a decision is still being read when the credential is revoked ----------------

    private Task Reading()
    {
        var seen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.ReadingDecision = () => seen.TrySetResult();
        return seen.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private sealed class SlowBody(string json, Task release) : HttpContent
    {
        private readonly byte[] _b = Encoding.UTF8.GetBytes(json);
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.WriteAsync(_b.AsMemory(0, 10)); await stream.FlushAsync();
            await release; // the credential changes before the rest of the body arrives
            await stream.WriteAsync(_b.AsMemory(10)); await stream.FlushAsync();
        }
        protected override bool TryComputeLength(out long length) { length = _b.Length; return true; }
    }

    private async Task<HttpStatusCode> PostSlow(int port, string token, string json, Task release)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"https://127.0.0.1:{port}/api/approvals/decide") { Content = new SlowBody(json, release) };
        req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (port == _wifi) req.Headers.Add(WirelessLink.RequestHeader, "req-" + (++_req).ToString("D8"));
        using var res = await _http.SendAsync(req);
        return res.StatusCode;
    }

    [Fact]
    public async Task AUsbKeyRevokedWhileTheBodyIsBeingReadCannotConsumeTheRequest()
    {
        C.RemoteApprovals = true; C.RemoteApprovalsUsb = true;
        var (ask, r) = await Offer(_usb, UsbKey);
        var release = new TaskCompletionSource();
        var reading = Reading();
        var post = PostSlow(_usb, UsbKey, Body(r, "allow"), release.Task);
        await reading; // rotating earlier would be refused by the gate (401) instead of by the handler
        _usbLink.SetKey("serial1", "usb-key-rotated-0123456789abcdef012345"); // the key is rotated mid-request
        release.SetResult();
        Assert.Equal(HttpStatusCode.Forbidden, await post);
        _store.Sweep(); // the agent's one-second tick
        Assert.Null((await ask).Decision); // nobody is authorized any more: it is cancelled, not allowed
        Assert.Equal("cancelled", _store.Recent().Last().Outcome);
    }

    [Fact]
    public async Task AWifiDeviceRevokedWhileTheBodyIsBeingReadCannotConsumeTheRequestButAnotherPresentDeviceCan()
    {
        C.RemoteApprovals = true;
        var (idA, a) = Device(WirelessPerm.Approvals); var (_, b) = Device(WirelessPerm.Approvals);
        var (ask, r) = await Offer(_wifi, a);
        await Send(_wifi, "GET", "/api/approvals", b); // B is present too
        var release = new TaskCompletionSource();
        var reading = Reading();
        var post = PostSlow(_wifi, a, Body(r, "allow"), release.Task);
        await reading;
        Assert.True(_devices.Revoke(idA));
        release.SetResult();
        Assert.Equal(HttpStatusCode.Forbidden, await post); // a revoked device is refused
        Assert.Single(_store.Pending()); // still valid: B is authorized and present
        Assert.Equal(HttpStatusCode.OK, (await Send(_wifi, "POST", "/api/approvals/decide", b, Body(r, "deny"))).Code);
        Assert.Equal("deny", (await ask).Decision);
    }

    [Fact]
    public async Task TwoAuthorizedDevicesAnsweringTheSameRequestConsumeItOnce()
    {
        C.RemoteApprovals = true;
        var (_, a) = Device(WirelessPerm.Approvals); var (_, b) = Device(WirelessPerm.Approvals);
        var (ask, r) = await Offer(_wifi, a); await Send(_wifi, "GET", "/api/approvals", b);
        var codes = await Task.WhenAll(Send(_wifi, "POST", "/api/approvals/decide", a, Body(r, "allow")), Send(_wifi, "POST", "/api/approvals/decide", b, Body(r, "deny")));
        Assert.Equal(1, codes.Count(c => c.Code == HttpStatusCode.OK));
        Assert.Equal(1, codes.Count(c => c.Code == HttpStatusCode.Conflict));
        Assert.NotNull((await ask).Decision);
    }

    [Fact]
    public async Task PresenceIsPerDeviceAndRevokingTheOnlyPresentOneClosesTheRequest()
    {
        C.RemoteApprovals = true;
        var (idA, a) = Device(WirelessPerm.Approvals); var (_, b) = Device(WirelessPerm.Approvals); // B may answer but has never looked
        var (ask, r) = await Offer(_wifi, a);
        Assert.Single(_store.Pending());
        Assert.True(_devices.SetPerms(idA, WirelessPerm.None));
        Assert.Empty(_store.Pending()); // B being authorized is not B being there
        Assert.Null((await ask).Decision);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(_wifi, "POST", "/api/approvals/decide", b, Body(r, "allow"))).Code);
    }

    [Fact]
    public async Task ADecisionPostNeverRestoresPresence()
    {
        C.RemoteApprovals = true; C.RemoteApprovalsUsb = true;
        var (ask, r) = await Offer(_usb, UsbKey);
        Interlocked.Add(ref _tick, 6000); // the tablet stopped looking more than 5 s ago
        Assert.Empty(_store.Pending());
        Assert.Null((await ask).Decision);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(_usb, "POST", "/api/approvals/decide", UsbKey, Body(r, "allow"))).Code);
        // and that POST did not make the tablet "present" again: a new request finds nobody
        var ask2 = _store.RequestAsync(Req("bbbbbbbbbbbb"), CancellationToken.None);
        Assert.Null((await ask2).Decision); Assert.Empty(_store.Pending());
        await Send(_usb, "GET", "/api/approvals", UsbKey); // only looking brings it back
        var ask3 = _store.RequestAsync(Req("cccccccccccc"), CancellationToken.None);
        Assert.Single(_store.Pending()); _store.CancelAll("test"); await ask3;
    }
}
