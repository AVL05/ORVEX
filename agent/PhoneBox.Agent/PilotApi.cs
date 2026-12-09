using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

// ---- the only shapes the tablet receives over USB while the pilot profile is on (F02-03) ----
// Explicit, typed and minimal: nothing is copied from a source object by reflection, so a field added upstream later
// never reaches the tablet until it is added here on purpose. Names follow the panel's existing JSON (camelCase).

/// <summary>A session row the tablet may see: Claude Code and Codex only, opaque id, generic alias and status, safe timing.</summary>
internal sealed record PilotSessionDto(string Id, string Tool, string Name, string Project, string Status, long Since, long StartedAt,
    long? TurnStartedAt = null, long? Heartbeat = null, bool? Recent = null, string? Outcome = null, string? WaitingFor = null, string? Title = null,
    int? Slot = null, int? Siblings = null, string? Dir = null);

/// <summary>One second of frame history (presented frames): count, mean and worst frame time in ms.</summary>
internal sealed record PilotGamingPointDto(double? Fps, double? AvgMs, double? MaxMs);

/// <summary>The gaming page: the foreground game's name (no path, no command line), its session start and aggregated presented-frame statistics.</summary>
internal sealed record PilotGamingDto(string State, string? Game, long? SessionStartedAt, double? Fps, double? FpsAvg, double? Fps1Low,
    double? FrameMs, double? FrameP99Ms, string Metric, int WindowSec, IReadOnlyList<PilotGamingPointDto> History);

/// <summary>Which identifying details the owner let the tablet see (so it can tell "no title yet" from "titles are hidden").</summary>
internal sealed record PilotIdentityDto(bool Projects, bool Titles, bool Dirs);

/// <summary>The "work" frame: AI sessions only. The other keys exist (empty) so the panel's reader finds what it expects.</summary>
internal sealed record PilotWorkDto(IReadOnlyList<PilotSessionDto> Sessions, PilotIdentityDto? Identity = null)
{
    public object? Github => null;
    public object? Workbuddy => null;
    public IReadOnlyDictionary<string, object> Progress => EmptyMap;
    public IReadOnlyDictionary<string, object> Changes => EmptyMap;
    private static readonly Dictionary<string, object> EmptyMap = [];
}

internal sealed record PilotGpuDto(string Name, double? Util, double? Temp, double? Power, double? PowerLimit, double? VramUsed,
    double? VramTotal, double? Fan, double? Clock, string? Vendor);

internal sealed record PilotDiskDto(string Name, double UsedGb, double TotalGb);

/// <summary>System telemetry: numbers and hardware model names. No host name, user, path, process or network address.</summary>
internal sealed record PilotPcDto(double? Cpu, double? CpuTemp, string CpuName, double RamUsedGb, double RamTotalGb, PilotGpuDto? Gpu,
    IReadOnlyList<PilotGpuDto> Gpus, double NetDownBps, double NetUpBps, IReadOnlyList<PilotDiskDto> Disks, long UptimeSec,
    double? CpuPower, double? SwapUsedGb, double? SwapTotalGb, long Seq, string? RunId);

/// <summary>The state frame. Everything the pilot does not show is present as null/empty so the panel's reader finds its keys.</summary>
internal sealed record PilotStateDto(long Ts, string Os, string CfgVersion, long PushVersion, long EvSeq, PilotPcDto? Pc)
{
    public string Host => "pc";
    public IReadOnlyList<object> Events => [];
    public object? Update => null;
    public object? Media => null;
    public object? Audio => null;
    public object? MediaAudio => null;
    public object? Ping => null;
    public IReadOnlyList<string> Rules => [];
    public long? RulesPaused => null;
    public object? Privacy => null;
    public object? Obs => null;
    public IReadOnlyDictionary<string, object> Toggles => new Dictionary<string, object>();
    public IReadOnlyDictionary<string, object> Cycles => new Dictionary<string, object>();
    public object? PhoneMic => null;
}

/// <summary>One group of processes: name, count, CPU and memory. No window titles, command lines or process ids.</summary>
internal sealed record PilotProcGroupDto(string Name, string Title, int Count, double Cpu, double MemMb)
{
    public bool Locked => true; // the panel offers no "end process" for it
    public bool HasIcon => false;
}

internal sealed record PilotProcsDto(int Total, int GroupCount, IReadOnlyList<PilotProcGroupDto> Groups);

internal sealed record PilotWidgetDto(string Id, string Type, int X, int Y, int W, int H, AppearanceConfig? Appearance, GridPlace? Upright,
    bool? LandscapeHidden, IReadOnlyDictionary<string, object> Options);

internal sealed record PilotPageDto(string Id, string Title, string Icon, bool Enabled, int? IdleSec, AppearanceConfig? Appearance,
    object? Upright, IReadOnlyList<PilotWidgetDto> Widgets)
{
    public object? PhotoBg => null;
    public string? PictureRev => null;
}

/// <summary>Display settings the pilot tablet follows; no wallpaper, sounds, standby or unlock/lock behaviour.</summary>
internal sealed record PilotDisplayDto(string Language, bool ShowSeconds, string WeekStart, string Hour12, int IdleReturnSec, string Orientation,
    bool TabletRows, string Theme, bool EInk, bool NoShadows, int WidgetFill, string Accent, bool AutoBrightness, bool PixelShift,
    bool ControlsTop, string ControlsSide, string PageBar, string PageBarSide, int IdleDimMin, bool HomeScreen)
{
    public string Standby => "off";
    public bool Vibrate => false;
    public bool FinishToast => false;
    public bool FinishSound => false;
    public bool ApprovalSound => false;
    public bool NotifySound => false;
    public bool ArtTint => false;
    public bool KeepAwake => false;
}

/// <summary>The configuration the tablet gets: its pages and the allowed widgets, the display settings and nothing else.</summary>
internal sealed record PilotConfigBody(PilotDisplayDto Display, string? HomePage, IReadOnlyList<PilotPageDto> Pages)
{
    public object? Weather => null;
    public object? CodexBar => null;
    public object? Night => null;
    public string? WallpaperRev => null;
    public object? SoundRevs => null;
    public IReadOnlyList<object> Cameras => [];
    public IReadOnlyList<object> Shortcuts => [];
    public IReadOnlyList<object> Rules => [];
    public object? Charge => null;
    public object? Opencode => null;
    public object? WorkBuddy => null;
    public object? Bridge => null;
    public object? HomeAssistant => null;
    public object? MqttActions => null;
}

internal sealed record PilotConfigDto(string Version, PilotConfigBody Config);

/// <summary>What the controlled sources of the USB responses are (production: <see cref="PilotApi.FromServices"/>).</summary>
internal sealed record PilotSources(Func<PcSnapshot?> Pc, Func<IReadOnlyList<AgentSession>> Sessions, Func<IReadOnlyList<ProcGroup>> Procs,
    Func<AgentConfig> Settings, Func<string> ConfigVersion, Func<(long Seq, long Version)> PushPosition,
    Func<GamingSnapshot>? Gaming = null, PilotMediaSources? Media = null, Func<PilotControlsConfig>? Controls = null);

/// <summary>
/// Serves the tablet's five read-only paths itself while the pilot profile is on, from the DTOs above, and ends the request:
/// nothing on the USB port reaches an upstream handler (so a spoofed Host header cannot pick one). It sits right after
/// <see cref="RequestGate"/>, which has already authenticated the key; an open stream asks the gate again every second, so a
/// key that is revoked or a path that is not allowed any more ends it.
/// </summary>
internal sealed class PilotApi(PilotSources sources, RequestGate gate, int usbPort, WirelessLink? wireless = null)
{
    /// <summary>The widget types the pilot tablet may show: local system and AI-session widgets and plain labels.</summary>
    internal static readonly HashSet<string> WidgetTypes = new(PilotWidgetOptions.Types, StringComparer.Ordinal);

    internal static readonly string[] Tools = ["claude", "codex"];

    private readonly byte[] _salt = RandomNumberGenerator.GetBytes(16); // opaque ids differ in every agent run
    private PilotMediaApi? _media;
    private PilotQuickApi? _quick;
    private PilotQuickApi? QuickApi => sources.Controls is null ? null : _quick ??= new(sources.Controls);
    private PilotMediaApi? MediaApi => sources.Media is null ? null : _media ??= new(sources.Media, _salt);
    private readonly object _alias = new();
    private readonly Dictionary<string, int> _projects = new(StringComparer.Ordinal);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static PilotApi FromServices(IServiceProvider sp, RequestGate gate, int usbPort, WirelessLink? wireless = null) => new(new PilotSources(
        () => sp.GetRequiredService<SystemMonitor>().Snapshot(),
        () => sp.GetRequiredService<SessionMonitor>().PilotSnapshot(),
        () => sp.GetRequiredService<ProcessMonitor>().Snapshot(),
        () => sp.GetRequiredService<ConfigStore>().Get(),
        () => sp.GetRequiredService<ConfigStore>().Version.ToString(),
        () => { var p = sp.GetRequiredService<PushStore>(); return (p.Seq, p.Version); },
        () => sp.GetRequiredService<GamingMonitor>().Snapshot(),
        MediaSources(sp), () => sp.GetRequiredService<ConfigStore>().Get().PilotControls), gate, usbPort, wireless);

    private static PilotMediaSources? MediaSources(IServiceProvider sp)
    {
        if (sp.GetService<MediaMonitor>() is null || sp.GetService<ControlDeck>() is null || sp.GetService<ObsMonitor>() is null) return null; // a host without them (tests) serves no multimedia
        var media = sp.GetRequiredService<MediaMonitor>(); var deck = sp.GetRequiredService<ControlDeck>(); var obs = sp.GetRequiredService<ObsMonitor>();
        var cfg = sp.GetRequiredService<ConfigStore>();
        return new(() => media.Snapshot(), () => media.Art, media.ControlExactAsync, deck.PilotAudio, deck.PilotSetDevice, deck.PilotSetSession,
            () => { obs.Touch(); return obs.Snapshot(); }, () => cfg.Get().Obs.Enabled, () => cfg.Get().PilotControls.MediaControls,
            obs.SetSceneAsync, obs.SetMicMutedAsync, () => cfg.Get().PilotControls.ObsControls);
    }

    // ---- projections ----

    internal PilotSessionDto? Session(AgentSession s, PilotControlsConfig? identity = null, int slot = 1, int siblings = 1)
    {
        if (!Tools.Contains(s.Tool)) return null; // Claude Code and Codex only
        int n;
        lock (_alias)
        {
            var key = s.Tool + "|" + s.Project;
            if (!_projects.TryGetValue(key, out n)) _projects[key] = n = _projects.Count + 1;
        }
        var status = s.Status.Contains("wait", StringComparison.OrdinalIgnoreCase) ? "waiting"
            : s.Status.Contains("busy", StringComparison.OrdinalIgnoreCase) || s.Status.Contains("work", StringComparison.OrdinalIgnoreCase)
              || s.Status.Contains("run", StringComparison.OrdinalIgnoreCase) ? "busy" : "idle";
        var outcome = s.Outcome is "completed" or "aborted" ? s.Outcome : null;
        var id = "s" + Convert.ToHexString(SHA256.HashData([.. _salt, .. Encoding.UTF8.GetBytes(s.Id)]))[..12].ToLowerInvariant();
        // real identifying details only on the owner's explicit switches; otherwise the generic alias, as before
        var project = identity?.ShowProjectNames == true ? SessionMonitor.CleanTitle(s.Project) : null;
        if (project is { Length: > 60 }) project = project[..60];
        var title = identity?.ShowSessionTitles == true ? SessionMonitor.CleanTitle(s.Title) : null;
        var dir = identity?.ShowWorkingDirectory == true ? ShortDir(s.Cwd) : null;
        return new PilotSessionDto(id, s.Tool, (s.Tool == "claude" ? "Claude Code " : "Codex ") + n, project ?? "Project " + n, status, s.Since, s.StartedAt,
            s.TurnStartedAt, s.Heartbeat, s.Recent, outcome, Title: title, Slot: slot, Siblings: siblings, Dir: dir);
    }

    internal PilotGamingDto Gaming()
    {
        var g = sources.Gaming?.Invoke() ?? new GamingSnapshot("unsupported", null, null, null, null, null, null, null, []);
        return new PilotGamingDto(g.State, g.Game is { Length: > 0 } n ? n[..Math.Min(n.Length, 48)] : null, g.SessionStartedAt, g.Fps, g.FpsAvg, g.Fps1Low,
            g.FrameMs, g.FrameP99Ms, "presented", FrameStats.WindowMs / 1000, g.History.Select(h => new PilotGamingPointDto(h.Fps, h.AvgMs, h.MaxMs)).ToList());
    }

    /// <summary>The last two folders of a working directory ("GithubORVEX"): enough to tell two projects apart, never an absolute path.</summary>
    internal static string? ShortDir(string? cwd)
    {
        if (string.IsNullOrWhiteSpace(cwd)) return null;
        var parts = cwd.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.EndsWith(':')).ToArray();
        if (parts.Length == 0) return null;
        var tail = new string(string.Join('\\', parts.TakeLast(2)).Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        return tail.Length > 80 ? tail[^80..] : tail;
    }

    internal PilotWorkDto Work()
    {
        var identity = sources.Settings().PilotControls;
        var rows = sources.Sessions().Where(s => Tools.Contains(s.Tool)).ToList();
        // sessions of one project told apart by when they started (then by id), so "ORVEX #2" stays the same session while it runs
        var groups = rows.GroupBy(s => s.Tool + "|" + s.Project).ToDictionary(g => g.Key,
            g => g.OrderBy(s => s.StartedAt).ThenBy(s => s.Id, StringComparer.Ordinal).Select(s => s.Id).ToList());
        var list = rows.Select(s => { var g = groups[s.Tool + "|" + s.Project]; return Session(s, identity, g.IndexOf(s.Id) + 1, g.Count); })
            .OfType<PilotSessionDto>().ToList();
        return new(list, new PilotIdentityDto(identity.ShowProjectNames, identity.ShowSessionTitles, identity.ShowWorkingDirectory));
    }

    internal PilotStateDto State()
    {
        var (seq, version) = sources.PushPosition();
        return new PilotStateDto(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), AppPaths.Os, sources.ConfigVersion(), version, seq, Pc(sources.Pc()));
    }

    private static PilotGpuDto? Gpu(GpuInfo? g) => g is null ? null
        : new(g.Name, g.Util, g.Temp, g.Power, g.PowerLimit, g.VramUsed, g.VramTotal, g.Fan, g.Clock, g.Vendor);

    private static PilotPcDto? Pc(PcSnapshot? p) => p is null ? null : new(p.Cpu, p.CpuTemp, p.CpuName, p.RamUsedGb, p.RamTotalGb, Gpu(p.Gpu),
        (p.Gpus ?? []).Select(Gpu).OfType<PilotGpuDto>().ToList(), p.NetDownBps, p.NetUpBps,
        p.Disks.Select((d, i) => new PilotDiskDto(d.Name.Length == 2 && d.Name[1] == ':' ? d.Name : "Disk " + (i + 1), d.UsedGb, d.TotalGb)).ToList(),
        p.UptimeSec, p.CpuPower, p.SwapUsedGb, p.SwapTotalGb, p.Seq, p.RunId);

    internal PilotProcsDto Procs(int top)
    {
        var all = sources.Procs();
        return new PilotProcsDto(all.Sum(g => g.Count), all.Count,
            all.Take(Math.Clamp(top, 1, 40)).Select(g => new PilotProcGroupDto(g.Name, g.Title, g.Count, g.Cpu, g.MemMb)).ToList());
    }

    internal PilotConfigDto Config()
    {
        var c = sources.Settings();
        var d = c.Display;
        var pages = c.Pages.Select(p => new PilotPageDto(p.Id, p.Title, p.Icon, p.Enabled, p.IdleSec, p.Appearance, p.Upright,
            (p.Widgets ?? []).Where(w => WidgetTypes.Contains(w.Type)).Select(w => new PilotWidgetDto(w.Id, w.Type, w.X, w.Y, w.W, w.H,
                w.Appearance, w.Upright, w.LandscapeHidden, PilotWidgetOptions.Project(w.Type, w.Options))).ToList())).ToList();
        return new PilotConfigDto(sources.ConfigVersion(), new PilotConfigBody(new PilotDisplayDto(d.Language, d.ShowSeconds, d.WeekStart, d.Hour12,
            d.IdleReturnSec, d.Orientation, d.TabletRows, d.Theme, d.EInk, d.NoShadows, d.WidgetFill, d.Accent, d.AutoBrightness, d.PixelShift,
            d.ControlsTop, d.ControlsSide, d.PageBar, d.PageBarSide, d.IdleDimMin, d.HomeScreen), null, pages));
    }

    // ---- the middleware ----

    public async Task InvokeAsync(HttpContext ctx, Func<Task> next)
    {
        if ((ctx.Connection.LocalPort != usbPort && ctx.Connection.LocalPort != wireless?.Port) || !ctx.Request.IsHttps) { await next(); return; }
        var req = ctx.Request;
        switch (req.Path.Value?.ToLowerInvariant())
        {
            case "/api/state": await Write(ctx, State()); break;
            case "/api/config": await Write(ctx, Config()); break;
            case "/api/work": await Write(ctx, Work()); break;
            case "/api/gaming": await Write(ctx, Gaming()); break;
            case "/api/procs": await Write(ctx, Procs(int.TryParse(req.Query["top"], out var top) ? top : 12)); break;
            case "/api/stream": await Stream(ctx); break;
            default:
                if (MediaApi is { } m && await m.HandleAsync(ctx)) break;
                if (QuickApi is { } q && await q.HandleAsync(ctx)) break;
                ctx.Response.StatusCode = StatusCodes.Status404NotFound; break; // the gate lets nothing else this far
        }
    }

    private static Task Write(HttpContext ctx, object dto)
    {
        ctx.Response.ContentType = "application/json; charset=utf-8";
        return ctx.Response.WriteAsync(JsonSerializer.Serialize(dto, dto.GetType(), Json), ctx.RequestAborted);
    }

    /// <summary>Streams currently open (for tests: a lost transport or a revoked key must bring it back to zero).</summary>
    internal int OpenStreams;

    private async Task Stream(HttpContext ctx)
    {
        Interlocked.Increment(ref OpenStreams);
        var req = ctx.Request;
        var (port, method, path, origin, key) = (ctx.Connection.LocalPort, req.Method, req.Path, req.Headers.Origin.ToString(), req.Headers.Authorization.ToString());
        var ct = ctx.RequestAborted;
        // wireless: one stream per device; a newer one replaces this one, and revoking the device ends it
        WirelessStreams.Slot? slot = null;
        CancellationTokenSource? linked = null;
        if (wireless is not null && port == wireless.Port && WirelessLink.DeviceOf(ctx) is { } deviceId)
        {
            slot = wireless.Streams.Acquire(deviceId);
            ct = (linked = CancellationTokenSource.CreateLinkedTokenSource(ct, slot.Token)).Token;
        }
        ctx.Response.ContentType = "text/event-stream";
        ctx.Response.Headers["X-Accel-Buffering"] = "no";
        var lastWork = "";
        try
        {
            for (var tick = 0; !ct.IsCancellationRequested; tick++)
            {
                // the key may have been revoked (a phone unplugged, a new key) or the profile may no longer allow the path
                if (!gate.PhoneAllowed(port, req.IsHttps, method, path, origin, key)) break;
                await ctx.Response.WriteAsync($"event: state\ndata: {JsonSerializer.Serialize(State(), Json)}\n\n", ct);
                if (tick % 2 == 0)
                {
                    var work = JsonSerializer.Serialize(Work(), Json);
                    if (work != lastWork) { lastWork = work; await ctx.Response.WriteAsync($"event: work\ndata: {work}\n\n", ct); }
                }
                await ctx.Response.Body.FlushAsync(ct);
                await Task.Delay(1000, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        finally { slot?.Dispose(); linked?.Dispose(); Interlocked.Decrement(ref OpenStreams); }
    }
}
