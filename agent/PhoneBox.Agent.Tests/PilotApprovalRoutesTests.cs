using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using PhoneBox.Agent;

/// <summary>Phase 13B.1: authorization through the real USB and Wi-Fi routes of the pilot (real Kestrel, TLS, device tokens), with a fake approval source.</summary>
public sealed class PilotApprovalRoutesTests : IAsyncLifetime
{
    private const string UsbKey = "usb-key-0123456789abcdef0123456789abcdef";
    private const string SessionKey = "claude:" + PilotApprovalCoreTests.Sid;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pb-aprv-" + Guid.NewGuid().ToString("N"));
    private readonly AgentConfig _cfg = new();
    private readonly PilotApprovals _store = new();
    private WirelessDevices _devices = null!;
    private WebApplication _app = null!;
    private X509Certificate2 _cert = null!;
    private HttpClient _http = null!;
    private int _usb, _wifi;
    private int _req;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_root);
        var settings = new WirelessSettingsStore(Path.Combine(_root, "wireless.json"));
        Assert.Null(settings.Update(c => { c.Enabled = true; c.Interfaces = ["test"]; }));
        _devices = new WirelessDevices(Path.Combine(_root, "devices.dat"));
        _cert = WirelessLink.LoadCertificate(_root);
        int local;
        do { (_wifi, _usb, local) = (UsbLink.FreeLoopbackPort(), UsbLink.FreeLoopbackPort(), UsbLink.FreeLoopbackPort()); } while (new[] { _wifi, _usb, local }.Distinct().Count() < 3);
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
        var usb = new UsbLink(_usb, "pin") { Pilot = true };
        usb.SetKey("serial1", UsbKey);
        var gate = new RequestGate(local, [$"http://127.0.0.1:{local}"], usb, null, store, _ => false, NullLogger.Instance, pilot: true, wireless: link);
        var session = new AgentSession(SessionKey, "claude", "n", "ORVEX", "waiting", null, 1, 1, Pid: 500);
        var api = new PilotApi(new PilotSources(() => null, () => [session], () => [], () => _cfg, () => "1", () => (0, 0), Approvals: _store), gate, _usb, link);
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
        Assert.False(ask.IsCompleted); // not consumed by a revoked device
        // another authorized device may still answer it
        var (_, other) = Device(WirelessPerm.Approvals);
        Assert.Equal(HttpStatusCode.OK, (await Send(_wifi, "POST", "/api/approvals/decide", other, Body(r, "deny"))).Code);
        Assert.Equal("deny", (await ask).Decision);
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
}
