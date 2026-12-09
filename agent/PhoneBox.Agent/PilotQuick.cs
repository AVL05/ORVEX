using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhoneBox.Agent;

// Quick application shortcuts (Phase 09). The owner approves applications on this PC (local management page); the tablet only
// lists them by opaque id and name and asks for one by that id. No path, argument, command, folder or process detail ever
// leaves the PC, and nothing the tablet sends is ever used as a path or an argument.

internal sealed record PilotQuickItemDto(string Id, string Name, bool Available, bool HasIcon, bool Home);
internal sealed record PilotQuickHomeDto(bool Scenes, bool Mics, bool MasterMute);
internal sealed record PilotQuickDto(bool Enabled, IReadOnlyList<PilotQuickItemDto> Items, PilotQuickHomeDto Home);
internal sealed record PilotQuickLaunchRequest(string? Id);

internal sealed class PilotQuickApi(Func<PilotControlsConfig> cfg, Func<string, string?, bool>? start = null, Func<long>? clock = null, Func<string, bool>? running = null)
{
    private readonly Func<string, bool> _running = running ?? QuickLaunch.IsRunning;
    internal const int MaxBody = 128, MaxIconBytes = 24 * 1024, ShortcutGapMs = 4000, GlobalGapMs = 400;
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private static readonly JsonSerializerOptions Out = new(JsonSerializerDefaults.Web);
    private readonly Func<string, string?, bool> _start = start ?? QuickLaunch.StartProcess;
    private readonly Func<long> _now = clock ?? (() => Environment.TickCount64);
    private readonly object _gate = new();
    private readonly Dictionary<string, long> _last = [];
    private long _lastAny = long.MinValue / 2;
    private readonly Dictionary<string, (string Path, DateTime Stamp, byte[]? Png)> _icons = [];

    internal enum Result { Ok, Disabled, Invalid, Unknown, Unavailable, TooFast, Failed, AlreadyRunning }

    private IEnumerable<QuickShortcutConfig> Approved(PilotControlsConfig c) =>
        c.Shortcuts.Where(s => s.Enabled && QuickShortcutConfig.ValidId(s.Id)).OrderBy(s => s.Order).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase);

    internal PilotQuickDto List()
    {
        var c = cfg();
        var home = new PilotQuickHomeDto(c.HomeQuick.Scenes, c.HomeQuick.Mics, c.HomeQuick.MasterMute);
        if (!c.QuickLaunch) return new(false, [], home);
        return new(true, Approved(c).Select(s => new PilotQuickItemDto(s.Id!, s.Name, QuickLaunch.Usable(s.Path) is null, Icon(s) is not null, s.Home)).ToList(), home);
    }

    internal Result Launch(PilotQuickLaunchRequest r)
    {
        var c = cfg();
        if (!c.QuickLaunch) return Result.Disabled;
        if (r.Id is not { } id || !QuickShortcutConfig.ValidId(id)) return Result.Invalid;
        var s = Approved(c).FirstOrDefault(x => x.Id == id);
        if (s is null) return Result.Unknown;
        lock (_gate)
        {
            var now = _now();
            if (now - _lastAny < GlobalGapMs || (_last.TryGetValue(id, out var last) && now - last < ShortcutGapMs)) return Result.TooFast;
            _lastAny = now; _last[id] = now;
        }
        if (QuickLaunch.Usable(s.Path) is not null) return Result.Unavailable;
        if (_running(s.Path)) return Result.AlreadyRunning; // no second instance of a program that is already open
        return _start(s.Path, s.Arguments) ? Result.Ok : Result.Failed;
    }

    /// <summary>A small PNG of the application's own icon (cached while the file is unchanged); null when it has none.</summary>
    internal byte[]? Icon(QuickShortcutConfig s)
    {
        if (QuickLaunch.Usable(s.Path) is not null) return null;
        var stamp = File.GetLastWriteTimeUtc(s.Path);
        lock (_gate)
        {
            if (_icons.TryGetValue(s.Id!, out var hit) && hit.Path == s.Path && hit.Stamp == stamp) return hit.Png;
            if (_icons.Count > 32) _icons.Clear();
        }
        var png = QuickLaunch.ExtractIcon(s.Path);
        if (png is { Length: > MaxIconBytes }) png = null;
        lock (_gate) _icons[s.Id!] = (s.Path, stamp, png);
        return png;
    }

    private static int Status(Result r) => r switch
    {
        Result.Ok => 200, Result.AlreadyRunning => 202, Result.Disabled => 403, Result.Invalid => 400, Result.Unknown => 404, Result.Unavailable => 409, Result.Failed => 502, _ => 429,
    };

    private static string Code(Result r) => r switch
    {
        Result.Ok => "ok", Result.AlreadyRunning => "already-running", Result.Disabled => "launch-disabled", Result.Invalid => "invalid", Result.Unknown => "unknown-shortcut",
        Result.Unavailable => "unavailable", Result.Failed => "failed", _ => "too-fast",
    };

    private static async Task<PilotQuickLaunchRequest?> ReadBody(HttpContext ctx)
    {
        var req = ctx.Request;
        if (req.ContentType is null || !req.ContentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase)) return null;
        if (req.ContentLength is null or > MaxBody) return null;
        var buf = new byte[MaxBody + 1]; var n = 0;
        while (n < buf.Length) { var k = await req.Body.ReadAsync(buf.AsMemory(n), ctx.RequestAborted); if (k == 0) break; n += k; }
        if (n == 0 || n > MaxBody) return null;
        try { return JsonSerializer.Deserialize<PilotQuickLaunchRequest>(buf.AsSpan(0, n), Strict); } catch (JsonException) { return null; }
    }

    public async Task<bool> HandleAsync(HttpContext ctx)
    {
        var path = ctx.Request.Path.Value?.ToLowerInvariant();
        var get = HttpMethods.IsGet(ctx.Request.Method); var post = HttpMethods.IsPost(ctx.Request.Method);
        switch (path)
        {
            case "/api/quick" when get:
                ctx.Response.ContentType = "application/json; charset=utf-8";
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(List(), Out), ctx.RequestAborted); return true;
            case "/api/quick/icon" when get:
            {
                var c = cfg();
                var id = ctx.Request.Query["id"].ToString();
                var s = c.QuickLaunch && QuickShortcutConfig.ValidId(id) ? Approved(c).FirstOrDefault(x => x.Id == id) : null;
                if (s is null || Icon(s) is not { } png) { ctx.Response.StatusCode = 404; return true; }
                ctx.Response.ContentType = "image/png";
                ctx.Response.Headers.CacheControl = "private, max-age=3600";
                ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
                await ctx.Response.Body.WriteAsync(png, ctx.RequestAborted); return true;
            }
            case "/api/quick/launch" when post:
            {
                var b = await ReadBody(ctx);
                var r = b is null ? Result.Invalid : Launch(b);
                ctx.Response.StatusCode = Status(r);
                ctx.Response.ContentType = "application/json; charset=utf-8";
                var good = r is Result.Ok or Result.AlreadyRunning;
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(new { ok = good, running = r == Result.AlreadyRunning, error = good ? null : Code(r) }, Out), ctx.RequestAborted);
                return true;
            }
            case "/api/quick" or "/api/quick/icon" or "/api/quick/launch": ctx.Response.StatusCode = 405; return true;
            default: return false;
        }
    }
}

/// <summary>Checks a configured target and starts it directly (no shell, no search path, no URL).</summary>
internal static class QuickLaunch
{
    /// <summary>Command interpreters and system tools that run other things: never a shortcut, however they are spelled in the config.</summary>
    internal static readonly HashSet<string> Denied = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd.exe", "powershell.exe", "pwsh.exe", "powershell_ise.exe", "wscript.exe", "cscript.exe", "mshta.exe", "rundll32.exe", "regsvr32.exe",
        "msiexec.exe", "wsl.exe", "bash.exe", "reg.exe", "regedit.exe", "schtasks.exe", "sc.exe", "net.exe", "net1.exe", "certutil.exe",
        "bitsadmin.exe", "forfiles.exe", "wmic.exe", "installutil.exe", "msbuild.exe", "cmstp.exe", "conhost.exe", "runas.exe",
        "psexec.exe", "taskkill.exe", "shutdown.exe", "diskpart.exe", "format.com",
    };

    /// <summary>Null when <paramref name="path"/> may be started; else why not.</summary>
    internal static string? Usable(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 260) return "path";
        if (path.IndexOfAny(['\0', '\r', '\n', '"', '<', '>', '|', '*', '?']) >= 0) return "path";
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal)) return "not-local";
        if (path.Contains("..", StringComparison.Ordinal)) return "path";
        if (!string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)) return "not-exe";
        if (Denied.Contains(Path.GetFileName(path))) return "denied";
        try
        {
            if (!File.Exists(path)) return "missing";
            if (new FileInfo(path).LinkTarget is not null) return "link";
            if (!string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase)) return "path";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return "missing"; }
        return null;
    }

    /// <summary>
    /// Whether this very program (same file) is already running, so a second tap does not open a second copy. Windows Explorer is the
    /// shell and always runs, so it is never "already open" (each launch is a new window). A process this agent may not inspect counts as not running.
    /// </summary>
    internal static bool IsRunning(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (string.Equals(name, "explorer", StringComparison.OrdinalIgnoreCase)) return false;
        // a Microsoft Store app is started through its alias in WindowsApps, but runs from its package folder: match it by program name
        var alias = string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "WindowsApps", StringComparison.OrdinalIgnoreCase);
        try
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                if (alias) { p.Dispose(); return true; }
                using (p)
                {
                    try { if (string.Equals(p.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase)) return true; }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { }
                }
            }
        }
        catch (InvalidOperationException) { }
        return false;
    }

    internal static bool StartProcess(string path, string? arguments)
    {
        try
        {
            var info = new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path) ?? "" };
            if (!string.IsNullOrEmpty(arguments)) info.Arguments = arguments;
            using var p = Process.Start(info);
            return p is not null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { return false; }
    }

    /// <summary>The program's own icon as a 48 x 48 PNG (Windows only); null elsewhere or when it has none.</summary>
    internal static byte[]? ExtractIcon(string path)
    {
#if WINDOWS
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null) return null;
            using var src = icon.ToBitmap();
            using var bmp = new System.Drawing.Bitmap(48, 48);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.Clear(System.Drawing.Color.Transparent);
                g.DrawImage(src, 0, 0, 48, 48);
            }
            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            return ms.ToArray();
        }
        catch { return null; }
#else
        return null;
#endif
    }
}
