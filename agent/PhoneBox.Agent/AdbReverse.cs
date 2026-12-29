using System.Diagnostics;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// While a phone is connected over USB, keeps an "adb reverse tcp:8765 tcp:&lt;USB port&gt;" rule in place so that
/// 127.0.0.1:8765 on the phone reaches this agent's USB port, and reads the key the phone's app sends there (see
/// <see cref="UsbLink"/>). When a phone is newly plugged in, wakes it and opens the panel
/// (unless Settings › Display › open on connect is off).
/// </summary>
public sealed class AdbReverse(ConfigStore cfg, ILogger<AdbReverse> log, AgentEndpoint? endpoint = null, UsbLink? usb = null,
    IHostApplicationLifetime? lifetime = null) : BackgroundService
{
    /// <summary>Restricted pilot profile: only physical USB devices (by adb's own transport field) are ever used.</summary>
    internal bool Pilot { get; init; } = PilotProfile.Active;

    /// <summary>The Windows physical-USB fallback is available (see <see cref="PilotUsbTransport"/>); tests can force it on or off.</summary>
    internal bool Windows { get; init; } = OperatingSystem.IsWindows();
    /// <summary>Present Windows USB devices with an ADB interface (the tests replace it).</summary>
    internal Func<IReadOnlyList<UsbAdbDevice>?> WindowsAdbDevices { get; init; } = WindowsAdbInterfaces.Present;
    /// <summary>How long one adb host-protocol exchange may take in the pilot.</summary>
    internal TimeSpan ServerTimeout { get; init; } = TimeSpan.FromSeconds(8);
    /// <summary>Which process owns the server end of a loopback connection (tests replace it).</summary>
    internal Func<int, int, int?> TcpOwner { get; init; } = LoopbackTcpOwner.ServerPid;
    // only a server on this computer can be correlated with this computer's USB devices
    private bool WindowsFallback => Windows && ServerPort() is not null;
    /// <summary>The local adb server's port as adb itself would pick it, or null for a server elsewhere (the tests replace it).</summary>
    internal Func<int?> ServerPort { get; init; } = AdbServerPort;

    // ---- pilot state: the adb server this agent verified, the phones verified on it, the rules it created ----
    private AdbServerLink? _link;
    private volatile IReadOnlyDictionary<string, PilotUsbBinding> _bound = new Dictionary<string, PilotUsbBinding>();
    private int _linkFailures;
    private long _nextLinkAttempt;
    /// <summary>A reverse rule this pilot session created (adb accepted its no-rebind request), and where: phone, transport, server.</summary>
    private sealed record Owned(string TransportId, long Generation, string Target);
    private readonly Dictionary<string, Owned> _owned = [];

    /// <summary>The four adb questions the identification asks, answered by the verified server link.</summary>
    private static PilotUsbTransport.AdbRun LinkRun(AdbServerLink link) => (args, ct) => args switch
    {
        ["devices", "-l"] => link.HostAsync("host:devices-l", ct),
        ["-d", "get-serialno"] => link.HostAsync("host-usb:get-serialno", ct),
        ["-t", var id, "get-serialno"] => link.HostAsync("host-transport-id:" + id + ":get-serialno", ct),
        ["-t", var id, "get-state"] => link.HostAsync("host-transport-id:" + id + ":get-state", ct),
        _ => throw new IOException("pilot: that adb query is not allowed"),
    };

    /// <summary>
    /// adb on one phone; <paramref name="args"/> start with <c>-s</c> and the serial. Outside the pilot that is the adb
    /// command line, as before. In the pilot nothing runs the command line: the phone must be one verified on the live
    /// server link, only the few calls the pilot needs are allowed, they are sent to its transport id on that server, and
    /// the ones that change the phone are preceded by a fresh identification on the same link.
    /// </summary>
    private async Task<string> AdbOn(string adb, IEnumerable<string> args, CancellationToken ct, bool anyExit = false)
    {
        if (!Pilot) return await Adb(adb, args, ct, anyExit);
        var all = args.ToArray();
        if (all.Length < 3 || all[0] != "-s" || !_bound.TryGetValue(all[1], out var binding))
            throw new IOException("pilot: the phone is not a verified physical USB device");
        if (_link is not { Alive: true } link || link.Generation != binding.Generation)
            throw new IOException("pilot: the adb server changed or was lost; the selection is no longer valid");
        var rest = all.Skip(2).ToArray();
        var (service, answer, writes) = rest switch
        {
            ["reverse", "--list"] => ("reverse:list-forward", AdbServerLink.Answer.Prefixed, false),
            // never replaces: adbd answers FAIL when the phone already has a rule for that port (see ReverseRule)
            ["reverse", Rule, var target] when target == TargetRule => ($"reverse:forward:norebind:{Rule};{target}", AdbServerLink.Answer.Status, true),
            ["shell", "getprop", "ro.build.version.sdk"] => ("shell:getprop ro.build.version.sdk", AdbServerLink.Answer.Stream, false),
            ["shell", "pm", "path", UsbLink.Package] => ("shell:pm path " + UsbLink.Package, AdbServerLink.Answer.Stream, false),
            ["shell", "dumpsys", "package", UsbLink.Package] => ("shell:dumpsys package " + UsbLink.Package, AdbServerLink.Answer.Stream, false),
            ["shell", "content", "query", "--uri", UsbLink.KeyUri] => ("shell:content query --uri " + UsbLink.KeyUri, AdbServerLink.Answer.Stream, false),
            ["shell", "content", "insert", "--uri", UsbLink.PinUri, "--bind", var pin] when System.Text.RegularExpressions.Regex.IsMatch(pin, "^fp:s:[0-9A-Za-z:+/=_-]{1,200}$")
                => ($"shell:content insert --uri {UsbLink.PinUri} --bind {pin}", AdbServerLink.Answer.Stream, true),
            _ => throw new IOException("pilot: that adb command is not allowed"),
        };
        if (writes && !await PilotUsbTransport.StillValidAsync(binding, LinkRun(link), WindowsFallback, WindowsAdbDevices, ct))
        {
            _bound = _bound.Where(kv => kv.Key != binding.Serial).ToDictionary(kv => kv.Key, kv => kv.Value);
            throw new IOException("pilot: the phone's USB identity changed");
        }
        return await link.DeviceAsync(binding.TransportId, service, answer, ct);
    }

    public const string PanelActivity = "net.oxog.phonebox.deskpanel/.MainActivity";
    private const string HomeAlias = "net.oxog.phonebox.deskpanel/.HomeAlias";
    private readonly HashSet<string> _homeSet = [];
    private readonly HashSet<string> _awakeSet = [];
    /// <summary>Phones this agent process has already woken since it started (see LightPanel).</summary>
    private readonly HashSet<string> _seen = [];
    private volatile string[] _missingApp = [];

    /// <summary>Connected phones that do not have the PhoneBox app yet (installed from Settings, e.g. after winget / Scoop).</summary>
    public string[] MissingApp => _missingApp;
    private const string Rule = "tcp:8765";
    private string TargetRule => $"tcp:{usb?.Port ?? endpoint?.Port ?? 8765}";
    private readonly Dictionary<string, long> _keyTriedAt = []; // serial -> when its key was last asked for (Ensure only)
    private readonly HashSet<string> _oldApp = [];              // phones already told that their app is too old
    private readonly HashSet<string> _reverseSet = [];          // phones whose reverse rule this agent set (read only for Android 5 and 6)
    private readonly Dictionary<string, int> _sdk = [];         // serial -> Android API level, asked once per connection
    private readonly Dictionary<string, string> _transport = []; // serial -> adb transport id its remembered rule was set on
    // serial -> API level of each attached phone this agent set its rule on, kept when Settings › Phone connection
    // selects another phone (_reverseSet and _sdk follow the selection), so a stop can still take that rule off
    private readonly Dictionary<string, int> _setHere = [];
    // phones a "reverse" command was sent to that has not answered (cancelled by a stop, or timed out): the adb server
    // may have applied it, so a stop removes it too (removing a rule that isn't there does no harm)
    private readonly HashSet<string> _pending = [];
    private readonly string _originalsPath = Path.Combine(cfg.DataDir, "standby-originals.json");
    private Dictionary<string, string>? _originals;
    private Dictionary<string, string> Originals => _originals ??= LoadOriginals();
    internal const long KeyRetryMs = 30_000;
    // asked again now and then even when known: an app whose data was cleared has a new key and no pin, and can't say so
    internal const long KeyRefreshMs = 120_000;

    private string _lastState = "";
    private volatile string[] _devices = [];
    private volatile string[] _all = [];

    public bool Connected => _devices.Length > 0;
    /// <summary>Why the phone is missing from adb although it reports in over Wi-Fi (see <see cref="UsbDoctor"/>), or null.</summary>
    public string? UsbProblem => UsbDoctor.Diagnose(ChargeGuard.LastReport, Connected, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    private string? _lastProblem;
    public string Devices => string.Join(", ", _devices);
    /// <summary>The last state line the lifecycle reported (what the log says), for the local diagnostics page.</summary>
    public string? LastState => _lastState;
    /// <summary>Connected phones after the deviceSerial filter (the phone mic picks the first one).</summary>
    public string[] DeviceList => _devices;
    /// <summary>All attached devices, before the deviceSerial filter (for the settings page).</summary>
    public string[] AllDevices => _all;
    public event Action? StateChanged;

    /// <summary>
    /// True for a minute after Windows starts ending the session (shutdown, restart, sign-out). A process started then
    /// can't initialize, and Windows shows "adb.exe - Application Error (0xc0000142)" for it (#179), so no adb is
    /// started. Windows sends no event when a shutdown is cancelled (an app refused to close); if the agent is still
    /// running after the minute, the session went on, and adb runs again.
    /// </summary>
    internal static bool SessionEnding
    {
        get { var since = Interlocked.Read(ref _endingSince); return since != 0 && Clock() - since < EndingWindowMs; }
    }

    internal static void MarkSessionEnding() => Interlocked.Exchange(ref _endingSince, Math.Max(1, Clock()));
    internal static Func<long> Clock { get; set; } = () => Environment.TickCount64;
    internal const long EndingWindowMs = 60_000;
    internal static void ResetSessionEnding() => Interlocked.Exchange(ref _endingSince, 0); // tests
    private static long _endingSince;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
#if WINDOWS
        Microsoft.Win32.SystemEvents.SessionEnding += (_, _) => MarkSessionEnding();
        // after a suspend the adb connection and the USB bus need a moment: look again at once, not after a long back-off
        Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == Microsoft.Win32.PowerModes.Resume) Nudge(); };
#endif
        // rounds end on their own token too: a stop cancels the one that is running, so the rule can come off before
        // the agent's port closes instead of after it (RemoveBeforeThePortCloses)
        using var rounds = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _rounds = rounds;
        lifetime?.ApplicationStopping.Register(RemoveBeforeThePortCloses);
        if (!Pilot) TakeHandoff(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        while (!ct.IsCancellationRequested && !_stopping)
        {
            // while the session is ending nothing is started; the loop goes on, for a shutdown that is cancelled
            if (SessionEnding) { await Task.Delay(TimeSpan.FromSeconds(4), ct); continue; }
            try { await _round.WaitAsync(ct); }
            catch (OperationCanceledException) { return; }
            try { if (!_stopping) await Ensure(rounds.Token); }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Report($"adb error: {ex.Message}"); }
            finally { _round.Release(); }
            await Task.Delay(TimeSpan.FromSeconds(4), ct);
        }
    }

    private volatile bool _stopping;
    private volatile CancellationTokenSource? _rounds;
    private readonly SemaphoreSlim _round = new(1, 1); // one Ensure round at a time, and none while the rule comes off

    /// <summary>
    /// A regular stop (Quit in the tray, an update, a restart) takes this agent's rule off the phone. Left behind, it
    /// points at a port nobody listens on any more; the panel keeps connecting there, and the adb server stops
    /// answering everyone (the next agent included) until it is restarted. It has to happen when the stop begins:
    /// the agent's port closes before the services are stopped, and the adb server hung within a second of that.
    /// </summary>
    private void RemoveBeforeThePortCloses()
    {
        _stopping = true; // a round that is still running sets no rule from here on (see Ensure)
        // That round also uses _reverseSet and _sdk, which are not shared safely, so it is cancelled (its adb calls end
        // at once) and the rule comes off once it has stopped. The callbacks of the cancel run on the thread pool, not
        // on this thread (the tray's UI thread on Quit). Should it still not have stopped within the (bounded) wait,
        // the rule is tried again in StopAsync, after the loop ended.
        try { _ = _rounds?.CancelAsync(); }
        catch (ObjectDisposedException) { } // the loop has already ended
        if (!_round.Wait(RoundStopWait)) return;
        try
        {
            // on the thread pool: Quit in the tray stops the agent from the UI thread, whose context the awaits
            // inside would wait for while this blocks it. Not done within StopBudget and a second (a busy thread
            // pool), StopAsync waits for the rest; no round can start meanwhile, the loop ends on _stopping.
            _cleanup = Task.Run(() => RemoveOwnRulesAsync(CancellationToken.None));
            _cleanup.Wait(StopBudget + TimeSpan.FromSeconds(1));
        }
        catch (AggregateException) { }
        finally { _round.Release(); }
    }

    private volatile Task? _cleanup; // the removal started when the stop began

    /// <summary>How long a stop may spend taking the rule off the phones, all of them together (tests give more).</summary>
    internal TimeSpan StopBudget { get; init; } = TimeSpan.FromSeconds(3);
    /// <summary>How long the start of a stop waits for a cancelled round to end before leaving the rule to StopAsync.</summary>
    internal TimeSpan RoundStopWait { get; init; } = TimeSpan.FromSeconds(2);

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _stopping = true;
        await base.StopAsync(cancellationToken);
        if (_cleanup is { } started)
        {
            try { await started.WaitAsync(cancellationToken); }
            catch (OperationCanceledException) { } // the host's own shutdown deadline
        }
        // no lifetime (the tests), or a round was still running when the stop began: the loop has ended now
        else await RemoveOwnRulesAsync(cancellationToken);
    }

    internal async Task RemoveOwnRulesAsync(CancellationToken ct)
    {
        if (Pilot)
        {
            // The pilot never removes a reverse rule, on any path (stop, cancel, unplug, server change, error): adb has no
            // compare-and-delete, so a removal could take down a rule that is not this session's. Orphaned rule: accepted.
            if (_owned.Count > 0) log.LogInformation("pilot: stopping; the reverse rule this session created stays on the tablet (see PILOT-PROCEDURE.md)");
            return;
        }
        // The selected phones, and any other attached phone this agent set its rule on: Settings › Phone connection may
        // have switched to another phone since, which leaves the earlier one out of _devices with the rule still on it.
        var attached = _all;
        var phones = _devices.Union(_setHere.Keys.Where(attached.Contains)).Union(_pending.Where(attached.Contains)).ToArray();
        if (SessionEnding || phones.Length == 0 || FindAdb(cfg.Get().AdbPath) is not { } adb) return;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(StopBudget); // the agent is closing: never hold that up for long
        // Android 5 and 6 can't list their rules (see Ensure; asking even drops the connection): the one this agent set
        // is remembered instead. So is the rule on a phone whose version isn't known (its version read was cancelled):
        // it may be one of those. Only a phone known to be newer is asked. A phone no longer selected keeps its level
        // in _setHere. Read here, before the phones run side by side: the sets are only ever touched from one thread
        // at a time.
        var remembered = phones.ToDictionary(d => d, RememberedRule);
        // all phones at once, each with the whole budget: a slow phone must not leave the next one its stale rule
        var removed = await Task.WhenAll(phones.Select(d => RemoveOwnedRuleAsync(adb, d, remembered[d], limit.Token)));
        var handedOver = phones.Where((_, index) => removed[index]).ToArray();
        foreach (var d in handedOver) ForgetRule(d);
        if (handedOver.Length > 0) WriteHandoff(handedOver);
    }

    private bool? RememberedRule(string device)
    {
        var sdk = _sdk.GetValueOrDefault(device);
        return (sdk > 0 ? sdk : _setHere.GetValueOrDefault(device)) > 23 ? null
            : _reverseSet.Contains(device) || _setHere.ContainsKey(device) || _pending.Contains(device);
    }

    private void ForgetRule(string device)
    {
        _reverseSet.Remove(device);
        _setHere.Remove(device);
        _pending.Remove(device);
    }

    private async Task<bool> RemoveOwnedRuleAsync(string adb, string device, bool? remembered, CancellationToken ct)
    {
        try
        {
            // A newer agent may have taken the phone over. Never remove that agent's rule.
            if (!(remembered ?? HasOwnRule(await AdbOn(adb, ["-s", device, "reverse", "--list"], ct)))) return false;
            await AdbOn(adb, ["-s", device, "reverse", "--remove", Rule], ct);
            log.LogInformation("{Device}: adb reverse removed", device);
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or System.ComponentModel.Win32Exception)
        {
            log.LogInformation("{Device}: could not remove adb reverse ({Message})", device, ex.Message);
            return false;
        }
    }

    /// <summary>
    /// The phones whose rule a stop took off, for the agent that starts next (a restart, an update): it sets the rule
    /// again without waking the phone or opening the panel, as it did when the rule was still there. Kept only briefly.
    /// </summary>
    internal string HandoffPath => Path.Combine(Path.GetDirectoryName(cfg.Path) ?? AppPaths.ConfigDir, "usb-handoff.json");

    private sealed record Handoff(long Until, string[] Serials);

    private void WriteHandoff(string[] serials)
    {
        try
        {
            var until = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + QuietAfterRestartMs;
            AppPaths.WriteAllTextPrivate(HandoffPath, System.Text.Json.JsonSerializer.Serialize(new Handoff(until, serials)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.LogInformation("could not note the phones for the next start ({Message})", ex.Message);
        }
    }

    /// <summary>Reads (and deletes) what the previous agent left in <see cref="HandoffPath"/>.</summary>
    internal void TakeHandoff(long nowUnixMs)
    {
        Handoff? handoff;
        try
        {
            if (!File.Exists(HandoffPath)) return;
            handoff = System.Text.Json.JsonSerializer.Deserialize<Handoff>(File.ReadAllText(HandoffPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { handoff = null; }
        try { File.Delete(HandoffPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        // expired, or from a clock that has jumped: the phones count as newly plugged in
        if (handoff?.Serials is not { } serials || handoff.Until - nowUnixMs is not (> 0 and <= QuietAfterRestartMs) || serials.Length == 0) return;
        _quiet.UnionWith(serials.Where(x => !string.IsNullOrEmpty(x)));
        _quietUntil = Environment.TickCount64 + (handoff.Until - nowUnixMs);
    }

    private readonly AdbWatchdog _watchdog = new();

    /// <summary>
    /// The adb server took the "devices" call but never answered it for a minute: it is hung (an agent that was killed
    /// left its rule behind, for one) and nothing gets through until it is restarted. adb's own kill-server asks the
    /// server itself, which a hung one may never answer, so its process is ended too; the next round's adb starts a
    /// fresh server, which also drops every reverse rule.
    /// </summary>
    internal async Task RestartAdbServerAsync(string adb, CancellationToken ct)
    {
        // pilot: an adb server is never killed, restarted or replaced (it may be shared; see EnsurePilot)
        if (Pilot) return;
        if (AdbServerPort() is not { } port)
        {
            // ADB_SERVER_SOCKET or ANDROID_ADB_SERVER_ADDRESS: a server somewhere else, not ours to restart
            if (!_remoteLogged) log.LogWarning("adb server has not answered for a minute; it is not a local one (ADB_SERVER_SOCKET or "
                + "ANDROID_ADB_SERVER_ADDRESS is set), so the agent doesn't restart it");
            _remoteLogged = true;
            return;
        }
        var pid = await FindServerPid(port, ct);
        // an install may have begun meanwhile (the lookup takes a moment): ending the server would cut it short. Nor
        // is adb started while the session ends (see SessionEnding; RunAdb doesn't cover the kill-server below).
        // Nothing awaits between here and kill-server.
        if (CalledOffForInstall()) return;
        if (SessionEnding) { log.LogInformation("the session is ending: the adb server restart is called off"); return; }
        if (pid is null)
            // kill-server is all that is left, and a hung server may not answer it: the log must not claim a restart
            log.LogWarning("adb server has not answered for a minute, and its process on port {Port} could not be found: "
                + "only asking it to stop (adb kill-server)", port);
        else log.LogWarning("adb server has not answered for a minute: restarting it (process {Pid})", pid);
        // the phones that had their rule keep their screen as it is when it is set again: not woken, no panel opened
        _quietUntil = Environment.TickCount64 + QuietAfterRestartMs;
        _quiet.Clear();
        _quiet.UnionWith(_all);
        _quiet.UnionWith(_setHere.Keys);
        // A fresh server has no reverse rules and numbers its transports from 1 again, so with one phone the transport
        // id can come back unchanged: on Android 5 and 6 nothing else would tell that the remembered rule is gone.
        _reverseSet.Clear();
        _transport.Clear();
        _setHere.Clear();
        _pending.Clear();
        _restarted = true;
        try { await ToolProcess.RunAsync(new ProcessStartInfo(adb) { ArgumentList = { "kill-server" } }, TimeSpan.FromSeconds(3), ct); }
        catch (Exception ex) when (ex is IOException or TimeoutException or System.ComponentModel.Win32Exception) { }
        if (pid is not { } id || CalledOffForInstall()) return;
        try
        {
            using var process = Process.GetProcessById(id);
            // only adb itself: whatever else may hold the port is left alone
            if (!process.HasExited && process.ProcessName.Equals("adb", StringComparison.OrdinalIgnoreCase)) process.Kill();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            log.LogInformation("could not end the adb server ({Message})", ex.Message);
        }
    }

    private bool _remoteLogged;

    /// <summary>An app install started after the restart was decided on: the restart (or what is left of it) is called off.</summary>
    private bool CalledOffForInstall()
    {
        if (!InstallRunning) return false;
        log.LogInformation("an app install started: the adb server restart is called off");
        return true;
    }

    /// <summary>
    /// The adb server's port as adb itself picks it, or null when ADB_SERVER_SOCKET or a non-local
    /// ANDROID_ADB_SERVER_ADDRESS points adb at a server elsewhere.
    /// </summary>
    internal static int? AdbServerPort()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ADB_SERVER_SOCKET"))) return null;
        if (Environment.GetEnvironmentVariable("ANDROID_ADB_SERVER_ADDRESS") is { Length: > 0 } address
            && address.Trim() is not ("localhost" or "127.0.0.1" or "::1" or "[::1]")) return null;
        return int.TryParse(Environment.GetEnvironmentVariable("ANDROID_ADB_SERVER_PORT"), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var p) && p is > 0 and < 65536 ? p : 5037;
    }

    private bool _restarted; // the next "devices" answer (or its absence) is logged: did the restart help?

    // Phones attached when the adb server was restarted: their rule is set again without waking them (an automatic
    // restart at night must not light up the phones). Kept for a while rather than until the first "devices" answer,
    // which may come before a phone is listed again; one plugged in again meanwhile is not woken either.
    private readonly HashSet<string> _quiet = [];
    private long _quietUntil;
    internal const long QuietAfterRestartMs = 120_000;

    private int _installs;
    private bool _heldForInstall;

    /// <summary>An "adb install" is running (see <see cref="UpdateService"/>): a restart of the adb server would end it.</summary>
    public bool InstallRunning => Volatile.Read(ref _installs) > 0;

    /// <summary>Marks an "adb install" as running until the returned scope is disposed.</summary>
    internal IDisposable Installing()
    {
        Interlocked.Increment(ref _installs);
        return new InstallScope(this);
    }

    private sealed class InstallScope(AdbReverse owner) : IDisposable
    {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) Interlocked.Decrement(ref owner._installs); }
    }

    /// <summary>
    /// "devices" timed out: whether the adb server is restarted now. Not while an app install is running: the restart
    /// would cut it short, and an install streaming to an old phone can keep the server busy for a while.
    /// </summary>
    internal bool RestartDue(long now)
    {
        if (Pilot) return false;
        if (InstallRunning)
        {
            if (!_heldForInstall) log.LogInformation("adb server does not answer, but an app install is running: not restarting it meanwhile");
            _heldForInstall = true;
            _watchdog.Answered(); // time spent installing doesn't count: the minute starts again after the install
            return false;
        }
        _heldForInstall = false;
        return _watchdog.Silent(now);
    }

    /// <summary>Finds the adb server's process (the tests replace it, so they never touch a real adb server).</summary>
    internal static Func<int, CancellationToken, Task<int?>> FindServerPid { get; set; } = AdbServerPidAsync;

    /// <summary>The process listening on the adb server's port, or null when that can't be told.</summary>
    private static async Task<int?> AdbServerPidAsync(int port, CancellationToken ct)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                // by its full path: a lookup on PATH starts in the agent's own folder, where a planted netstat.exe would win
                var netstat = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netstat.exe"))
                {
                    ArgumentList = { "-ano", "-p", "TCP" },
                    WorkingDirectory = AppPaths.NeutralCwd,
                };
                return ListenerFromNetstat((await ToolProcess.RunAsync(netstat, TimeSpan.FromSeconds(5), ct)).Output, port);
            }
            // by their full paths too (a bare name is looked up in the agent's folder first); many Linux distributions
            // don't install lsof, while ss comes with iproute2
            if (FirstExisting("/usr/sbin/lsof", "/usr/bin/lsof", "/sbin/lsof", "/bin/lsof") is { } lsofPath)
            {
                var lsof = new ProcessStartInfo(lsofPath) { ArgumentList = { "-nP", $"-iTCP:{port}", "-sTCP:LISTEN", "-t" } };
                // lsof that can't start or hangs leaves ss to try (a stop's cancellation still ends the lookup)
                try
                {
                    var output = (await ToolProcess.RunAsync(lsof, TimeSpan.FromSeconds(5), ct)).Output;
                    if (int.TryParse(output.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim(), out var pid)) return pid;
                }
                catch (Exception ex) when (ex is IOException or TimeoutException or System.ComponentModel.Win32Exception) { }
            }
            if (OperatingSystem.IsLinux() && FirstExisting("/usr/bin/ss", "/bin/ss", "/usr/sbin/ss", "/sbin/ss") is { } ssPath)
            {
                var ss = new ProcessStartInfo(ssPath) { ArgumentList = { "-Hltnp", "sport", "=", $":{port}" } };
                return ListenerFromSs((await ToolProcess.RunAsync(ss, TimeSpan.FromSeconds(5), ct)).Output);
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or System.ComponentModel.Win32Exception) { return null; }
    }

    private static string? FirstExisting(params string[] paths) => paths.FirstOrDefault(File.Exists);

    /// <summary>
    /// The process in "ss -Hltnp" output: users:(("adb",pid=1234,fd=6)). ss shows it only for the user's own processes
    /// (the adb server normally is one); an empty answer, or one without a process, gives null.
    /// </summary>
    internal static int? ListenerFromSs(string output) =>
        System.Text.RegularExpressions.Regex.Match(output, @"\bpid=(\d+)") is { Success: true } m
        && int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var pid)
        && pid > 0 ? pid : null;

    /// <summary>
    /// The listener on <paramref name="port"/> in "netstat -ano" output. The state column is translated on a Windows
    /// in another language (ABHÖREN …), so a listener is told by its remote address instead, which is all zeros.
    /// </summary>
    internal static int? ListenerFromNetstat(string output, int port)
    {
        foreach (var line in output.Split('\n'))
        {
            var p = line.Split((char[])[' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
            if (p.Length >= 5 && p[0] == "TCP" && p[1].EndsWith(":" + port, StringComparison.Ordinal)
                && p[2] is "0.0.0.0:0" or "[::]:0" && int.TryParse(p[^1], out var pid) && pid > 0)
                return pid;
        }
        return null;
    }

    public async Task OpenPanelAsync()
    {
        if (Pilot) return; // the pilot changes nothing on the tablet but its own reverse rule and the app's key pin
        var adb = FindAdb(cfg.Get().AdbPath);
        if (adb is null) return;
        foreach (var d in _devices)
        {
            await AdbOn(adb, ["-s", d, "shell", "input", "keyevent", "KEYCODE_WAKEUP"], CancellationToken.None);
            await AdbOn(adb, ["-s", d, "shell", "am", "start", "-n", PanelActivity], CancellationToken.None);
        }
    }

    private ScreenSynchronizer? _screenSync;
    private ScreenSynchronizer ScreenSync => LazyInitializer.EnsureInitialized(ref _screenSync,
        () => new ScreenSynchronizer(MacSessionLock.IsLocked, ApplyScreenAsync));

    public Task<bool> SyncSessionAsync(CancellationToken ct, bool force = false) => Pilot ? Task.FromResult(false) : ScreenSync.ReconcileAsync(_devices, ct, force);
    public Task ResetSessionAsync(CancellationToken ct) => Pilot ? Task.CompletedTask : ScreenSync.ResetAsync(ct);

    /// <summary>
    /// Light a phone this agent has not woken yet in this session and bring the panel to the front. The trio
    /// (wake key, wm dismiss-keyguard, am start) mirrors the session-sync path below: an app cannot dismiss
    /// its own keyguard while the display is off, and Android 10+ may refuse the sleeping app's request to
    /// come forward ("Background activity start" is logged and blocked) - shell commands via adb are neither.
    /// </summary>


    private async Task LightPanel(
        string device,
        string adb,
        string why,
        CancellationToken ct)
    {
        var standby = StandbyOn(device);

        // Waking the display is independent of the standby setting.
        await AdbOn(adb,
            ["-s", device, "shell", "input", "keyevent", "KEYCODE_WAKEUP"],
            ct);

        // WakeOnUnlock controls whether we check for and dismiss
        // a swipe-only keyguard.
        if (cfg.Get().Display.WakeOnUnlock &&
            await KeyguardShowingAsync(adb, device, ct))
        {
            try
            {
                await AdbOn(adb,
                    ["-s", device, "shell", "wm", "dismiss-keyguard"],
                    ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (
                ex is IOException or
                TimeoutException or
                OperationCanceledException or
                System.ComponentModel.Win32Exception)
            {
                log.LogInformation(
                    "{Device}: the lock screen could not be stepped over ({Why})",
                    device,
                    ex.Message);
            }
        }

        var startArguments = new List<string> { "-s", device, "shell", "am", "start", "-n", PanelActivity };
        // Only a standby wake with Wake on unlock on may let the app dismiss the keyguard.
        if (standby && cfg.Get().Display.WakeOnUnlock)
            startArguments.AddRange(["--ez", "agentWake", "true"]);

        await AdbOn(adb, startArguments, ct);

        log.LogInformation("{Device}: {Why}, panel opened", device, why);
    }

    /// <summary>
    /// Lights a phone only the first time this agent process sees it, and only while standby is on. With
    /// standby off nothing here touches the phone; it is still remembered, so turning standby on later does
    /// not wake a panel that is already running.
    /// </summary>
    private async Task LightIfNew(
    string device,
    string adb,
    string why,
    CancellationToken ct)
    {
        // Remember the phone even when standby or OpenOnConnect is off.
        if (!_seen.Add(device))
            return;

        if (!StandbyOn(device) || !cfg.Get().Display.OpenOnConnect)
            return;

        try
        {
            if (cfg.Get().Display.FollowComputerLock &&
                OperatingSystem.IsMacOS())
            {
                await SyncSessionAsync(ct, force: true);
            }
            else
            {
                await LightPanel(device, adb, why, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _seen.Remove(device);
            throw;
        }
        catch (Exception ex)
        {
            log.LogWarning(
                ex,
                "{Device}: failed to wake phone ({Why})",
                device,
                why);

            _seen.Remove(device);
        }
    }

    private bool _standbyNoSerialLogged;
    /// <summary>
    /// Standby changes a phone's system power setting and dismisses its keyguard, so it only ever acts on the
    /// phone the user named in Settings (deviceSerial). With no phone named it does nothing at all.
    /// </summary>
    private bool StandbyOn(string device)
    {
        var c = cfg.Get();
        return c.Display.Standby != "off" && c.DeviceSerial == device && c.UsesUsbDevice(device);
    }

    private async Task ApplyScreenAsync(string device, bool locked, CancellationToken ct)
    {
        var adb = FindAdb(cfg.Get().AdbPath);
        if (adb is null) throw new IOException("ADB is not available");
        if (locked) await AdbOn(adb, ["-s", device, "shell", "input", "keyevent", "KEYCODE_SLEEP"], ct);
        else
        {
            await AdbOn(adb, ["-s", device, "shell", "input", "keyevent", "KEYCODE_WAKEUP"], ct);
            // A secure PIN/password keyguard still needs the user's unlock.
            await AdbOn(adb, ["-s", device, "shell", "wm", "dismiss-keyguard"], ct);
            await AdbOn(adb, ["-s", device, "shell", "am", "start", "-n", PanelActivity], ct);
        }
        log.LogInformation("{Device}: phone screen {State}", device, locked ? "asleep" : "awake");
    }

    /// <summary>Puts connected phone screens to sleep immediately (e.g. when the lock shortcut is triggered).</summary>
    public async Task SleepPhonesAsync(CancellationToken ct = default)
    {
        if (Pilot) return;
        var adb = FindAdb(cfg.Get().AdbPath);
        if (adb is null) return;
        // after the running round: a phone it just connected gets its wake-up before this sleep, not after.
        // A round that hangs does not hold the lock shortcut back for long.
        var held = await _round.WaitAsync(SleepRoundWait, ct);
        try
        {
            // the stop cancels the rounds' token: these calls end with it, so the stop gets the round in time to take
            // the rule off before the port closes (RemoveBeforeThePortCloses)
            CancellationToken stop;
            try { stop = _rounds?.Token ?? CancellationToken.None; }
            catch (ObjectDisposedException) { return; } // the loop has ended: the agent is stopping
            using var calls = CancellationTokenSource.CreateLinkedTokenSource(ct, stop);
            foreach (var d in _devices)
            {
                if (_stopping) return;
                try
                {
                    await AdbOn(adb, ["-s", d, "shell", "input", "keyevent", "KEYCODE_SLEEP"], calls.Token);
                    log.LogInformation("{Device}: phone screen asleep (lock shortcut)", d);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    log.LogWarning(ex, "{Device}: failed to sleep phone screen", d);
                }
            }
        }
        finally { if (held) _round.Release(); }
    }
    internal TimeSpan SleepRoundWait { get; init; } = TimeSpan.FromSeconds(30);
    private Dictionary<string, string> LoadOriginals()
    {
        if (!File.Exists(_originalsPath)) return [];   // nothing recorded yet: not worth a warning
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_originalsPath)) ?? []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log.LogWarning("could not read standby-originals.json ({Message}); the phone's own stay_on_while_plugged_in value is lost and the next standby round records whatever it holds now", ex.Message);
            return [];
        }
    }

    private bool SaveOriginals()
    {
        try
        {
            AppPaths.WriteAllTextPrivate(
                _originalsPath,
                JsonSerializer.Serialize(Originals));

            return true;
        }
        catch (Exception ex) when (
            ex is IOException or UnauthorizedAccessException)
        {
            log.LogWarning(
                "could not save standby-originals.json ({Message})",
                ex.Message);

            return false;
        }
    }

    private async Task<bool> RememberStayOn(string adb, string d, CancellationToken ct)
    {
        if (Originals.ContainsKey(d)) return true;       // already recorded, safe to write 0
        var v = (await AdbOn(adb, ["-s", d, "shell", "settings", "get", "global", "stay_on_while_plugged_in"], ct, anyExit: true)).Trim();
        if (v != "null" && !int.TryParse(v, out _))
        {
            log.LogWarning("{Device}: could not read stay_on_while_plugged_in ({Value}); leaving it alone", d, v);
            return false;                                // an error text is not a value
        }
        Originals[d] = v;

        if (SaveOriginals())
            return true;

        // Don't leave an unsaved value looking like a durable backup.
        Originals.Remove(d);

        return false;
    }

    private async Task RestoreStayOn(string adb, string d, CancellationToken ct)
    {
        if (!Originals.TryGetValue(d, out var v)) return;
        _awakeSet.RemoveWhere(
            k => k.StartsWith(d + ":", StringComparison.Ordinal));
        try
        {
            string[] restore = v == "null"
                ? ["-s", d, "shell", "settings", "delete", "global", "stay_on_while_plugged_in"]
                : ["-s", d, "shell", "settings", "put", "global", "stay_on_while_plugged_in", v];
            await AdbOn(adb, restore, ct);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException) { return; }   // keep the entry, try next round
        Originals.Remove(d);
        SaveOriginals();
        log.LogInformation("{Device}: stay_on_while_plugged_in restored", d);
    }

    private async Task Ensure(CancellationToken ct)
    {
        if (Pilot) { await EnsurePilot(ct); return; }
        var adb = FindAdb(cfg.Get().AdbPath);
        if (adb is null)
        {
            SetDevices([]);
            Report("adb not found: " + (OperatingSystem.IsWindows() ? "run 'winget install Google.PlatformTools'"
                : OperatingSystem.IsMacOS() ? "run 'brew install android-platform-tools'" : "run 'sudo apt install adb' (or your distribution's package)") + " or set adbPath in the settings");
            return;
        }

        string listed;
        try { listed = await Adb(adb, ["devices"], ct); }
        catch (TimeoutException)
        {
            if (_restarted) { _restarted = false; log.LogWarning("adb server still does not answer after the restart"); }
            if (RestartDue(Environment.TickCount64)) await RestartAdbServerAsync(adb, ct);
            throw;
        }
        if (_restarted) { _restarted = false; log.LogInformation("adb server answers again after the restart"); }
        _watchdog.Answered();
        var devices = listed
            .Split('\n').Skip(1)
            .Select(l => l.Trim().Split('\t'))
            .Where(p => p.Length == 2 && p[1] == "device")
            .Select(p => p[0])
            .ToArray();
        _all = devices;
        foreach (var gone in _setHere.Keys.Except(devices).ToList()) _setHere.Remove(gone); // unplugged: adb dropped its rule
        var settings = cfg.Get();
        var serial = settings.DeviceSerial;
        var ignored = devices.Where(d => settings.IgnoredDeviceSerials.Contains(d, StringComparer.Ordinal)
            && (_setHere.ContainsKey(d) || _reverseSet.Contains(d) || _pending.Contains(d))).ToArray();
        devices = devices.Where(settings.UsesUsbDevice).ToArray();

        SetDevices(devices);
        // _seen shrinks with the list here, before the empty-list return below: after an unplug the
        // phone must count as "not yet woken by this process" again, or the reconnect wake further
        // down is skipped while the adb server silently re-applies its cached reverse rules.
        _seen.IntersectWith(devices);
        usb?.Retain(devices);
        foreach (var d in ignored)
            if (await RemoveOwnedRuleAsync(adb, d, RememberedRule(d), ct)) ForgetRule(d);
        foreach (var gone in _keyTriedAt.Keys.Except(devices).ToList()) _keyTriedAt.Remove(gone); // plugged in again: ask at once
        _oldApp.IntersectWith(devices);
        // a request came with a key the agent doesn't know (the app was reinstalled, its data cleared): ask again
        var refreshKeys = usb?.TakeUnknownKey() ?? false;
        var problem = UsbProblem;
        if (problem != _lastProblem)
        {
            _lastProblem = problem;
            if (problem is not null) log.LogWarning("USB: {Problem}", problem);
            if (problem is null && devices.Length > 0) log.LogInformation("USB: the phone is back on USB");
        }
        _missingApp = _missingApp.Where(devices.Contains).ToArray();

        var unreachable = new HashSet<string>();

        // Restore every attached phone that is no longer in standby.
        // Use _all, not devices: devices has the selected-phone filter.
        foreach (var d in _all.Where(d => Originals.ContainsKey(d) && !StandbyOn(d)))
            await RestoreStayOn(adb, d, ct);

        if (devices.Length == 0)
        {
            Report("no phone connected, waiting...");
            return;
        }

        // A phone that did not answer "reverse --list" sits out the rest of this round (home screen, keep awake): one
        // more failure there would end the round before the phones after it. The next round tries it again.
        Dictionary<string, string>? transports = null; // read at most once a round, only for Android 5 and 6
        foreach (var d in devices)
        {
            // adbd on Android 5 and 6 (API 21-23) answers "reverse --list" with "protocol fault", and adb then drops and
            // re-attaches the phone (the phone's own USB dialog covers the panel); later calls list nothing although the
            // rule is there. Those phones are never asked: the agent remembers the rule it set on them instead.
            if (!_sdk.TryGetValue(d, out var sdk))
            {
                try
                {
                    var answer = await AdbOn(adb, ["-s", d, "shell", "getprop", "ro.build.version.sdk"], ct, anyExit: true);
                    if (int.TryParse(answer.Trim(), out sdk)) _sdk[d] = sdk;
                }
                catch (Exception ex) when (ex is IOException or TimeoutException)
                {
                    log.LogWarning("{Device}: could not read the Android version ({Message})", d, ex.Message);
                    unreachable.Add(d);
                    continue;
                }
            }
            var listable = sdk is <= 0 or > 23;
            var list = "";
            if (listable)
            {
                try { list = await AdbOn(adb, ["-s", d, "reverse", "--list"], ct); }
                catch (Exception ex) when (ex is IOException or TimeoutException)
                {
                    log.LogWarning("{Device}: could not list adb reverse rules ({Message})", d, ex.Message);
                    unreachable.Add(d);
                    continue;
                }
            }
            if (!listable)
            {
                // A phone unplugged and plugged in again between two rounds keeps its serial but loses its rule (adb binds
                // reverse rules to the connection). adb gives each connection a new transport id: a new one means set it again.
                transports ??= await Transports(adb, ct);
                // no id on record (adb could not say when the rule was set): set it once more to have one
                if (transports.TryGetValue(d, out var now) && (!_transport.TryGetValue(d, out var then) || now != then))
                {
                    _reverseSet.Remove(d);
                    _setHere.Remove(d);
                }
            }
            var ruled = listable ? HasOwnRule(list) : _reverseSet.Contains(d);
            var keyed = usb is null || KeyAskedRecently(d, usb.HasKey(d) && !refreshKeys ? KeyRefreshMs : KeyRetryMs);
            if (ruled && keyed && !_missingApp.Contains(d))
            {
                // A re-plug inside one live agent keeps the adb server's cached rules, so "rule missing" never
                // fires; any phone this process has not lit yet gets woken once.
                await LightIfNew(d, adb, "phone reconnected", ct);
                continue;
            }
            // is the app there at all? (the agent may have been installed on its own, with winget or Scoop)
            var installed = (await AdbOn(adb, ["-s", d, "shell", "pm", "path", "net.oxog.phonebox.deskpanel"], ct, anyExit: true)).Contains("package:");
            _missingApp = installed ? _missingApp.Where(x => x != d).ToArray() : _missingApp.Union([d]).ToArray();
            if (!installed) { Report($"{d}: the PhoneBox app is not installed (Settings › General › Install the phone app)"); continue; }
            if (!keyed) await ReadKeyAsync(adb, d, ct);
            if (ruled) { await LightIfNew(d, adb, "phone reconnected", ct); continue; }
            // the phone had a rule already: this agent restarted (its USB port changed), the phone was not plugged in now
            var moved = HasAnyRule(list);
            if (_stopping) return; // the agent is closing: a rule set now would be left behind (RemoveBeforeThePortCloses)
            // noted before it is sent: a stop that cancels it may come after the adb server applied it
            _pending.Add(d);
            try { await AdbOn(adb, ["-s", d, "reverse", Rule, TargetRule], ct); }
            catch (IOException) { _pending.Remove(d); throw; } // adb refused it: no rule was set
            _pending.Remove(d);
            _reverseSet.Add(d);
            _setHere[d] = sdk;
            if (transports?.TryGetValue(d, out var transport) == true) _transport[d] = transport;
            if (moved) { log.LogInformation("{Device}: adb reverse moved to this agent", d); await LightIfNew(d, adb, "phone reconnected", ct); continue; }
            // the adb server was restarted: the phone was set up already, and is left as it is
            if (_quiet.Remove(d) && Environment.TickCount64 < _quietUntil)
            {
                log.LogInformation("{Device}: adb reverse set again after the adb server restart", d);
                _seen.Add(d);
                continue;
            }
            // A newly plugged-in phone must not light up while the computer is locked.
            if (cfg.Get().Display.FollowComputerLock && OperatingSystem.IsMacOS())
            {
                await SyncSessionAsync(ct, force: true);
            }
            else if (cfg.Get().Display.OpenOnConnect)
            {
                await LightPanel(d, adb, "adb reverse set up", ct);
            }
            // Settings › Display › open on connect is off: the phone stays as it is (the panel opens when the user starts it).
            else log.LogInformation("{Device}: adb reverse set up", d);
            _seen.Add(d);
        }
        // Settings › Display › home screen: the app offers itself as a home app; make it the default one (no root needed).
        if (cfg.Get().Display.HomeScreen)
        {
            foreach (var d in devices.Where(d => !_homeSet.Contains(d) && !unreachable.Contains(d)))
            {
                // Android answers a refusal with exit code 1; that must not end the round for the other phones and keep-awake.
                var r = await AdbOn(adb, ["-s", d, "shell", "cmd", "package", "set-home-activity", HomeAlias], ct, anyExit: true);
                if (!r.Contains("Success")) continue; // the app has not enabled its home entry yet; try again shortly
                _homeSet.Add(d);
                log.LogInformation("{Device}: PhoneBox is now the home app", d);
            }
        }
        else _homeSet.Clear();
        // Settings › Display › keep awake: Android's screen saver (Daydream) starts on the dock or charger and covers the
        // panel; turn it off and keep the screen on while plugged in (plain adb settings, no root). One exception:
        // a standby panel must stay able to sleep while 5 V is alive (ErP off, a charge-capped port), and
        // stay_on_while_plugged_in is system-level - PowerManagerService would outvote the app releasing its own
        // keep-awake flag (measured: the app released the hold, the timeout fired, the screen stayed up until the
        // setting was 0). The app cannot clear it (WRITE_SETTINGS), so the agent writes 7 while standby is off -
        // today's behaviour, unchanged - and 0 the moment standby is on. The value rides in the key, so flipping
        // the setting re-applies it without restarting the agent.
        var keepAwake = cfg.Get().Display.KeepAwake;
        // Standby only acts on a phone the user named. devices was filtered by deviceSerial above, so with a
        // serial set it holds exactly that phone, and with none set standby stays off for everyone.
        var standby = cfg.Get().Display.Standby != "off" && !string.IsNullOrEmpty(serial);
        if (cfg.Get().Display.Standby != "off" && string.IsNullOrEmpty(serial))
        {
            if (!_standbyNoSerialLogged)
                log.LogWarning("Standby is on but no phone is chosen (deviceSerial): standby does nothing until one is");
            _standbyNoSerialLogged = true;
        }
        else _standbyNoSerialLogged = false;
        var stayOn = standby ? "0" : "7";
        // the applied-state key carries which branch applied it: the keep-awake-off branch writes only
        // stay_on, and sharing one key would let that half-apply silence the screen-saver writes later
        if (keepAwake)
        {
            foreach (var d in devices.Where(d => !_awakeSet.Contains($"{d}:{stayOn}:on") && !_missingApp.Contains(d) && !unreachable.Contains(d)))
            {
                await AdbOn(adb, ["-s", d, "shell", "settings", "put", "secure", "screensaver_enabled", "0"], ct);
                await AdbOn(adb, ["-s", d, "shell", "settings", "put", "secure", "screensaver_activate_on_dock", "0"], ct);
                await AdbOn(adb, ["-s", d, "shell", "settings", "put", "secure", "screensaver_activate_on_sleep", "0"], ct);
                if (!standby || await RememberStayOn(adb, d, ct))
                {
                    await AdbOn(adb, ["-s", d, "shell", "settings", "put", "global", "stay_on_while_plugged_in", stayOn], ct);
                    _awakeSet.Add($"{d}:{stayOn}:on");
                    log.LogInformation("{Device}: screen saver off, stay_on_while_plugged_in={StayOn}", d, stayOn);
                }
            }
        }
        else if (standby)
        {
            // "keep awake off" used to mean "never touch the phone's power settings" - but one stale value
            // still breaks standby with that off: stay_on_while_plugged_in survives reboots, an earlier
            // keepAwake=true run may have left 7 behind, and some stock ROMs ship it non-zero. While the
            // phone reports plugged, that system flag outvotes the app releasing its own hold even though
            // the app was never the one holding the screen on. The standby override therefore lands
            // independently of KeepAwake; the screen-saver writes stay the optional part.
            foreach (var d in devices.Where(d => !_awakeSet.Contains($"{d}:{stayOn}:off") && !_missingApp.Contains(d) && !unreachable.Contains(d)))
            {
                if (await RememberStayOn(adb, d, ct))
                {
                    await AdbOn(adb, ["-s", d, "shell", "settings", "put", "global", "stay_on_while_plugged_in", stayOn], ct);
                    _awakeSet.Add($"{d}:{stayOn}:off");
                    log.LogInformation("{Device}: standby cleared stay_on_while_plugged_in (keep awake off)", d);
                }
            }
        }
        else _awakeSet.Clear();
        _awakeSet.IntersectWith(devices.Select(d => $"{d}:{stayOn}:{(keepAwake ? "on" : "off")}"));
        Report($"phone connected: {Devices}");
    }

    // ====================================================== the pilot's round ======================================================
    // Differences from Ensure, all deliberate (docs/custom/SECURITY.md, 02B.4): no adb command line (so no server is ever
    // started, killed or replaced), only phones verified on the live server link, the reverse rule is created with no-rebind
    // and only when the phone has no rule for that port, and only a rule this session created is ever removed. Waking the
    // phone, opening the panel, the home app, keep awake and standby are off: the pilot does not change the tablet beyond
    // its own reverse rule and the app's key pin.

    /// <summary>Forgets the adb server and everything verified or created on it. A new server is a new start.</summary>
    private void DropServer(string why)
    {
        _link?.Dispose();
        _link = null;
        _bound = new Dictionary<string, PilotUsbBinding>();
        _owned.Clear();       // the rules went with the connection; nothing created on the old server is vouched for on a new one
        _sdk.Clear(); _keyTriedAt.Clear(); _reverseSet.Clear(); _setHere.Clear();
        log.LogWarning("pilot: {Why}; the phones' selection was dropped", why);
    }

    private long _hintAt;
    private bool _hintShown;

    /// <summary>
    /// "no phone connected" plus, on Windows, a hint when Windows does list a present ADB USB device that this adb server does not:
    /// another adb server (an IDE, scrcpy or a client run with its own server port) can hold the USB interface, and then the pilot
    /// cannot read the app's key or keep the tunnel. Diagnostic only: nothing is stopped, started or chosen differently. The
    /// Windows query runs at most every 30 s.
    /// </summary>
    private string NoPhoneState()
    {
        const string plain = "no phone connected, waiting...";
        if (!OperatingSystem.IsWindows()) return plain;
        if (Environment.TickCount64 - _hintAt >= 30_000)
        {
            _hintAt = Environment.TickCount64;
            try { _hintShown = WindowsAdbDevices()?.Count > 0; } catch (Exception ex) when (ex is not OperationCanceledException) { _hintShown = false; }
        }
        return _hintShown
            ? "no phone on this adb server, but Windows lists an ADB USB device: another adb server may be holding it (look for adb.exe processes started with -L tcp:<other port>); nothing was changed"
            : plain;
    }

    private long _serverStartAt;
    private int _serverStarts;

    /// <summary>Asks the next round to look for the adb server at once (after Windows resumes, or from the tray's Reconnect).</summary>
    public void Nudge() { _nextLinkAttempt = 0; _serverStarts = 0; }

    /// <summary>Starts an adb server with the given adb.exe (the tests replace it).</summary>
    internal Func<string, int, CancellationToken, Task<bool>>? StartServer { get; init; }

    private async Task<bool> TryStartServerAsync(int port, CancellationToken ct)
    {
        var ops = cfg.Get().PilotControls;
        if (!ops.StartAdbServer || _serverStarts >= 3 || Environment.TickCount64 - _serverStartAt < 30_000) return false;
        // nothing to serve: a server is not started while Windows lists no physical ADB device (null = cannot tell)
        if (WindowsAdbDevices() is { Count: 0 }) return false;
        var adb = AdbServerStarter.TrustedAdb(ops.AdbPath, androidHome: Environment.GetEnvironmentVariable("ANDROID_HOME"));
        if (adb is null) return false;
        _serverStartAt = Environment.TickCount64; _serverStarts++;
        var ok = await (StartServer?.Invoke(adb, port, ct) ?? AdbServerStarter.StartAsync(adb, port, log, ct));
        Report(ok ? "pilot: an adb server was started with the trusted local adb.exe" : "pilot: no adb server is running and it could not be started");
        return ok;
    }

    private async Task EnsurePilot(CancellationToken ct)
    {
        if (ServerPort() is not { } port)
        {
            DropServer("the adb server is not on this computer (ADB_SERVER_SOCKET / ANDROID_ADB_SERVER_ADDRESS)");
            SetDevices([]);
            Report("pilot: the adb server is not on this computer, so nothing is used");
            return;
        }
        if (_link is { Alive: false }) DropServer("the adb server connection was lost");
        if (_link is null)
        {
            // bounded: one cheap attempt per round at first, then ever slower (4 s, 8 s ... 60 s)
            if (Environment.TickCount64 < _nextLinkAttempt) return;
            try
            {
                _link = await AdbServerLink.ConnectAsync(port, ServerTimeout, TcpOwner, ct);
                _linkFailures = 0;
                log.LogInformation("pilot: connected to the adb server on 127.0.0.1:{Port} (instance {Generation})", port, _link.Generation);
            }
            catch (IOException ex)
            {
                // no server at all: with startAdbServer on and a device plugged in, a bounded attempt to start one with a
                // known adb.exe (never a restart of an existing one)
                if (await TryStartServerAsync(port, ct)) { _nextLinkAttempt = 0; return; }
                _linkFailures++;
                _nextLinkAttempt = Environment.TickCount64 + Math.Min(4_000L << Math.Min(_linkFailures, 4), 60_000);
                SetDevices([]);
                usb?.Retain([]);
                var start = cfg.Get().PilotControls.StartAdbServer
                    ? "A server is started only when none runs, a USB device is present and a trusted adb.exe is found"
                    : "Starting a server is off (startAdbServer)";
                Report($"pilot: {ex.Message}. {start}; an existing server is never restarted or replaced. You can run adb start-server (attempt {_linkFailures})");
                return;
            }
        }
        var link = _link;
        IReadOnlyDictionary<string, PilotUsbBinding> bound;
        try { bound = await PilotUsbTransport.IdentifyAsync(LinkRun(link), link.Generation, WindowsFallback, WindowsAdbDevices, ct); }
        catch (IOException ex)
        {
            _bound = new Dictionary<string, PilotUsbBinding>();
            SetDevices([]);
            usb?.Retain([]);
            if (!link.Alive) DropServer("the adb server went away");
            else Report($"pilot: the adb server did not answer ({ex.Message}); trying again");
            return;
        }
        _bound = bound;
        var settings = cfg.Get();
        var attached = bound.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        _all = attached;
        foreach (var gone in _owned.Keys.Except(attached).ToList()) _owned.Remove(gone); // unplugged: adbd dropped its rules
        foreach (var gone in _setHere.Keys.Except(attached).ToList()) _setHere.Remove(gone);
        var devices = attached.Where(settings.UsesUsbDevice).ToArray();
        SetDevices(devices);
        usb?.Retain(devices);
        foreach (var gone in _keyTriedAt.Keys.Except(devices).ToList()) _keyTriedAt.Remove(gone);
        _oldApp.IntersectWith(devices);
        _missingApp = _missingApp.Where(devices.Contains).ToArray();
        try
        {
            if (devices.Length == 0) { Report(NoPhoneState()); return; }
            var refreshKeys = usb?.TakeUnknownKey() ?? false;
            foreach (var d in devices) await ProvisionPilotAsync(d, bound[d], refreshKeys, ct);
            Report($"phone connected: {Devices}");
        }
        catch (IOException ex)
        {
            if (!link.Alive) DropServer("the adb server went away during a round");
            else Report($"pilot: {ex.Message}");
        }
    }

    private async Task ProvisionPilotAsync(string d, PilotUsbBinding binding, bool refreshKeys, CancellationToken ct)
    {
        // the phone came back (new transport) or the server is a new one: whatever it had is gone, nothing is assumed
        if (_owned.TryGetValue(d, out var known) && (known.TransportId != binding.TransportId || known.Generation != binding.Generation)) _owned.Remove(d);
        if (!_sdk.TryGetValue(d, out var sdk))
        {
            if (!int.TryParse((await AdbOn("", ["-s", d, "shell", "getprop", "ro.build.version.sdk"], ct)).Trim(), out sdk)) throw new IOException($"{d}: could not read the Android version");
            _sdk[d] = sdk;
        }
        if (sdk <= 23) { Report($"{d}: Android 6 and older cannot list reverse rules; the pilot does not use it"); return; }

        var current = RuleTarget(await AdbOn("", ["-s", d, "reverse", "--list"], ct));
        var mine = _owned.TryGetValue(d, out var own) && own.Target == TargetRule && current == TargetRule;
        // A rule identical to the one this agent would create (same stable tunnel port, kept across restarts) is adopted: it can
        // only deliver to this agent's own listener, which the tablet's pinned TLS and its key protect, so it is the same rule.
        // Nothing is created, replaced or deleted; any other target stays foreign.
        if (!mine && CanAdopt(usb?.StablePort == true, current, TargetRule))
        {
            _owned[d] = new Owned(binding.TransportId, binding.Generation, TargetRule);
            _reverseSet.Add(d);
            mine = true;
            log.LogInformation("{Device}: the tablet's existing tcp:8765 rule already points at this agent's stable port; adopted, not changed", d);
        }
        // a rule for the port that this session did not create is somebody else's, whatever it points at
        if (current is not null && !mine)
        {
            Report($"{d}: tcp:8765 on the tablet already maps to {current} and not by this pilot session; it is left as it is and no rule is created");
            return;
        }
        if (!mine) _owned.Remove(d);
        var keyed = usb is null || KeyAskedRecently(d, usb.HasKey(d) && !refreshKeys ? KeyRefreshMs : KeyRetryMs);
        if (mine && keyed && !_missingApp.Contains(d)) return;
        var installed = (await AdbOn("", ["-s", d, "shell", "pm", "path", UsbLink.Package], ct)).Contains("package:");
        _missingApp = installed ? _missingApp.Where(x => x != d).ToArray() : _missingApp.Union([d]).ToArray();
        if (!installed) { Report($"{d}: the PhoneBox app is not installed (install it by hand: the pilot does not)"); return; }
        if (!keyed) await ReadKeyAsync("", d, ct);
        if (mine) return;
        if (_stopping) return;
        try { await AdbOn("", ["-s", d, "reverse", Rule, TargetRule], ct); }
        catch (AdbRefusedException ex)
        {
            // adbd refuses to rebind: a rule appeared since the list, or the phone could not take it. Not ours, not touched.
            Report($"{d}: adb refused the rule ({ex.Message}); tcp:8765 on the tablet is in use by something else and is left as it is");
            return;
        }
        // only now is the rule this session's: adb answered OKAY to a request that cannot replace an existing rule
        _owned[d] = new Owned(binding.TransportId, binding.Generation, TargetRule);
        _reverseSet.Add(d);
        log.LogInformation("{Device}: adb reverse set (no-rebind) on transport {Transport}", d, binding.TransportId);
    }

    /// <summary>The target of the phone's rule for tcp:8765 in "reverse --list" output, or null when it has none.</summary>
    internal static string? RuleTarget(string list) => list.Split('\n')
        .Select(l => l.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries))
        .Where(p => p.Length >= 2 && p[^2] == Rule).Select(p => p[^1]).FirstOrDefault();

    public override void Dispose()
    {
        _link?.Dispose();
        base.Dispose();
    }

    /// <summary>
    /// Reads the phone app's USB key and gives the app this agent's certificate fingerprint (see <see cref="UsbLink"/>),
    /// once the key provider is known to be the app's own. An app from before the key has no provider: it can't use
    /// USB until it is updated, which the settings page offers once it knows the app's version.
    /// </summary>
    private async Task ReadKeyAsync(string adb, string d, CancellationToken ct)
    {
        if (usb is null) return;
        _keyTriedAt[d] = Environment.TickCount64;
        var dump = await AdbOn(adb, ["-s", d, "shell", "dumpsys", "package", UsbLink.Package], ct, anyExit: true);
        var key = UsbLink.OwnsKeyProvider(dump)
            ? UsbLink.ParseKey(await AdbOn(adb, ["-s", d, "shell", "content", "query", "--uri", UsbLink.KeyUri], ct, anyExit: true))
            : null;
        if (key is not null)
        {
            await AdbOn(adb, ["-s", d, "shell", "content", "insert", "--uri", UsbLink.PinUri, "--bind", $"fp:s:{usb.Pin}"], ct, anyExit: true);
            usb.SetKey(d, key);
            _oldApp.Remove(d);
            return;
        }
        usb.Forget(d);
        if (!_oldApp.Add(d)) return;
        log.LogWarning("{Device}: the PhoneBox app on the phone is too old for this agent's USB connection; update it from the settings page", d);
        // it can't report its version over USB any more, so the update check takes it from here
        if (UsbLink.ParseVersionName(dump) is { } version) UpdateService.AppVersion ??= version;
    }

    private bool KeyAskedRecently(string d, long window) =>
        _keyTriedAt.TryGetValue(d, out var at) && Environment.TickCount64 - at < window;

    /// <summary>
    /// True when a "dumpsys window" dump says a keyguard is on screen. Which flag says so depends on the build:
    /// "mShowingLockscreen=true" (Android 11 and older), "isKeyguardShowing=true" (Android 12 and newer), or only
    /// "showing=true" on devices whose window service prints neither — measured on a Redmi Note 7 (MIUI 12.5, Android
    /// 10), which when locked printed just "showing=true", "showingAndNotOccluded=true", "secure=false" and
    /// "mDreamingLockscreen=true", and when unlocked printed "showing=false". "showing=" is therefore compared as a
    /// whole trimmed line, so MIUI's "showingAndNotOccluded=true", which is not a keyguard state, cannot match. A dump
    /// that names no flag reads false: the unlock is then skipped, which is the safe direction, the phone being left as
    /// it is rather than acted on blindly.
    /// </summary>
    /// <summary>Whether the phone shows a keyguard; a dump that fails or takes too long reads false, so the unlock is
    /// skipped and the panel still opens.</summary>
    private async Task<bool> KeyguardShowingAsync(string adb, string d, CancellationToken ct)
    {
        try { return KeyguardShowing(await AdbOn(adb, ["-s", d, "shell", "dumpsys", "window"], ct, anyExit: true)); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or System.ComponentModel.Win32Exception)
        {
            log.LogInformation("{Device}: could not read the lock screen state ({Why}); not unlocking", d, ex.Message);
            return false;
        }
    }

    internal static bool KeyguardShowing(string dumpsysWindow) =>
        dumpsysWindow.Contains("mShowingLockscreen=true", StringComparison.Ordinal) ||
        dumpsysWindow.Contains("isKeyguardShowing=true", StringComparison.Ordinal) ||
        dumpsysWindow.Split('\n').Any(line => line.Trim() == "showing=true");

    /// <summary>True when "reverse --list" has any rule for the phone's tcp:8765, whatever it points at.</summary>
    internal static bool HasAnyRule(string list) => list.Split('\n')
        .Select(l => l.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries))
        .Any(p => p.Length >= 2 && p[^2] == Rule);

    /// <summary>
    /// True when "reverse --list" has this agent's rule: phone tcp:8765 to this agent's port. A rule left by an agent on
    /// another port (--port) points the phone at a dead port; lines read "&lt;transport&gt; &lt;phone&gt; &lt;computer&gt;".
    /// </summary>
    private bool HasOwnRule(string list) => list.Split('\n')
        .Select(l => l.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries))
        .Any(p => p.Length >= 2 && p[^2] == Rule && p[^1] == TargetRule);

    /// <summary>Adoption of an existing rule: only with a stable port and only a rule whose target is exactly this agent's.</summary>
    internal static bool CanAdopt(bool stablePort, string? currentTarget, string ownTarget) =>
        stablePort && currentTarget is not null && currentTarget == ownTarget;

    private void SetDevices(string[] devices)
    {
        _awakeSet.RemoveWhere(k => !devices.Any(d => k.StartsWith(d + ":")));
        _reverseSet.IntersectWith(devices); // plugged in again: the rule has to be set again
        // A timed-out reverse command may still have installed the rule. Keep its API level until cleanup.
        foreach (var gone in _sdk.Keys.Except(devices).Where(d => !_pending.Contains(d)).ToList()) _sdk.Remove(gone);
        foreach (var gone in _transport.Keys.Except(devices).ToList()) _transport.Remove(gone);
        var changed = string.Join(",", devices) != string.Join(",", _devices);
        _devices = devices;
        if (changed) StateChanged?.Invoke();
    }

    private void Report(string state)
    {
        if (state == _lastState) return;
        _lastState = state;
        log.LogInformation("{State}", state);
    }

    public static string? FindAdb(string? configured)
    {
        if (!string.IsNullOrEmpty(configured) && File.Exists(configured)) return configured;
        var candidates = new List<string>();
        if (!OperatingSystem.IsWindows())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries))
                candidates.Add(Path.Combine(dir, "adb"));
            candidates.AddRange([Path.Combine(home, "Android", "Sdk", "platform-tools", "adb"), Path.Combine(home, "Library", "Android", "sdk", "platform-tools", "adb"),
                "/opt/homebrew/bin/adb", "/usr/local/bin/adb", "/usr/bin/adb", "/usr/lib/android-sdk/platform-tools/adb"]);
            return candidates.FirstOrDefault(File.Exists);
        }
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            candidates.Add(Path.Combine(dir.Trim().Trim('"'), "adb.exe")); // PATH entries may be quoted
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        candidates.Add(Path.Combine(local, "Android", "Sdk", "platform-tools", "adb.exe"));
        var winget = Path.Combine(local, "Microsoft", "WinGet", "Packages");
        if (Directory.Exists(winget))
            candidates.AddRange(Directory.GetDirectories(winget, "Google.PlatformTools*")
                .Select(d => Path.Combine(d, "platform-tools", "adb.exe")));
        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>serial -> transport id from "adb devices -l" (adb 1.0.40 and later); empty when adb does not say.</summary>
    private static async Task<Dictionary<string, string>> Transports(string adb, CancellationToken ct)
    {
        var map = new Dictionary<string, string>();
        try
        {
            foreach (var line in (await Adb(adb, ["devices", "-l"], ct)).Split('\n').Skip(1))
            {
                var parts = line.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 1 && parts.FirstOrDefault(x => x.StartsWith("transport_id:", StringComparison.Ordinal)) is { } id)
                    map[parts[0]] = id["transport_id:".Length..];
            }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException) { }
        return map;
    }

    internal static Task<string> Adb(string adb, string args, CancellationToken ct, bool anyExit = false) =>
        RunAdb(new ProcessStartInfo(adb, args), ct, anyExit);

    /// <summary>The same with each argument kept separate (a serial is passed as it is).</summary>
    internal static Task<string> Adb(string adb, IEnumerable<string> args, CancellationToken ct, bool anyExit = false)
    {
        var psi = new ProcessStartInfo(adb);
        foreach (var a in args) psi.ArgumentList.Add(a);
        return RunAdb(psi, ct, anyExit);
    }

    private static async Task<string> RunAdb(ProcessStartInfo psi, CancellationToken ct, bool anyExit)
    {
        if (SessionEnding) throw new OperationCanceledException("the session is ending");
        psi.RedirectStandardOutput = psi.RedirectStandardError = true;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.WorkingDirectory = AppPaths.NeutralCwd;
        var result = await ToolProcess.RunAsync(psi, TimeSpan.FromSeconds(8), ct);
        if (result.ExitCode != 0 && !anyExit) throw new IOException($"ADB exited with code {result.ExitCode}");
        return result.Output;
    }
}

/// <summary>
/// When the adb server counts as hung: its "devices" call has timed out for <paramref name="silentMs"/> in a row. A
/// restart is not repeated within <paramref name="cooldownMs"/>, so a server that is slow for some other reason is
/// not restarted over and over.
/// </summary>
internal sealed class AdbWatchdog(long silentMs = 60_000, long cooldownMs = 300_000)
{
    private long? _silentSince, _restartedAt;

    /// <summary>The server answered (or the silence doesn't count, as during an install): the minute starts over. The
    /// cooldown after a restart is kept.</summary>
    public void Answered() => _silentSince = null;

    /// <returns>True when the server should be restarted now.</returns>
    public bool Silent(long now)
    {
        _silentSince ??= now;
        if (now - _silentSince < silentMs || now - _restartedAt < cooldownMs) return false;
        _restartedAt = now;
        _silentSince = null; // a fresh minute before the next one
        return true;
    }
}
