using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace PhoneBox.Agent;

/// <summary>One second of the frame history: frames presented, mean and worst frame time in it.</summary>
public sealed record GamingPoint(double? Fps, double? AvgMs, double? MaxMs);

/// <summary>What the gaming page may show. All numbers are aggregates of presented frames; no frame, path or command line is in here.</summary>
public sealed record GamingSnapshot(string State, string? Game, long? SessionStartedAt, double? Fps, double? FpsAvg, double? Fps1Low,
    double? FrameMs, double? FrameP99Ms, IReadOnlyList<GamingPoint> History);

/// <summary>
/// Bounded rolling frame statistics. Frames are the "presented" ones (PresentMon's MsBetweenPresents: the time between two
/// Present() calls of the game), not the ones the monitor displayed.
///  - FPS now: frames presented in the last second.
///  - Average FPS: frames in the window divided by the time they span (window: the last <see cref="WindowMs"/>).
///  - 1% low: 1000 / (mean frame time of the slowest 1% of the frames in the window); only from <see cref="MinFramesFor1Low"/>
///    frames on, so a few frames never pose as a percentile.
///  - Frame time: mean of the last second, and the 99th percentile of the window.
/// Memory is bounded by the window (a few thousand frames) and by <see cref="HistorySeconds"/> buckets.
/// </summary>
internal sealed class FrameStats
{
    internal const int WindowMs = 60_000, HistorySeconds = 90, MinFramesFor1Low = 100;
    private readonly Queue<(long At, float Ms)> _frames = new();
    private readonly SortedDictionary<long, (int N, double Sum, double Max)> _sec = [];

    public void Add(long atMs, double frameMs)
    {
        if (!(frameMs > 0) || frameMs > 10_000 || double.IsNaN(frameMs)) return;
        _frames.Enqueue((atMs, (float)frameMs));
        var s = atMs / 1000;
        _sec.TryGetValue(s, out var b);
        _sec[s] = (b.N + 1, b.Sum + frameMs, Math.Max(b.Max, frameMs));
        Trim(atMs);
    }

    private void Trim(long nowMs)
    {
        while (_frames.Count > 0 && nowMs - _frames.Peek().At > WindowMs) _frames.Dequeue();
        var oldest = nowMs / 1000 - HistorySeconds;
        while (_sec.Count > 0 && _sec.Keys.First() < oldest) _sec.Remove(_sec.Keys.First());
    }

    public bool Any => _frames.Count > 0;
    public long LastAt => _frames.Count == 0 ? 0 : _frames.Last().At;

    public (double? Fps, double? Avg, double? Low1, double? FrameMs, double? P99) Now(long nowMs)
    {
        Trim(nowMs);
        if (_frames.Count == 0) return (null, null, null, null, null);
        var last = _frames.Where(f => nowMs - f.At <= 1000).ToList();
        double? fps = last.Count == 0 ? 0 : last.Count, ms = last.Count == 0 ? null : last.Average(f => (double)f.Ms);
        var span = Math.Max(1000, nowMs - _frames.Peek().At);
        double? avg = _frames.Count * 1000.0 / span;
        var sorted = _frames.Select(f => (double)f.Ms).OrderBy(x => x).ToArray();
        var p99 = sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(sorted.Length * 0.99) - 1)];
        double? low = null;
        if (sorted.Length >= MinFramesFor1Low)
        {
            var take = Math.Max(1, (int)Math.Ceiling(sorted.Length * 0.01));
            low = 1000.0 / sorted.Skip(sorted.Length - take).Average();
        }
        return (fps, avg, low, ms, p99);
    }

    public IReadOnlyList<GamingPoint> History(long nowMs)
    {
        Trim(nowMs);
        var end = nowMs / 1000 - 1; // the second still being filled is left out
        var list = new List<GamingPoint>();
        for (var s = end - HistorySeconds + 1; s <= end; s++)
            list.Add(_sec.TryGetValue(s, out var b) ? new GamingPoint(b.N, Math.Round(b.Sum / b.N, 2), Math.Round(b.Max, 2)) : new GamingPoint(null, null, null));
        return list;
    }
}

/// <summary>Reads PresentMon's CSV by column name, so a version that adds or reorders columns still works.</summary>
internal sealed class PresentMonCsv
{
    private int _app = -1, _pid = -1, _ms = -1;
    public bool HasHeader => _ms >= 0;

    /// <summary>True when the line was the header.</summary>
    public bool TryHeader(string line)
    {
        var cols = line.Split(',');
        int Find(params string[] names) => Array.FindIndex(cols, c => names.Any(n => c.Trim().Equals(n, StringComparison.OrdinalIgnoreCase)));
        var ms = Find("MsBetweenPresents", "msBetweenPresents", "FrameTime");
        if (ms < 0 || Find("Application") < 0) return false;
        (_app, _pid, _ms) = (Find("Application"), Find("ProcessID"), ms);
        return true;
    }

    public bool TryFrame(string line, out string app, out double ms)
    {
        app = ""; ms = 0;
        if (_ms < 0) return false;
        var c = line.Split(',');
        if (c.Length <= Math.Max(_ms, _app)) return false;
        app = c[_app].Trim();
        return double.TryParse(c[_ms], NumberStyles.Float, CultureInfo.InvariantCulture, out ms);
    }
}

/// <summary>
/// The active game and, when Intel's PresentMon console is installed next to the agent, its frame statistics.
/// Passive by design: no injection, no overlay, no memory reading, no driver. The game is the foreground program while
/// Windows reports a full-screen application (a windowed game is not detected); frames come from PresentMon's own ETW session,
/// which only runs while a game is detected AND the tablet is asking, and is stopped when either ends.
/// States: unsupported, idle (no game), no-collector (game known, PresentMon not installed), denied (PresentMon cannot open
/// its ETW session: it needs administrator or the "Performance Log Users" group), waiting (collector up, no frames yet),
/// capturing, error.
/// </summary>
public sealed class GamingMonitor(ILogger<GamingMonitor> log) : BackgroundService
{
    internal const int ActiveForMs = 15_000, DetectEveryMs = 2000;
    private long _lastRequest;
    private volatile GamingSnapshot _snap = new("idle", null, null, null, null, null, null, null, []);
    private FrameStats _stats = new();
    private volatile bool _denied;
    private readonly object _lock = new();

    internal static string PresentMonPath => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? ".", "tools", "PresentMon", "PresentMon.exe");

    public GamingSnapshot Snapshot()
    {
        Interlocked.Exchange(ref _lastRequest, Environment.TickCount64);
        return _snap;
    }

    private static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "dwm", "applicationframehost", "phoneboxagent", "chrome", "msedge", "firefox", "brave", "opera", "vlc", "mpv",
        "powerpnt", "teams", "ms-teams", "zoom", "obs64", "wmplayer", "searchhost", "startmenuexperiencehost", "shellexperiencehost",
    };

    /// <summary>The foreground program when Windows says a full-screen application is running; its name only, never a path.</summary>
    internal static (int Pid, string Name)? FullscreenForeground()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            if (SHQueryUserNotificationState(out var state) != 0 || state is not (2 or 3 or 4)) return null; // busy, D3D full screen, presentation
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero || GetWindowThreadProcessId(hwnd, out var pid) == 0 || pid == 0) return null;
            using var p = Process.GetProcessById((int)pid);
            var name = p.ProcessName;
            return NotGames.Contains(name) ? null : ((int)pid, name);
        }
        catch { return null; }
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) { _snap = new("unsupported", null, null, null, null, null, null, null, []); return; }
        Process? pm = null;
        int gamePid = 0; string? game = null; long sessionStart = 0, retryAt = 0;
        string state = "idle";
        void Stop()
        {
            try { if (pm is { HasExited: false }) pm.Kill(true); } catch { }
            pm?.Dispose(); pm = null;
        }
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var asked = Environment.TickCount64 - Interlocked.Read(ref _lastRequest) < ActiveForMs;
                var fg = asked ? FullscreenForeground() : null; // nothing is looked at while the tablet is not asking
                if (fg is null || fg.Value.Pid != gamePid)
                {
                    Stop();
                    gamePid = fg?.Pid ?? 0; game = fg?.Name;
                    sessionStart = fg is null ? 0 : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    state = fg is null ? "idle" : "no-collector";
                    retryAt = 0; _denied = false;
                    lock (_lock) _stats = new(); // a new game starts from empty statistics
                }
                if (gamePid != 0)
                {
                    if (!File.Exists(PresentMonPath)) state = "no-collector";
                    else if (pm is null && Environment.TickCount64 >= retryAt) { (pm, state) = Start(gamePid); if (pm is null) retryAt = Environment.TickCount64 + 15_000; }
                    else if (pm is null) state = _denied ? "denied" : state;
                    else if (pm is { HasExited: true }) { state = _denied ? "denied" : "error"; pm.Dispose(); pm = null; retryAt = Environment.TickCount64 + 15_000; }
                    else if (pm is not null) state = Capturing() ? "capturing" : "waiting";
                }
                Publish(state, game, sessionStart);
                await Task.Delay(gamePid == 0 ? DetectEveryMs : 1000, ct);
            }
        }
        catch (OperationCanceledException) { }
        finally { Stop(); }
    }

    private bool Capturing() { lock (_lock) return _stats.Any && Environment.TickCount64 - _stats.LastAt < 3000; }

    private void Publish(string state, string? game, long sessionStart)
    {
        var now = Environment.TickCount64;
        (double?, double?, double?, double?, double?) n; IReadOnlyList<GamingPoint> hist;
        lock (_lock) { n = _stats.Now(now); hist = state is "capturing" or "waiting" ? _stats.History(now) : []; }
        _snap = new(state, game, sessionStart == 0 ? null : sessionStart, n.Item1, n.Item2, n.Item3, n.Item4, n.Item5, hist);
    }

    private (Process?, string) Start(int pid)
    {
        try
        {
            var psi = new ProcessStartInfo(PresentMonPath)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(PresentMonPath)!,
            };
            foreach (var a in new[] { "--process_id", pid.ToString(CultureInfo.InvariantCulture), "--output_stdout", "--no_console_stats", "--stop_existing_session", "--session_name", "PhoneBoxGaming", "--terminate_on_proc_exit" })
                psi.ArgumentList.Add(a);
            var p = Process.Start(psi);
            if (p is null) return (null, "error");
            var csv = new PresentMonCsv();
            p.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not { Length: > 0 } line) return;
                if (!csv.HasHeader) { csv.TryHeader(line); return; }
                if (csv.TryFrame(line, out string _, out var ms)) lock (_lock) _stats.Add(Environment.TickCount64, ms);
            };
            p.ErrorDataReceived += (_, e) => { if (e.Data?.Contains("access denied", StringComparison.OrdinalIgnoreCase) == true) _denied = true; };
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            return (p, "waiting");
        }
        catch (Exception ex) { log.LogDebug("presentmon: {Msg}", ex.Message); return (null, "error"); }
    }
}
