namespace ORVEX.Agent;

/// <summary>
/// Restricted pilot profile of this fork (see docs/custom/SECURITY.md). Deny by default for everything the tablet can
/// reach: over USB it may only <c>GET</c> a short list of read-only paths; the Wi-Fi listener is never opened; webhooks,
/// command/macro execution and the trackpad are refused on every channel (the two narrow exceptions, each off by default on
/// the PC, are answering a real permission request and the deck's fixed key presses, D-14). The decision is made in
/// <see cref="RequestGate"/> / <see cref="UsbLink"/>, before routing, so a hidden or modified UI cannot widen it.
/// <para>On by default. It can only be switched off by the environment variable <c>ORVEX_PILOT=off</c> of the agent's
/// own process: no config value, API call or tablet request can do it.</para>
/// </summary>
internal static class PilotProfile
{
    /// <summary>The default for new gates, links and monitors (read once at start; tests construct them with an explicit value).</summary>
    public static bool Active { get; set; } = FromEnvironment(Environment.GetEnvironmentVariable("ORVEX_PILOT"));

    /// <summary>On unless the variable says exactly <c>off</c> (any letter case); empty, unknown or <c>0</c> keep it on.</summary>
    internal static bool FromEnvironment(string? value) => !string.Equals(value?.Trim(), "off", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Release repositories whose binaries the agent may install over itself. None is shipped: add ORVEX's own repository
    /// when its signed releases exist. Not configurable (the config's <c>updates.repo</c> only selects among these).
    /// </summary>
    public static ISet<string> TrustedUpdateRepos { get; } = new HashSet<string>(ShippedUpdateRepos, StringComparer.OrdinalIgnoreCase);

    /// <summary>What a build trusts before anything adds to it; apart so that a test can tell the two.</summary>
    internal static string[] ShippedUpdateRepos => [];

    /// <summary>
    /// What the tablet may reach through the USB tunnel while the profile is on: <c>GET</c> only, exact paths
    /// (so <c>/api/state/x</c>, <c>/api/config/…</c> or a trailing slash are refused, not routed).
    /// </summary>
    public static bool PhoneAllowed(string method, PathString path)
    {
        // the six multimedia writes (each still needs PilotControls.MediaControls on the PC, checked where it runs)
        // plus Phase 09's three: the OBS scene, an approved OBS microphone's mute, one approved shortcut (each needs its own switch on the PC)
        if (HttpMethods.IsPost(method)) return path == "/api/media/control" || path == "/api/audio/master" || path == "/api/audio/session" || path == "/api/audio/output"
            || path == "/api/obs/scene" || path == "/api/obs/mic" || path == "/api/quick/launch" || path == "/api/deck/press"
            || path == "/api/approvals/decide"; // Phase 13B: allow once / deny one real request (the agent checks the switches, the device permission and the request itself)
        if (!HttpMethods.IsGet(method)) return false;
        return path == "/api/media" || path == "/api/media/art" || path == "/api/audio" || path == "/api/obs" || path == "/api/state" || path == "/api/stream" || path == "/api/config" || path == "/api/work" || path == "/api/procs" || path == "/api/gaming"
            || path == "/api/quick" || path == "/api/quick/icon" || path == "/api/deck" || path == "/api/approvals";
    }

    /// <summary>
    /// Paths that run commands, macros, keystrokes, installs or remote input. Refused on every channel, the local
    /// port included, so the settings page cannot start them either while the pilot is on.
    /// </summary>
    public static bool Blocked(PathString path) =>
        path.StartsWithSegments("/api/run") || path.StartsWithSegments("/api/controls/command")
        || path.StartsWithSegments("/api/trackpad") || path.StartsWithSegments("/api/procs/kill")
        || path.StartsWithSegments("/api/apps/open") || path.StartsWithSegments("/api/widget")
        || path.StartsWithSegments("/api/shortcuts/test") || path.StartsWithSegments("/api/phone/install")
        || path.StartsWithSegments("/api/docker") || path.StartsWithSegments("/api/ha/toggle")
        || path.StartsWithSegments("/api/mqtt/action") || path.StartsWithSegments("/api/steam/launch")
        || path.StartsWithSegments("/api/rules/test") || path.StartsWithSegments("/api/charge/test")
        || path.StartsWithSegments("/api/clipboard") || path.StartsWithSegments("/api/adb")
        || path.StartsWithSegments("/api/phone-mic/setup") || path.StartsWithSegments("/api/phone/open");

    /// <summary>
    /// The serials of physical USB devices in <c>adb devices -l</c> output: authorized (<c>device</c>), carrying adb's own
    /// <c>usb:</c> transport field, and not shaped like a network serial. A saved or explicitly configured network serial,
    /// an mDNS service or an emulator has no <c>usb:</c> field and is never returned, whatever name it goes by.
    /// </summary>
    public static HashSet<string> PhysicalUsbSerials(string devicesLong)
    {
        var serials = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in devicesLong.Split((char)10).Skip(1))
        {
            var parts = line.Split((char[])[' ', (char)9, (char)13], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3 && parts[1] == "device" && !AgentConfig.IsNetworkSerial(parts[0])
                && parts.Skip(2).Any(x => x.StartsWith("usb:", StringComparison.Ordinal)))
                serials.Add(parts[0]);
        }
        return serials;
    }

    /// <summary>A session row without what it waits for, its title or its process id (they can carry commands and prompts).</summary>
    public static AgentSession Redact(AgentSession s) => s with { WaitingFor = null, Title = null, Pid = null };

    public static IReadOnlyList<AgentSession> Redact(IReadOnlyList<AgentSession> rows) => rows.Select(Redact).ToList();
}
