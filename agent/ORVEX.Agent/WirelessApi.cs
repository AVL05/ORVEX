using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ORVEX.Agent;

/// <summary>
/// The local-only management API of the wireless transport (loopback port, same-origin pages only; <see cref="RequestGate"/>
/// refuses everything else). It is never served on the wireless port: <see cref="WirelessLink"/> ends every request there before
/// routing, and <see cref="Map"/> answers 404 to anything that arrives on another port.
/// </summary>
internal static class WirelessApi
{
    private static readonly JsonSerializerOptions Out = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    internal const string FirewallRuleName = "ORVEX Wireless";

    internal sealed record EnableRequest(bool? Enabled);
    internal sealed record InterfacesRequest(List<string>? Ids);
    internal sealed record PreferredRequest(string? Value);
    internal sealed record DecisionRequest(bool? Approve, bool? Media, bool? Obs, bool? Quick, bool? Approvals = null, bool? Deck = null);
    internal sealed record PermsRequest(string? Id, bool? Media, bool? Obs, bool? Quick, bool? Approvals = null, bool? Deck = null);
    internal sealed record RevokeRequest(string? Id);

    private static string[] Perms(WirelessPerm p) =>
        new[] { (WirelessPerm.Media, "media"), (WirelessPerm.Obs, "obs"), (WirelessPerm.Quick, "quick"), (WirelessPerm.Approvals, "approvals"), (WirelessPerm.Deck, "deck") }.Where(x => p.HasFlag(x.Item1)).Select(x => x.Item2).ToArray();

    internal static WirelessPerm ToPerm(bool? media, bool? obs, bool? quick, bool? approvals = null, bool? deck = null) =>
        (media == true ? WirelessPerm.Media : 0) | (obs == true ? WirelessPerm.Obs : 0) | (quick == true ? WirelessPerm.Quick : 0) | (approvals == true ? WirelessPerm.Approvals : 0) | (deck == true ? WirelessPerm.Deck : 0);

    private static readonly Lock FirewallGate = new();
    private static (long At, bool? Found) _firewall;

    /// <summary>
    /// Whether what netsh printed is a rule for this program: one left by an agent in another folder lets nothing through to this one.
    /// The labels are in the language of Windows and accents arrive in the console's code page, so only the path is read, and loosely there.
    /// </summary>
    internal static bool RuleIsFor(string netsh, string? exe)
    {
        if (string.IsNullOrEmpty(exe) || !netsh.Contains(FirewallRuleName, StringComparison.OrdinalIgnoreCase)) return false;
        var path = string.Concat(exe.Select(c => c < 128 ? System.Text.RegularExpressions.Regex.Escape(c.ToString()) : ".{1,3}"));
        return System.Text.RegularExpressions.Regex.IsMatch(netsh, @":\s+" + path + @"\s*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Multiline);
    }

    /// <summary>Whether the ORVEX-specific inbound rule for this program exists (<c>netsh ... show rule</c> needs no administrator). Null when it cannot be read.</summary>
    internal static bool? FirewallRuleFound()
    {
        if (!OperatingSystem.IsWindows()) return null;
        lock (FirewallGate)
        {
            if (Environment.TickCount64 - _firewall.At < 10_000 && _firewall.At != 0) return _firewall.Found;
            bool? found = null;
            try
            {
                var psi = new ProcessStartInfo("netsh", ["advfirewall", "firewall", "show", "rule", $"name={FirewallRuleName}", "verbose"])
                    { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
                using var p = Process.Start(psi);
                if (p is not null)
                {
                    var text = p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(4000)) { try { p.Kill(); } catch (InvalidOperationException) { } }
                    else found = p.ExitCode == 0 && RuleIsFor(text, Environment.ProcessPath);
                }
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { }
            _firewall = (Environment.TickCount64, found);
            return found;
        }
    }

    internal static object Status(WirelessLink link, int localPort, int usbPort)
    {
        var s = link.Settings.Get();
        var adapters = WirelessNet.Adapters();
        var pairing = link.Pairing.State();
        string? text = null, qr = null;
        if (pairing.Active && link.Port is not null)
        {
            // the code is produced when the session starts; a status call only re-reads what is shown
            text = _lastLink;
            qr = text is null ? null : PairingCodes.Svg(text);
        }
        return new
        {
            enabled = s.Enabled,
            listening = link.Port is not null,
            port = s.Port,
            activePort = link.Port,
            restartNeeded = s.Enabled != (link.Port is not null) || (link.Port is not null && link.Port != s.Port),
            noAdapter = s.Enabled && s.Interfaces.Count == 0,
            preferred = s.PreferredTransport,
            fingerprint = link.Fingerprint,
            check = link.Fingerprint is null ? null : PairingCodes.Check(link.Fingerprint),
            adapters = adapters.Select(a => new { a.Id, a.Name, a.Suggested, selected = s.Interfaces.Contains(a.Id), addresses = a.Addresses.Select(x => x.Address.ToString()).ToArray() }),
            firewall = new { rule = FirewallRuleName, found = FirewallRuleFound() },
            pairing = new
            {
                active = pairing.Active, expiresAt = pairing.ExpiresAt, link = text, qr,
                pending = pairing.Pending is { } p ? new { p.Model, p.Remote, p.Since } : null,
            },
            devices = link.Devices.List().Select(d => new { d.Id, d.Name, perms = Perms(d.Perms), d.CreatedAt, d.LastSeen }),
            streams = link.Streams.Count,
            reserved = new[] { localPort, usbPort },
        };
    }

    private static string? _lastLink;

    internal static string Diagnostics(WirelessLink link, int localPort, int usbPort)
    {
        var s = link.Settings.Get();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Wireless: {(s.Enabled ? "enabled" : "disabled")} · listener {(link.Port is { } p ? $"open on port {p}" : "closed")} · restart needed: {s.Enabled != (link.Port is not null)}");
        sb.AppendLine($"Permitted adapters: {s.Interfaces.Count} · devices: {link.Devices.List().Count} · open streams: {link.Streams.Count}");
        sb.AppendLine($"Certificate: {(link.Fingerprint is { } f ? PairingCodes.Check(f) + "…" : "-")} · firewall rule \"{FirewallRuleName}\": {(FirewallRuleFound() is { } r ? (r ? "present" : "absent") : "unknown")}");
        sb.AppendLine($"Local port {localPort} and USB tunnel {usbPort} are never served on the wireless port.");
        return sb.ToString();
    }

    private static async Task<T?> Body<T>(HttpRequest req, int max = 1024) where T : class
    {
        if (req.ContentType is null || !req.ContentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) || req.ContentLength is null || req.ContentLength > max) return null;
        try { return await JsonSerializer.DeserializeAsync<T>(req.Body, Strict, req.HttpContext.RequestAborted); } catch (JsonException) { return null; }
    }

    private static IResult NotSaved() =>
        Results.Json(new { error = "the change could not be saved: check the disk; after a restart the tablets may need to pair again" }, Out, statusCode: 500);

    public static void Map(WebApplication app)
    {
        var endpoint = app.Services.GetRequiredService<AgentEndpoint>();
        var link = app.Services.GetRequiredService<WirelessLink>();
        var usb = app.Services.GetRequiredService<UsbLink>();
        bool Local(HttpContext ctx) => ctx.Connection.LocalPort == endpoint.Port;

        app.MapGet("/api/orvex/wireless", (HttpContext ctx) => Local(ctx) ? Results.Json(Status(link, endpoint.Port, usb.Port), Out) : Results.NotFound());
        app.MapGet("/api/orvex/wireless/diagnostics", (HttpContext ctx) => Local(ctx) ? Results.Text(Diagnostics(link, endpoint.Port, usb.Port), "text/plain; charset=utf-8") : Results.NotFound());

        app.MapPost("/api/orvex/wireless/enable", async (HttpContext ctx) =>
        {
            if (!Local(ctx)) return Results.NotFound();
            if (await Body<EnableRequest>(ctx.Request) is not { Enabled: { } on }) return Results.BadRequest(new { error = "invalid" });
            if (on && link.Settings.Get().Interfaces.Count == 0) return Results.BadRequest(new { error = "choose at least one network adapter first" });
            if (link.Settings.Update(c => c.Enabled = on, endpoint.Port, usb.Port) is { } problem) return Results.BadRequest(new { error = problem });
            if (!on) link.Pairing.Cancel();
            return Results.Json(new { ok = true, enabled = on, restartNeeded = on != (link.Port is not null) }, Out);
        });
        app.MapPost("/api/orvex/wireless/interfaces", async (HttpContext ctx) =>
        {
            if (!Local(ctx)) return Results.NotFound();
            if (await Body<InterfacesRequest>(ctx.Request, 4096) is not { Ids: { } ids }) return Results.BadRequest(new { error = "invalid" });
            var known = WirelessNet.Adapters().Select(a => a.Id).ToHashSet();
            if (ids.Any(i => !known.Contains(i))) return Results.BadRequest(new { error = "unknown adapter" });
            if (link.Settings.Update(c => { c.Interfaces = ids; if (ids.Count == 0) c.Enabled = false; }) is { } problem) return Results.BadRequest(new { error = problem });
            return Results.Json(new { ok = true }, Out);
        });
        app.MapPost("/api/orvex/wireless/preferred", async (HttpContext ctx) =>
        {
            if (!Local(ctx)) return Results.NotFound();
            if (await Body<PreferredRequest>(ctx.Request) is not { Value: { } v }) return Results.BadRequest(new { error = "invalid" });
            return link.Settings.Update(c => c.PreferredTransport = v) is { } problem ? Results.BadRequest(new { error = problem }) : Results.Json(new { ok = true }, Out);
        });
        app.MapPost("/api/orvex/wireless/pairing/start", (HttpContext ctx) =>
        {
            if (!Local(ctx)) return Results.NotFound();
            if (link.Port is null || !link.Settings.Get().Enabled) return Results.Json(new { error = "wireless is not active: enable it and restart the agent" }, Out, statusCode: 409);
            var (code, _) = link.Pairing.Start();
            _lastLink = link.PairingLink(code);
            if (_lastLink is null) { link.Pairing.Cancel(); return Results.Json(new { error = "no permitted adapter has a home network address" }, Out, statusCode: 409); }
            return Results.Json(new { ok = true }, Out);
        });
        app.MapPost("/api/orvex/wireless/pairing/cancel", (HttpContext ctx) =>
        {
            if (!Local(ctx)) return Results.NotFound();
            link.Pairing.Cancel();
            _lastLink = null;
            return Results.Json(new { ok = true }, Out);
        });
        app.MapPost("/api/orvex/wireless/pairing/decision", async (HttpContext ctx) =>
        {
            if (!Local(ctx)) return Results.NotFound();
            if (await Body<DecisionRequest>(ctx.Request) is not { Approve: { } approve } r) return Results.BadRequest(new { error = "invalid" });
            if (!link.Pairing.Decide(approve, ToPerm(r.Media, r.Obs, r.Quick, r.Approvals, r.Deck))) return Results.Json(new { error = "nothing is waiting" }, Out, statusCode: 409);
            if (approve) _lastLink = null;
            return Results.Json(new { ok = true }, Out);
        });
        app.MapPost("/api/orvex/wireless/devices/perms", async (HttpContext ctx) =>
        {
            if (!Local(ctx)) return Results.NotFound();
            if (await Body<PermsRequest>(ctx.Request) is not { Id: { Length: > 0 and <= 24 } id } r) return Results.BadRequest(new { error = "invalid" });
            if (link.Devices.List().All(d => d.Id != id)) return Results.NotFound();
            return link.Devices.SetPerms(id, ToPerm(r.Media, r.Obs, r.Quick, r.Approvals, r.Deck)) ? Results.Json(new { ok = true }, Out) : NotSaved();
        });
        app.MapPost("/api/orvex/wireless/devices/revoke", async (HttpContext ctx) =>
        {
            if (!Local(ctx)) return Results.NotFound();
            if (await Body<RevokeRequest>(ctx.Request) is not { Id: { Length: > 0 and <= 24 } id }) return Results.BadRequest(new { error = "invalid" });
            if (link.Devices.List().All(d => d.Id != id)) return Results.NotFound();
            return link.Devices.Revoke(id) ? Results.Json(new { ok = true }, Out) : NotSaved();
        });
    }
}
