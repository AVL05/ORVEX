using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhoneBox.Agent;

// The per-application deck (D-14). Every button and every key combination is compiled into the agent: the tablet only lists
// them and names one by two ids. Nothing is typed, started or run — keys only — and the buttons of an application are sent
// only while that application is the one in front on the PC, so a tap can never land in another window.

internal sealed record DeckButton(string Id, string Icon, string Es, string En, string Keys);
/// <summary>A profile with no <see cref="Processes"/> is global: its combinations mean the same whatever is in front.</summary>
internal sealed record DeckProfileDef(string Id, string Name, string[] Processes, DeckButton[] Buttons);

internal sealed record PilotDeckButtonDto(string Id, string Icon, string Es, string En);
internal sealed record PilotDeckProfileDto(string Id, string Name, bool Ready, IReadOnlyList<PilotDeckButtonDto> Buttons);
internal sealed record PilotDeckDto(bool Enabled, string? Active, IReadOnlyList<PilotDeckProfileDto> Profiles);
internal sealed record PilotDeckPressRequest(string? Profile, string? Button);

internal static class DeckCatalog
{
    private static DeckButton B(string id, string icon, string es, string en, string keys) => new(id, icon, es, en, keys);

    internal static readonly DeckProfileDef[] Profiles =
    [
        new("photoshop", "Photoshop", ["Photoshop"],
        [
            B("brush", "pencil", "Pincel", "Brush", "b"), B("eraser", "x", "Borrador", "Eraser", "e"), B("move", "move", "Mover", "Move", "v"),
            B("lasso", "activity", "Lazo", "Lasso", "l"), B("undo", "rotate-ccw", "Deshacer", "Undo", "ctrl+z"), B("redo", "refresh-cw", "Rehacer", "Redo", "ctrl+shift+z"),
            B("smaller", "minus", "Pincel más fino", "Smaller brush", "bracketleft"), B("bigger", "plus", "Pincel más grueso", "Bigger brush", "bracketright"),
            B("newlayer", "layers", "Capa nueva", "New layer", "ctrl+shift+n"), B("duplicate", "copy", "Duplicar capa", "Duplicate layer", "ctrl+j"),
            B("transform", "maximize-2", "Transformar", "Transform", "ctrl+t"), B("deselect", "eye-off", "Deseleccionar", "Deselect", "ctrl+d"),
            B("save", "download", "Guardar", "Save", "ctrl+s"), B("export", "image", "Exportar", "Export", "ctrl+alt+shift+w"),
        ]),
        new("premiere", "Premiere Pro", ["Adobe Premiere Pro"],
        [
            B("play", "play", "Reproducir", "Play", "space"), B("cut", "scissors", "Cortar", "Razor", "ctrl+k"), B("select", "move", "Selección", "Select", "v"),
            B("razor", "scissors", "Cuchilla", "Razor tool", "c"), B("undo", "rotate-ccw", "Deshacer", "Undo", "ctrl+z"), B("in", "chevron-left", "Marcar entrada", "Mark in", "i"),
            B("out", "chevron-right", "Marcar salida", "Mark out", "o"), B("ripple", "trash-2", "Borrar y cerrar hueco", "Ripple delete", "shift+delete"), B("export", "download", "Exportar", "Export", "ctrl+m"),
        ]),
        new("vscode", "VS Code", ["Code"],
        [
            B("files", "file", "Ir a fichero", "Go to file", "ctrl+p"), B("palette", "terminal", "Comandos", "Command palette", "ctrl+shift+p"), B("panel", "terminal", "Panel inferior", "Toggle panel", "ctrl+j"),
            B("sidebar", "layout-grid", "Barra lateral", "Sidebar", "ctrl+b"), B("search", "search", "Buscar en todo", "Search all", "ctrl+shift+f"), B("format", "align-left", "Formatear", "Format", "shift+alt+f"),
            B("comment", "message-square", "Comentar", "Comment", "ctrl+slash"), B("save", "download", "Guardar", "Save", "ctrl+s"), B("undo", "rotate-ccw", "Deshacer", "Undo", "ctrl+z"),
        ]),
        new("browser", "Navegador", ["chrome", "msedge", "brave", "firefox", "opera", "vivaldi"],
        [
            B("back", "chevron-left", "Atrás", "Back", "alt+left"), B("forward", "chevron-right", "Adelante", "Forward", "alt+right"), B("reload", "refresh-cw", "Recargar", "Reload", "ctrl+r"),
            B("newtab", "plus", "Pestaña nueva", "New tab", "ctrl+t"), B("closetab", "x", "Cerrar pestaña", "Close tab", "ctrl+w"), B("reopen", "rotate-ccw", "Reabrir pestaña", "Reopen tab", "ctrl+shift+t"),
            B("nexttab", "skip-forward", "Pestaña siguiente", "Next tab", "ctrl+tab"), B("address", "search", "Barra de dirección", "Address bar", "ctrl+l"), B("full", "maximize-2", "Pantalla completa", "Full screen", "f11"),
        ]),
        // global combinations the owner assigns once in Discord › Keybinds; unlikely enough to mean nothing anywhere else
        new("discord", "Discord", [],
        [
            B("mute", "mic-off", "Silenciar micro", "Mute mic", "ctrl+alt+shift+f9"), B("deafen", "volume-x", "Ensordecer", "Deafen", "ctrl+alt+shift+f10"),
            B("overlay", "layers", "Superposición", "Overlay", "ctrl+alt+shift+f11"),
        ]),
        new("game", "Juego y Windows", [],
        [
            B("clip", "video", "Guardar clip", "Save clip", "win+alt+g"), B("record", "circle", "Grabar", "Record", "win+alt+r"), B("shot", "camera", "Captura", "Screenshot", "win+alt+printscreen"),
            B("mic", "mic-off", "Micro de la barra de juego", "Game Bar mic", "win+alt+m"), B("gamebar", "gamepad-2", "Barra de juego", "Game Bar", "win+g"), B("snip", "scissors", "Recorte", "Snip", "win+shift+s"),
            B("desktop", "monitor", "Escritorio", "Desktop", "win+d"), B("tasks", "layout-grid", "Vista de tareas", "Task view", "win+tab"),
        ]),
    ];
}

internal sealed class PilotDeckApi(Func<bool> enabled, Func<string?>? foreground = null, Func<string, bool>? send = null, Func<long>? clock = null)
{
    internal const int MaxBody = 128, MinPressGapMs = 80;
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private static readonly JsonSerializerOptions Out = new(JsonSerializerDefaults.Web);
    private readonly Func<string?> _foreground = foreground ?? Foreground;
    private readonly Func<string, bool> _send = send ?? Send;
    private readonly Func<long> _now = clock ?? (() => Environment.TickCount64);
    private readonly object _gate = new();
    private long _last = long.MinValue / 2;

    internal enum Result { Ok, Disabled, Invalid, Unknown, NotInFront, TooFast, Failed }

    private static bool Matches(DeckProfileDef p, string? process) => process is not null && p.Processes.Contains(process, StringComparer.OrdinalIgnoreCase);

    /// <summary>While the switch is off the tablet learns nothing, not even which application is in front.</summary>
    internal PilotDeckDto List()
    {
        if (!enabled()) return new(false, null, []);
        var front = _foreground();
        var profiles = DeckCatalog.Profiles.Select(p => new PilotDeckProfileDto(p.Id, p.Name, p.Processes.Length == 0 || Matches(p, front),
            p.Buttons.Select(b => new PilotDeckButtonDto(b.Id, b.Icon, b.Es, b.En)).ToList())).ToList();
        return new(true, DeckCatalog.Profiles.FirstOrDefault(p => Matches(p, front))?.Id, profiles);
    }

    internal Result Press(PilotDeckPressRequest r)
    {
        if (!enabled()) return Result.Disabled;
        if (r.Profile is null || r.Button is null) return Result.Invalid;
        var profile = DeckCatalog.Profiles.FirstOrDefault(p => p.Id == r.Profile);
        var button = profile?.Buttons.FirstOrDefault(b => b.Id == r.Button);
        if (profile is null || button is null) return Result.Unknown;
        lock (_gate)
        {
            var now = _now();
            if (now - _last < MinPressGapMs) return Result.TooFast;
            _last = now;
        }
        // read at the moment of sending, not when the list was drawn
        if (profile.Processes.Length > 0 && !Matches(profile, _foreground())) return Result.NotInFront;
        return _send(button.Keys) ? Result.Ok : Result.Failed;
    }

    public async Task<bool> HandleAsync(HttpContext ctx)
    {
        var path = ctx.Request.Path.Value?.ToLowerInvariant();
        var get = HttpMethods.IsGet(ctx.Request.Method); var post = HttpMethods.IsPost(ctx.Request.Method);
        switch (path)
        {
            case "/api/deck" when get: await Json(ctx, 200, List()); return true;
            case "/api/deck/press" when post:
            {
                var body = await ReadBody(ctx);
                var r = body is null ? Result.Invalid : Press(body);
                var status = r switch { Result.Ok => 200, Result.Disabled => 403, Result.Invalid => 400, Result.Unknown => 404, Result.NotInFront => 409, Result.TooFast => 429, _ => 502 };
                await Json(ctx, status, new { ok = r == Result.Ok }); return true;
            }
            case "/api/deck" or "/api/deck/press": ctx.Response.StatusCode = 405; return true;
            default: return false;
        }
    }

    private static async Task<PilotDeckPressRequest?> ReadBody(HttpContext ctx)
    {
        var req = ctx.Request;
        if (req.ContentType is null || !req.ContentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase)) return null;
        if (req.ContentLength is null or > MaxBody) return null;
        var buf = new byte[MaxBody + 1]; var n = 0;
        while (n < buf.Length) { var k = await req.Body.ReadAsync(buf.AsMemory(n), ctx.RequestAborted); if (k == 0) break; n += k; }
        if (n == 0 || n > MaxBody) return null;
        try { return JsonSerializer.Deserialize<PilotDeckPressRequest>(buf.AsSpan(0, n), Strict); } catch (JsonException) { return null; }
    }

    private static async Task Json(HttpContext ctx, int status, object dto)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        await ctx.Response.WriteAsync(JsonSerializer.Serialize(dto, dto.GetType(), Out), ctx.RequestAborted);
    }

    private static bool Send(string keys)
    {
        try { return KeySender.SendCombo(KeySender.Parse(keys)[0]); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>The process name of the window in front (Windows only); never its title or path.</summary>
    private static string? Foreground()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            var window = GetForegroundWindow();
            if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out var pid) == 0 || pid == 0) return null;
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
}
