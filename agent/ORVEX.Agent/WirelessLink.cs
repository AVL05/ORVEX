using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Connections;

namespace ORVEX.Agent;

/// <summary>
/// The dedicated wireless listener of Phase 11 (docs/custom/WIRELESS.md). It is NOT the inherited Wi-Fi API: that stays closed
/// under the pilot profile. This listener exists only when the owner enabled it on this computer and permitted at least one
/// adapter; it speaks TLS with its own certificate (the tablet pins its SHA-256 fingerprint, learned from the pairing link) and
/// serves a closed list: the pairing claim, and the same read-only paths and six pilot writes the USB tunnel serves, each
/// gated by a per-device permission. Authentication, rate limiting, origin checks, write de-duplication and revocation all
/// happen in <see cref="InvokeAsync"/>, before <see cref="RequestGate"/> and <see cref="PilotApi"/>; nothing else is routable.
/// </summary>
internal sealed class WirelessLink : IDisposable
{
    internal const string DeviceItem = "orvex.wireless.device";
    internal const string PermsItem = "orvex.wireless.perms";
    internal const string RequestHeader = "X-Orvex-Req";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public WirelessSettingsStore Settings { get; }
    public WirelessDevices Devices { get; }
    public WirelessPairing Pairing { get; }
    public WirelessStreams Streams { get; } = new();
    public WirelessLimiter Limiter { get; } = new();
    public WirelessReplayGuard Replay { get; } = new();

    /// <summary>The port the listener actually opened this run, or null when it is not open (disabled, no adapter, port problem).</summary>
    public int? Port { get; }
    public X509Certificate2? Certificate { get; }
    public string? Fingerprint { get; }
    private readonly Func<IReadOnlyList<WirelessAdapter>> _adapters;
    private readonly bool? _pilot;
    private bool Pilot => _pilot ?? PilotProfile.Active;

    public WirelessLink(WirelessSettingsStore settings, WirelessDevices devices, WirelessPairing pairing, X509Certificate2? cert, int? port,
        Func<IReadOnlyList<WirelessAdapter>>? adapters = null, bool? pilot = null)
    {
        _pilot = pilot;
        Settings = settings;
        Devices = devices;
        Pairing = pairing;
        Certificate = cert;
        Port = cert is null ? null : port;
        Fingerprint = cert is null ? null : Lan.Fingerprint(cert);
        _adapters = adapters ?? WirelessNet.AdaptersCached;
        Devices.Revoked += id => { Streams.CloseAll(id); Replay.Forget(id); };
    }

    public void Dispose() => Certificate?.Dispose();

    /// <summary>Loads or creates the listener's own certificate (<c>wireless-cert.pfx</c>, ECDSA P-256), separate from the USB tunnel's.</summary>
    public static X509Certificate2 LoadCertificate(string dir)
    {
        var path = Path.Combine(dir, "wireless-cert.pfx");
        if (File.Exists(path))
        {
            AppPaths.RestrictToOwner(path);
            try { return X509CertificateLoader.LoadPkcs12FromFile(path, null, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable); }
            catch (CryptographicException) { /* corrupt: recreate */ }
        }
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var req = new CertificateRequest("CN=ORVEX wireless", key, HashAlgorithmName.SHA256);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, false));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        Directory.CreateDirectory(dir);
        using (var dst = AppPaths.CreatePrivate(path)) dst.Write(cert.Export(X509ContentType.Pfx));
        return X509CertificateLoader.LoadPkcs12FromFile(path, null, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable);
    }

    // ---- the connection filter: before TLS, so a peer outside the permitted subnets never gets a handshake ----

    public ConnectionDelegate ConnectionFilter(ConnectionDelegate next) => async ctx =>
    {
        if (ctx.RemoteEndPoint is IPEndPoint remote && ctx.LocalEndPoint is IPEndPoint local
            && Settings.Get() is { Enabled: true } s && WirelessNet.Permitted(local.Address, remote.Address, s.Interfaces, _adapters()))
        {
            if (Limiter.Blocked(WirelessNet.Unmap(remote.Address).ToString())) { ctx.Abort(); return; }
            await next(ctx);
            return;
        }
        ctx.Abort();
    };

    // ---- what each path needs ----

    /// <summary>The permission a (method, path) needs; <see cref="WirelessPerm.None"/> means any paired device (read-only telemetry).</summary>
    internal static WirelessPerm Required(string method, PathString path)
    {
        // the approval list shows the exact action a permission request asks for, so even reading it needs the permission
        if (path == "/api/approvals" || path == "/api/approvals/decide") return WirelessPerm.Approvals;
        if (path == "/api/deck" || path == "/api/deck/press") return WirelessPerm.Deck; // the list already says which application is in front
        if (!HttpMethods.IsPost(method)) return WirelessPerm.None;
        if (path == "/api/media/control" || path == "/api/audio/master" || path == "/api/audio/session" || path == "/api/audio/output") return WirelessPerm.Media;
        if (path == "/api/obs/scene" || path == "/api/obs/mic") return WirelessPerm.Obs;
        if (path == "/api/quick/launch") return WirelessPerm.Quick;
        return WirelessPerm.All; // not a wireless write at all (cannot be reached: PilotProfile.PhoneAllowed refuses it first)
    }

    internal enum Verdict { Allowed, Unauthorized, Forbidden, TooMany, Replay }

    /// <summary>
    /// Everything except the pairing claim, as a pure function of the request: used by the middleware and, with the same
    /// header, by open streams once a second (so revoking a device, removing a permission or switching wireless off ends them).
    /// </summary>
    internal (Verdict Verdict, WirelessDevice? Device) Check(string method, PathString path, string? authorization, string remote, string origin, bool secFetch)
    {
        var s = Settings.Get();
        if (!s.Enabled || Port is null || !Pilot) return (Verdict.Forbidden, null);
        if (origin.Length > 0 || secFetch) return (Verdict.Forbidden, null); // a browser page, not the app
        if (!PilotProfile.PhoneAllowed(method, path)) return (Verdict.Forbidden, null);
        if (Limiter.Blocked(remote)) return (Verdict.TooMany, null);
        var device = Devices.Authenticate(authorization);
        if (device is null) { Limiter.Fail(remote); return (Verdict.Unauthorized, null); }
        if ((Required(method, path) & ~device.Perms) != WirelessPerm.None) return (Verdict.Forbidden, device);
        return (Verdict.Allowed, device);
    }

    /// <summary>Re-check for an open stream: no side effects on the failure limiter or replay cache.</summary>
    public bool StillAllowed(string method, PathString path, string? authorization)
    {
        var s = Settings.Get();
        if (!s.Enabled || Port is null || !Pilot || !PilotProfile.PhoneAllowed(method, path)) return false;
        var device = Devices.Authenticate(authorization);
        return device is not null && (Required(method, path) & ~device.Perms) == WirelessPerm.None;
    }

    internal static string Remote(HttpContext ctx) => ctx.Connection.RemoteIpAddress is { } ip ? WirelessNet.Unmap(ip).ToString() : "?";

    public static bool WasAuthorized(HttpContext ctx) => ctx.Items.ContainsKey(DeviceItem);

    /// <summary>The device id of a request that passed <see cref="InvokeAsync"/>.</summary>
    public static string? DeviceOf(HttpContext ctx) => ctx.Items.TryGetValue(DeviceItem, out var d) ? d as string : null;

    /// <summary>
    /// Whether the caller may use a control, for what a read tells the panel (a request that did not come over wireless has no
    /// device permissions to miss). Only honesty of the interface: the write itself is refused by <see cref="Check"/>.
    /// </summary>
    internal static bool Offers(HttpContext ctx, WirelessPerm perm) =>
        !WasAuthorized(ctx) || (ctx.Items.TryGetValue(PermsItem, out var p) && p is WirelessPerm have && (have & perm) == perm);

    // ---- the middleware ----

    public async Task InvokeAsync(HttpContext ctx, Func<Task> next)
    {
        if (Port is not { } port || ctx.Connection.LocalPort != port) { await next(); return; }
        var req = ctx.Request;
        var remote = Remote(ctx);
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (!req.IsHttps) { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return; }

        if (HttpMethods.IsPost(req.Method) && req.Path == "/api/pair/claim")
        {
            await ClaimAsync(ctx, remote);
            return;
        }

        var (verdict, device) = Check(req.Method, req.Path, req.Headers.Authorization, remote, req.Headers.Origin.ToString(),
            req.Headers.ContainsKey("Sec-Fetch-Site") || req.Headers.ContainsKey("Sec-Fetch-Mode"));
        if (verdict == Verdict.Allowed && HttpMethods.IsPost(req.Method))
        {
            // every write carries a fresh request id; a repeat is refused, never executed twice
            if (!Replay.TryAccept(device!.Id, req.Headers[RequestHeader].ToString())) verdict = Verdict.Replay;
        }
        if (verdict != Verdict.Allowed)
        {
            ctx.Response.StatusCode = verdict switch
            {
                Verdict.Unauthorized => StatusCodes.Status401Unauthorized,
                Verdict.TooMany => StatusCodes.Status429TooManyRequests,
                Verdict.Replay => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status403Forbidden,
            };
            return;
        }
        ctx.Items[DeviceItem] = device!.Id;
        ctx.Items[PermsItem] = device.Perms;
        await next();
    }

    private async Task ClaimAsync(HttpContext ctx, string remote)
    {
        var req = ctx.Request;
        var s = Settings.Get();
        if (!s.Enabled || req.ContentLength is null or > 1024 || req.Headers.Origin.Count > 0) { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return; }
        if (Limiter.Blocked(remote)) { ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests; return; }
        string? code = null;
        try { code = (await req.ReadFromJsonAsync<PairClaim>(ctx.RequestAborted))?.Code; }
        catch (Exception e) when (e is JsonException or BadHttpRequestException or IOException or InvalidOperationException) { }
        if (code is not { Length: > 0 and <= 64 }) { Limiter.Fail(remote); ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return; }

        var (outcome, perms) = await Pairing.ClaimAsync(code, req.Headers["X-Orvex-Model"].ToString(), remote, ctx.RequestAborted);
        if (outcome == ClaimOutcome.Invalid) Limiter.Fail(remote);
        if (outcome != ClaimOutcome.Approved) { ctx.Response.StatusCode = outcome == ClaimOutcome.TimedOut ? StatusCodes.Status408RequestTimeout : StatusCodes.Status403Forbidden; return; }
        if (Devices.Create(req.Headers["X-Orvex-Model"].ToString(), perms) is not { } made) { ctx.Response.StatusCode = StatusCodes.Status409Conflict; return; }
        Limiter.Reset(remote);
        ctx.Response.ContentType = "application/json; charset=utf-8";
        await ctx.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            enabled = true,
            pc = "ORVEX",
            port = Port,
            token = made.Token,
            fingerprint = Fingerprint,
            hosts = WirelessNet.PairingHosts(s.Interfaces, _adapters()),
            preferred = s.PreferredTransport,
        }, Json), ctx.RequestAborted);
    }

    /// <summary>The pairing link shown as text and QR on this computer: certificate fingerprint, port, addresses and the one-time code.</summary>
    public string? PairingLink(string code)
    {
        if (Fingerprint is null || Port is null) return null;
        var hosts = WirelessNet.PairingHosts(Settings.Get().Interfaces, _adapters());
        if (hosts.Count == 0) return null;
        return "io.github.avl05.orvex://pair?v=1&pc=" + Uri.EscapeDataString("ORVEX") + "&fp=" + Fingerprint + "&port=" + Port
            + "&h=" + string.Join(",", hosts.Select(Uri.EscapeDataString)) + "&c=" + code;
    }
}
