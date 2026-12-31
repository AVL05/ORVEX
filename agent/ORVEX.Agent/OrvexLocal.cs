using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ORVEX.Agent;

/// <summary>
/// The local management page of the pilot (<c>http://127.0.0.1:8765/orvex</c>) and its API. It exists only on the agent's loopback
/// port: the USB tunnel serves a closed list of read-only paths and refuses everything else before routing (PilotProfile), so the
/// tablet cannot reach it. Nothing here returns the OBS password (it is write-only), and it never turns on an OBS write operation.
/// </summary>
internal static class OrvexLocal
{
    private static readonly JsonSerializerOptions Out = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    internal sealed record BoolRequest(bool? Enabled);
    internal sealed record IdentityRequest(string? Field, bool? Enabled);
    internal sealed record ApprovalsRequest(string? Field, bool? Enabled);
    internal sealed record HookRequest(string? Product, bool? Install);
    internal sealed record MicsRequest(List<string>? Mics);
    internal sealed record HomeQuickRequest(bool? Scenes, bool? Mics, bool? MasterMute);
    internal sealed record ShortcutRequest(string? Id, string? Name, string? Path, string? Arguments, bool? Enabled, int? Order, bool? Home);
    internal sealed record ShortcutsRequest(List<ShortcutRequest>? Shortcuts);
    internal sealed record ObsRequest(bool? Enabled, string? Url, string? Password, bool? ClearPassword);

    /// <summary>obs-websocket is only ever reached on this computer: its credentials never leave it.</summary>
    internal static bool LocalObsUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme is "ws" or "wss") && u.IsLoopback && string.IsNullOrEmpty(u.UserInfo)
        && u.AbsolutePath is "/" && u.Query.Length == 0 && u.Port is >= 1 and <= 65535;

    /// <summary>Well-known install locations, offered as one-click suggestions. Nothing is added, started or read from them.</summary>
    internal static IEnumerable<(string Name, string Path)> Suggestions()
    {
        string E(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        var candidates = new (string, string)[]
        {
            ("Visual Studio Code", Path.Combine(E(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code", "Code.exe")),
            ("Spotify", Path.Combine(E(Environment.SpecialFolder.ApplicationData), "Spotify", "Spotify.exe")),
            ("Spotify", Path.Combine(E(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "Spotify.exe")),
            ("OBS Studio", Path.Combine(E(Environment.SpecialFolder.ProgramFiles), "obs-studio", "bin", "64bit", "obs64.exe")),
            ("Steam", Path.Combine(E(Environment.SpecialFolder.ProgramFilesX86), "Steam", "steam.exe")),
            ("Explorador de archivos", Path.Combine(E(Environment.SpecialFolder.Windows), "explorer.exe")),
        };
        return candidates.Where(c => QuickLaunch.Usable(c.Item2) is null);
    }

    internal static object Status(ConfigStore cfg, AdbReverse adb, UsbLink usb, ObsMonitor obs, AgentEndpoint endpoint)
    {
        var c = cfg.Get();
        var o = obs.Snapshot();
        var obsState = !c.Obs.Enabled ? "disabled" : o.Connected ? "connected" : o.Error is { } e && e.Contains("password", StringComparison.OrdinalIgnoreCase) ? "auth" : "disconnected";
        return new
        {
            product = "ORVEX", version = AppPaths.Version, pilot = PilotProfile.Active,
            startup = new { enabled = Autostart.IsEnabled },
            usb = new { connected = adb.Connected, devices = adb.Connected ? adb.Devices.Split(", ").Length : 0, tunnelPort = usb.Port, stablePort = usb.StablePort, detail = adb.LastState },
            adb = new { startServer = c.PilotControls.StartAdbServer, trustedAdbFound = AdbServerStarter.TrustedAdb(c.PilotControls.AdbPath, androidHome: Environment.GetEnvironmentVariable("ANDROID_HOME")) is not null },
            media = new { controls = c.PilotControls.MediaControls },
            deck = new { enabled = c.PilotControls.Deck },
            approvals = new { commands = c.PilotControls.ApproveCommands, remote = c.PilotControls.RemoteApprovals, usb = c.PilotControls.RemoteApprovalsUsb, claudeHook = Environment.ProcessPath is { } exe0 && PilotHooks.Installed(ClaudeHook.SettingsPath, exe0), codexHook = Environment.ProcessPath is { } exe1 && PilotHooks.Installed(CodexHook.HooksPath, exe1) },
            identity = new { projects = c.PilotControls.ShowProjectNames, titles = c.PilotControls.ShowSessionTitles, dirs = c.PilotControls.ShowWorkingDirectory },
            presentMon = new { installed = File.Exists(GamingMonitor.PresentMonPath) },
            obs = new { enabled = c.Obs.Enabled, url = c.Obs.Url, passwordSet = !string.IsNullOrEmpty(c.Obs.Password), state = obsState, readOnly = true },
            quick = new
            {
                obsControls = c.PilotControls.ObsControls, obsMics = c.PilotControls.ObsMics, quickLaunch = c.PilotControls.QuickLaunch,
                home = c.PilotControls.HomeQuick,
                shortcuts = c.PilotControls.Shortcuts.Select(x => new { x.Id, x.Name, x.Path, x.Arguments, x.Enabled, x.Order, x.Home, problem = QuickLaunch.Usable(x.Path) }),
                suggestions = Suggestions().Select(x => new { name = x.Name, path = x.Path }),
            },
            localPort = endpoint.Port,
        };
    }

    private static string? Mutate(ConfigStore cfg, Action<AgentConfig> change)
    {
        var json = JsonSerializer.Serialize(cfg.Get(), ConfigStore.WriteOpts);
        var copy = JsonSerializer.Deserialize<AgentConfig>(json, ConfigStore.WriteOpts)!;
        change(copy);
        return cfg.Save(JsonSerializer.Serialize(copy, ConfigStore.WriteOpts), cfg.Version);
    }

    private static async Task<T?> Body<T>(HttpRequest req, int max = 1024) where T : class
    {
        if (req.ContentType is null || !req.ContentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) || req.ContentLength is null || req.ContentLength > max) return null;
        try { return await JsonSerializer.DeserializeAsync<T>(req.Body, Strict, req.HttpContext.RequestAborted); } catch (JsonException) { return null; }
    }

    internal static string Diagnostics(ConfigStore cfg, AdbReverse adb, UsbLink usb, ObsMonitor obs)
    {
        var c = cfg.Get();
        var o = obs.Snapshot();
        var sb = new StringBuilder();
        sb.AppendLine($"ORVEX {AppPaths.Version} · pilot={(PilotProfile.Active ? "on" : "off")} · {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Agent: pid {Environment.ProcessId}, standard user: {!IsElevated()}");
        sb.AppendLine($"Listeners: 127.0.0.1:8765 (local), 127.0.0.1:{usb.Port} (USB tunnel, {(usb.StablePort ? "stable" : "random")} port); inherited Wi-Fi listener: never opened in the pilot; dedicated wireless listener: see the wireless section");
        sb.AppendLine($"Tablet over USB: {(adb.Connected ? "connected" : "not connected")} ({(adb.Connected ? adb.Devices.Split(", ").Length : 0)} device(s))");
        sb.AppendLine($"Last USB state: {adb.LastState ?? "(none yet)"}");
        sb.AppendLine($"adb server start: {(c.PilotControls.StartAdbServer ? "allowed when none runs" : "off")}; trusted adb.exe found: {AdbServerStarter.TrustedAdb(c.PilotControls.AdbPath, androidHome: Environment.GetEnvironmentVariable("ANDROID_HOME")) is not null}");
        sb.AppendLine($"Windows startup: {(Autostart.IsEnabled ? "on" : "off")}");
        sb.AppendLine($"Multimedia controls: {(c.PilotControls.MediaControls ? "on" : "off")}");
        sb.AppendLine($"Quick controls: OBS scene/mic={(c.PilotControls.ObsControls ? "on" : "off")} ({c.PilotControls.ObsMics.Count} mic(s)), app launch={(c.PilotControls.QuickLaunch ? "on" : "off")} ({c.PilotControls.Shortcuts.Count(x => x.Enabled)} shortcut(s))");
        sb.AppendLine($"PresentMon installed: {File.Exists(GamingMonitor.PresentMonPath)}");
        sb.AppendLine($"OBS: enabled={c.Obs.Enabled}, connected={o.Connected}, password set={!string.IsNullOrEmpty(c.Obs.Password)}, error={(o.Error ?? "-")}");
        return sb.ToString();
    }

    private static bool IsElevated()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try { using var id = System.Security.Principal.WindowsIdentity.GetCurrent(); return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); }
        catch { return false; }
    }

    private static bool Local(HttpContext ctx, AgentEndpoint endpoint) => ctx.Connection.LocalPort == endpoint.Port;

    public static void Map(WebApplication app)
    {
        var endpoint = app.Services.GetRequiredService<AgentEndpoint>();
        app.MapGet("/orvex", (HttpContext ctx) => Local(ctx, endpoint) ? Results.Content(Page.Html, "text/html; charset=utf-8") : Results.NotFound());
        // bookmarks from before the page was renamed; the same local port only
        app.MapGet("/jarvis", (HttpContext ctx) => Local(ctx, endpoint) ? Results.Redirect("/orvex") : Results.NotFound());
        app.MapGet("/api/orvex/status", (HttpContext ctx, ConfigStore cfg, AdbReverse adb, UsbLink usb, ObsMonitor obs) =>
            Local(ctx, endpoint) ? Results.Json(Status(cfg, adb, usb, obs, endpoint), Out) : Results.NotFound());
        app.MapGet("/api/orvex/diagnostics", (HttpContext ctx, ConfigStore cfg, AdbReverse adb, UsbLink usb, ObsMonitor obs) =>
            Local(ctx, endpoint) ? Results.Text(Diagnostics(cfg, adb, usb, obs), "text/plain; charset=utf-8") : Results.NotFound());
        app.MapPost("/api/orvex/startup", async (HttpContext ctx) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            if (await Body<BoolRequest>(ctx.Request) is not { Enabled: { } on }) return Results.BadRequest(new { error = "invalid" });
            return Autostart.Set(on) is { } error ? Results.Json(new { error }, Out, statusCode: 500) : Results.Json(new { ok = true, enabled = Autostart.IsEnabled }, Out);
        });
        app.MapPost("/api/orvex/approvals", async (HttpContext ctx, ConfigStore cfg) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            if (await Body<ApprovalsRequest>(ctx.Request) is not { Field: { } field, Enabled: { } on } || field is not ("remote" or "usb" or "commands"))
                return Results.BadRequest(new { error = "invalid" });
            return Mutate(cfg, c =>
            {
                var x = c.PilotControls;
                if (field == "remote") { x.RemoteApprovals = on; if (!on) x.RemoteApprovalsUsb = x.ApproveCommands = false; }
                else if (field == "usb") x.RemoteApprovalsUsb = on && x.RemoteApprovals;
                else x.ApproveCommands = on && x.RemoteApprovals;
            })
                is { } error ? Results.Json(new { error }, Out, statusCode: 409) : Results.Json(new { ok = true, field, enabled = on }, Out);
        });
        // install / remove the one ORVEX hook; only the owner, on this PC, and only when asked: the agent never edits these files on its own
        app.MapPost("/api/orvex/hooks", async (HttpContext ctx) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            if (await Body<HookRequest>(ctx.Request) is not { Product: { } product, Install: { } install } || product is not ("claude" or "codex") || Environment.ProcessPath is not { } exe)
                return Results.BadRequest(new { error = "invalid" });
            return PilotHooks.Configure(install, product == "claude" ? ClaudeHook.SettingsPath : CodexHook.HooksPath, exe) is { } error
                ? Results.Json(new { error }, Out, statusCode: 409) : Results.Json(new { ok = true }, Out);
        });
        app.MapPost("/api/orvex/deck", async (HttpContext ctx, ConfigStore cfg) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            if (await Body<BoolRequest>(ctx.Request) is not { Enabled: { } on }) return Results.BadRequest(new { error = "invalid" });
            return Mutate(cfg, c => c.PilotControls.Deck = on) is { } error ? Results.Json(new { error }, Out, statusCode: 409) : Results.Json(new { ok = true, enabled = on }, Out);
        });
        app.MapPost("/api/orvex/identity", async (HttpContext ctx, ConfigStore cfg) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            if (await Body<IdentityRequest>(ctx.Request) is not { Field: { } field, Enabled: { } on } || field is not ("projects" or "titles" or "dirs"))
                return Results.BadRequest(new { error = "invalid" });
            return Mutate(cfg, c =>
            {
                if (field == "projects") c.PilotControls.ShowProjectNames = on;
                else if (field == "titles") c.PilotControls.ShowSessionTitles = on;
                else c.PilotControls.ShowWorkingDirectory = on;
            }) is { } error ? Results.Json(new { error }, Out, statusCode: 409) : Results.Json(new { ok = true, field, enabled = on }, Out);
        });
        app.MapPost("/api/orvex/media-controls", async (HttpContext ctx, ConfigStore cfg) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            if (await Body<BoolRequest>(ctx.Request) is not { Enabled: { } on }) return Results.BadRequest(new { error = "invalid" });
            return Mutate(cfg, c => c.PilotControls.MediaControls = on) is { } error ? Results.Json(new { error }, Out, statusCode: 409) : Results.Json(new { ok = true, enabled = on }, Out);
        });
        app.MapPost("/api/orvex/obs", async (HttpContext ctx, ConfigStore cfg) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            if (await Body<ObsRequest>(ctx.Request) is not { } r || (r.Password is { Length: > 128 }) || (r.Url is not null && !LocalObsUrl(r.Url)))
                return Results.BadRequest(new { error = "invalid (obs-websocket must be ws://127.0.0.1 or localhost)" });
            var error = Mutate(cfg, c =>
            {
                if (r.Enabled is { } e) c.Obs.Enabled = e;
                if (r.Url is not null) c.Obs.Url = r.Url;
                if (r.ClearPassword == true) c.Obs.Password = null;
                else if (!string.IsNullOrEmpty(r.Password)) c.Obs.Password = r.Password;
            });
            return error is not null ? Results.Json(new { error }, Out, statusCode: 409) : Results.Json(new { ok = true }, Out);
        });
        app.MapPost("/api/orvex/obs-controls", async (HttpContext ctx, ConfigStore cfg) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            if (await Body<BoolRequest>(ctx.Request) is not { Enabled: { } on }) return Results.BadRequest(new { error = "invalid" });
            return Mutate(cfg, c => c.PilotControls.ObsControls = on) is { } error ? Results.Json(new { error }, Out, statusCode: 409) : Results.Json(new { ok = true, enabled = on }, Out);
        });
        app.MapPost("/api/orvex/quick-launch", async (HttpContext ctx, ConfigStore cfg) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            if (await Body<BoolRequest>(ctx.Request) is not { Enabled: { } on }) return Results.BadRequest(new { error = "invalid" });
            return Mutate(cfg, c => c.PilotControls.QuickLaunch = on) is { } error ? Results.Json(new { error }, Out, statusCode: 409) : Results.Json(new { ok = true, enabled = on }, Out);
        });
        app.MapGet("/api/orvex/obs-inputs", async (HttpContext ctx, ObsMonitor obs) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted); limit.CancelAfter(TimeSpan.FromSeconds(12));
                var list = await obs.ListAudioInputsAsync(limit.Token);
                return Results.Json(new { connected = list is not null, inputs = (list ?? []).Select(i => new { name = i.Name, kind = i.Kind }) }, Out);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ctx.RequestAborted.IsCancellationRequested) { return Results.Json(new { connected = false, inputs = Array.Empty<object>() }, Out); }
        });
        app.MapPost("/api/orvex/obs-mics", async (HttpContext ctx, ConfigStore cfg, ObsMonitor obs) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            if (await Body<MicsRequest>(ctx.Request, 2048) is not { Mics: { } wanted } || wanted.Count > PilotControlsConfig.MaxMics || wanted.Any(m => string.IsNullOrWhiteSpace(m) || m.Length > 100))
                return Results.BadRequest(new { error = "invalid" });
            // a microphone is picked from what OBS lists; without OBS running, only names already approved may stay
            var known = cfg.Get().PilotControls.ObsMics;
            IReadOnlyList<(string Name, string Kind)>? live = null;
            try { using var limit = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted); limit.CancelAfter(TimeSpan.FromSeconds(12)); live = await obs.ListAudioInputsAsync(limit.Token); } catch (Exception ex) when (ex is not OperationCanceledException) { }
            var bad = wanted.FirstOrDefault(m => !known.Contains(m, StringComparer.Ordinal) && (live is null || !live.Any(i => i.Name == m)));
            if (bad is not null) return Results.BadRequest(new { error = live is null ? "OBS must be running to add a microphone" : "that input is not an OBS audio input" });
            return Mutate(cfg, c => c.PilotControls.ObsMics = wanted) is { } error ? Results.Json(new { error }, Out, statusCode: 409) : Results.Json(new { ok = true }, Out);
        });
        app.MapPost("/api/orvex/home-quick", async (HttpContext ctx, ConfigStore cfg) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            if (await Body<HomeQuickRequest>(ctx.Request) is not { } r) return Results.BadRequest(new { error = "invalid" });
            return Mutate(cfg, c =>
            {
                if (r.Scenes is { } a) c.PilotControls.HomeQuick.Scenes = a;
                if (r.Mics is { } b) c.PilotControls.HomeQuick.Mics = b;
                if (r.MasterMute is { } m) c.PilotControls.HomeQuick.MasterMute = m;
            }) is { } error ? Results.Json(new { error }, Out, statusCode: 409) : Results.Json(new { ok = true }, Out);
        });
        app.MapPost("/api/orvex/shortcuts", async (HttpContext ctx, ConfigStore cfg) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            if (await Body<ShortcutsRequest>(ctx.Request, 8192) is not { Shortcuts: { } rows } || rows.Count > PilotControlsConfig.MaxShortcuts)
                return Results.BadRequest(new { error = "invalid" });
            var known = cfg.Get().PilotControls.Shortcuts.Where(x => x.Id is not null).Select(x => x.Id!).ToHashSet(StringComparer.Ordinal);
            var list = new List<QuickShortcutConfig>();
            foreach (var r in rows)
            {
                // a program is only ever started from a path that passes the same check the launch applies (a disabled row may be incomplete)
                var path = (r.Path ?? "").Trim().Trim('"');
                if (r.Enabled != false && QuickLaunch.Usable(path) is { } why)
                    return Results.BadRequest(new { error = $"“{r.Name}”: " + why switch { "missing" => "the file does not exist", "not-exe" => "it must be an .exe", "denied" => "that program cannot be a shortcut", "not-local" => "it must be a local path", _ => "invalid path" } });
                list.Add(new QuickShortcutConfig
                {
                    Id = r.Id is { } id && known.Contains(id) ? id : null, Name = r.Name ?? "", Path = path, Arguments = r.Arguments,
                    Enabled = r.Enabled ?? true, Order = r.Order ?? list.Count, Home = r.Home ?? true,
                });
            }
            return Mutate(cfg, c => c.PilotControls.Shortcuts = list) is { } error ? Results.Json(new { error }, Out, statusCode: 409) : Results.Json(new { ok = true }, Out);
        });
        app.MapPost("/api/orvex/reconnect", (HttpContext ctx, AdbReverse adb) =>
        {
            if (!Local(ctx, endpoint)) return Results.NotFound();
            adb.Nudge();
            return Results.Json(new { ok = true }, Out);
        });
    }

    private static class Page
    {
        // Same identity as the tablet's dashboard: dark flat surfaces, one teal accent. No external resources, no framework.
        internal const string Html = """
<!doctype html><html lang="es"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>ORVEX · Configuración local</title>
<style>
:root{--bg:#07090c;--card:#12161c;--line:#232a33;--text:#e8edf2;--muted:#8d99a6;--ac:#2dd4bf}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:15px/1.45 "Segoe UI",system-ui,sans-serif}
header{display:flex;align-items:center;gap:14px;padding:22px 32px;border-bottom:1px solid var(--line)}
header b{letter-spacing:.35em;font-size:20px}header small{color:var(--muted)}
main{max-width:980px;margin:0 auto;padding:24px 32px;display:grid;grid-template-columns:1fr 1fr;gap:16px}
section{background:var(--card);border:1px solid var(--line);border-radius:14px;padding:18px 20px}
section.wide{grid-column:1/-1}h2{margin:0 0 10px;font-size:13px;letter-spacing:.14em;text-transform:uppercase;color:var(--muted)}
[hidden]{display:none!important}.row{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:6px 0}.pill{padding:3px 12px;border-radius:99px;background:#1c232b;color:var(--muted);font-size:13px}
.ok{background:rgba(34,197,94,.18);color:#86efac}.warn{background:rgba(245,158,11,.18);color:#fcd34d}.bad{background:rgba(239,68,68,.2);color:#fca5a5}
button{background:#1c232b;color:var(--text);border:1px solid var(--line);border-radius:10px;padding:7px 14px;font:inherit;cursor:pointer}button:hover{border-color:var(--ac)}
button.on{background:var(--ac);color:#04110f;border-color:transparent}input{background:#0b0f14;color:var(--text);border:1px solid var(--line);border-radius:8px;padding:7px 10px;font:inherit;width:100%}
hr{border:0;border-top:1px solid var(--line);margin:12px 0}.chips{display:flex;flex-wrap:wrap;gap:8px}.chips label{display:flex;gap:6px;align-items:center;background:#1c232b;border-radius:99px;padding:4px 12px;cursor:pointer}
.sc{display:grid;grid-template-columns:140px 1fr 120px auto auto auto;gap:8px;align-items:center;padding:6px 0}.sc input{width:100%}.sc.bad input.p{border-color:#ef4444}.sc button{padding:5px 10px}
pre{margin:0;white-space:pre-wrap;font:13px/1.5 Consolas,monospace;color:#c8d2dc}small.hint{color:var(--muted);display:block;margin-top:4px}
</style></head><body>
<header><b>ORVEX</b><small id="ver"></small></header>
<main>
<section><h2>Producto</h2><div class="row"><span>Nombre</span><b>ORVEX</b></div><div class="row"><span>Versión</span><span id="v2"></span></div><div class="row"><span>Perfil piloto</span><span class="pill ok">solo lectura por USB</span></div></section>
<section><h2>Inicio con Windows</h2><div class="row"><span>Al iniciar sesión (usuario estándar)</span><button id="startup"></button></div><small class="hint">Atajo en tu carpeta Inicio con la misma configuración. Sin servicio ni administrador.</small></section>
<section><h2>Conexión USB</h2><div class="row"><span>Tablet</span><span id="usb" class="pill"></span></div><div class="row"><span>Puerto del túnel</span><span id="port"></span></div><div class="row"><span></span><button id="reconnect">Reconectar</button></div><small class="hint" id="usbd"></small></section>
<section class="wide"><h2>Aprobaciones remotas de Claude Code</h2><div class="row"><span><b>1. Permitir responder desde la tablet</b><small class="hint">Cada tablet Wi-Fi necesita además el permiso «Aprobaciones».</small></span><button id="apR"></button></div><div class="row"><span><b>2. Ofrecer comandos de terminal</b><small class="hint">Solo órdenes que se ven enteras (una línea, sin secretos ni ficheros sensibles). No se comprueba qué hacen: quien tenga la tablet puede aprobarlas, igual que en el PC.</small></span><button id="apK"></button></div><div class="row"><span><b>3. Gancho de Claude Code</b><small class="hint">Estado: <span id="apCh"></span>. Añade una entrada a ~/.claude/settings.json (con copia de seguridad).</small></span><button id="apC"></button></div><div class="row" hidden><span>También por USB</span><button id="apU"></button></div><div class="row" id="apXrow" hidden><span>Gancho de Codex instalado por una versión anterior <small class="hint" id="apXh"></small></span><button id="apX"></button></div></section>
<section><h2>Deck por aplicación</h2><div class="row"><span>Botones de Photoshop, VS Code, navegador, Discord y juego</span><button id="deck"></button></div><small class="hint">La tablet solo envía qué botón se ha pulsado; el PC envía esa combinación de teclas, y la de una aplicación solo si está delante. Cada tablet Wi-Fi necesita el permiso «Deck». Para Discord, asigna en Ajustes › Atajos de teclado: silenciar Ctrl+Alt+Mayús+F9, ensordecer F10 y superposición F11.</small></section>
<section><h2>Identificación de agentes</h2><div class="row"><span>Nombre real del proyecto</span><button id="idP"></button></div><div class="row"><span>Título real de la conversación</span><button id="idT"></button></div><div class="row"><span>Directorio de trabajo abreviado</span><button id="idD"></button></div><small class="hint">Claude Code y Codex. Desactivado: alias genéricos («Project 1»). Nunca se envían conversaciones, comandos ni rutas absolutas; el directorio son solo las dos últimas carpetas. Las notificaciones usan los mismos datos.</small></section>
<section><h2>Controles multimedia</h2><div class="row"><span>Reproducción y volumen desde la tablet</span><button id="media"></button></div><small class="hint">Solo play/pausa, anterior/siguiente, volumen y silencio. Desactivados por defecto.</small></section>
<section><h2>PresentMon</h2><div class="row"><span>Telemetría de FPS</span><span id="pm" class="pill"></span></div><small class="hint">Solo se ejecuta mientras la página Juegos está abierta y hay un juego a pantalla completa.</small></section>
<section><h2>OBS · conexión</h2><div class="row"><span>Estado</span><span id="obs" class="pill"></span></div>
<div class="row"><span>Activado</span><button id="obsOn"></button></div><div class="row"><input id="obsUrl" placeholder="ws://127.0.0.1:4455"></div>
<div class="row"><input id="obsPw" type="password" autocomplete="off" placeholder="Contraseña (solo se guarda, nunca se muestra)"></div>
<div class="row"><span id="obsMsg" class="hint"></span><button id="obsSave">Guardar</button></div><small class="hint">ORVEX nunca inicia ni detiene emisiones o grabaciones. Escena y micrófonos se activan más abajo.</small></section>
<section class="wide" id="quick"><h2>Controles rápidos de la tablet</h2>
<div class="row"><span><b>OBS: escena y micrófonos</b><small class="hint">Cambiar la escena de programa y silenciar los micrófonos aprobados. Nunca inicia emisiones ni grabaciones.</small></span><button id="obsCtl"></button></div>
<div class="row"><span>Micrófonos aprobados (los lista OBS)</span><button id="micsRefresh">Leer de OBS</button></div>
<div id="mics" class="chips"></div><small class="hint" id="micsMsg"></small>
<hr>
<div class="row"><span><b>Lanzar aplicaciones aprobadas</b><small class="hint">La tablet solo envía el identificador de un acceso. La ruta y los argumentos no salen de este PC.</small></span><button id="launchOn"></button></div>
<div id="shortcuts"></div>
<div class="row"><span id="addChips" class="chips"></span><span><button id="addShortcut">Añadir acceso</button> <button id="saveShortcuts">Guardar accesos</button></span></div><small class="hint" id="scMsg"></small>
<hr>
<div class="row"><span><b>Acciones rápidas de Inicio</b><small class="hint">Qué se muestra en la pantalla de Inicio (solo si está disponible y activado arriba).</small></span></div>
<div class="row"><span>Escenas de OBS</span><button id="hqScenes"></button></div>
<div class="row"><span>Silencio de micrófonos de OBS</span><button id="hqMics"></button></div>
<div class="row"><span>Silencio del volumen general</span><button id="hqMaster"></button></div>
</section>
<section class="wide" id="wireless"><h2>Conexión inalámbrica (Wi-Fi)</h2>
<div class="row"><span><b>Permitir la tablet por la red doméstica</b><small class="hint">Desactivada por defecto. Usa un puerto propio con TLS y credenciales por dispositivo; la administración local nunca se expone. El USB sigue funcionando igual.</small></span><button id="wEnable"></button></div>
<div class="row"><span>Estado</span><span><span id="wState" class="pill"></span> <button id="wRestart" hidden>Reiniciar agente</button></span></div>
<div class="row"><span>Adaptadores permitidos<small class="hint">Elige solo la red de casa. No se usa ningún otro.</small></span></div><div id="wAdapters" class="chips"></div>
<div class="row"><span>Firewall de Windows<small class="hint" id="wFwHint"></small></span><span id="wFw" class="pill"></span></div>
<div class="row"><span>Transporte preferido (consejo a la tablet)</span><select id="wPref"><option value="auto">Automático</option><option value="wifi">Wi-Fi preferido</option><option value="usb">USB preferido</option></select></div>
<hr><div class="row"><span><b>Emparejar una tablet</b><small class="hint">El enlace incluye la huella del certificado de este PC: verifica que el código de comprobación coincide en la tablet. Caduca a los 3 minutos y sirve una sola vez.</small></span><button id="wPair">Iniciar emparejamiento</button></div>
<div id="wPairBox" hidden><div class="row"><img id="wQr" alt="QR de emparejamiento" width="180" height="180" style="background:#fff;border-radius:8px"><span style="flex:1"><small class="hint">Código de comprobación: <b id="wCheck"></b> · caduca en <b id="wLeft"></b></small><input id="wLink" readonly></span></div></div>
<div id="wPending" hidden class="row"><span><b id="wPendText"></b><small class="hint">Permisos de escritura para este dispositivo (la lectura de telemetría siempre está permitida):</small>
<label><input type="checkbox" id="pMedia" autocomplete="off"> Multimedia</label> <label><input type="checkbox" id="pObs" autocomplete="off"> OBS</label> <label><input type="checkbox" id="pQuick" autocomplete="off"> Accesos rápidos</label> <label><input type="checkbox" id="pAppr" autocomplete="off"> Aprobaciones</label> <label><input type="checkbox" id="pDeck" autocomplete="off"> Deck</label></span><span><button id="wApprove" class="on">Aprobar</button> <button id="wReject">Rechazar</button></span></div>
<hr><div class="row"><span><b>Dispositivos de confianza</b></span></div><div id="wDevices"></div>
<pre id="wDiag"></pre></section>
<section class="wide" id="diagnostics"><h2>Diagnóstico</h2><pre id="diag">…</pre><div class="row"><span></span><button id="refresh">Actualizar</button></div></section>
</main>
<script>
const $=id=>document.getElementById(id);let load;
async function j(path,body){const r=await fetch(path,body?{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body)}:{});return r.ok?r.json():Promise.reject(await r.text())}
function tog(b,on){b.textContent=on?'Activado':'Desactivado';b.classList.toggle('on',on)}
let S;
load=async function(){S=await j('/api/orvex/status');
 $('ver').textContent='v'+S.version;$('v2').textContent=S.version;tog($('startup'),S.startup.enabled);tog($('media'),S.media.controls);tog($('apR'),S.approvals.remote);tog($('apK'),S.approvals.commands);tog($('apU'),S.approvals.usb);tog($('deck'),S.deck.enabled);$('apXrow').hidden=!S.approvals.codexHook;$('apC').textContent=S.approvals.claudeHook?'Quitar':'Instalar';$('apX').textContent=S.approvals.codexHook?'Quitar':'Instalar';$('apCh').textContent=S.approvals.claudeHook?'instalado':'no instalado';$('apXh').textContent=S.approvals.codexHook?'instalado':'no instalado';tog($('idP'),S.identity.projects);tog($('idT'),S.identity.titles);tog($('idD'),S.identity.dirs);tog($('obsOn'),S.obs.enabled);
 const u=$('usb');u.textContent=S.usb.connected?'Conectada':'Sin conexión';u.className='pill '+(S.usb.connected?'ok':'warn');
 $('port').textContent=S.usb.tunnelPort+(S.usb.stablePort?' (estable)':'');$('usbd').textContent=S.usb.detail||'';
 const p=$('pm');p.textContent=S.presentMon.installed?'Instalado':'No instalado';p.className='pill '+(S.presentMon.installed?'ok':'warn');
 const o=$('obs');o.textContent={connected:'Conectado',auth:'Pide contraseña',disconnected:'No disponible',disabled:'Desactivado'}[S.obs.state];o.className='pill '+({connected:'ok',auth:'warn',disconnected:'warn',disabled:''}[S.obs.state]);
 if(document.activeElement!==$('obsUrl'))$('obsUrl').value=S.obs.url||'';
 $('obsPw').placeholder=S.obs.passwordSet?'Contraseña guardada (escribe otra para cambiarla)':'Contraseña (solo se guarda, nunca se muestra)';
 $('diag').textContent=await (await fetch('/api/orvex/diagnostics')).text();}
$('startup').onclick=async()=>{try{await j('/api/orvex/startup',{enabled:!S.startup.enabled})}catch(e){alert(e)}load()};
$('deck').onclick=async()=>{await j('/api/orvex/deck',{enabled:!S.deck.enabled});load()};
$('apK').onclick=async()=>{if(S.approvals.commands||confirm('La tablet podrá aprobar comandos que se ejecutan en este PC. ¿Continuar?')){await j('/api/orvex/approvals',{field:'commands',enabled:!S.approvals.commands});load()}};
$('apR').onclick=async()=>{await j('/api/orvex/approvals',{field:'remote',enabled:!S.approvals.remote});load()};$('apU').onclick=async()=>{await j('/api/orvex/approvals',{field:'usb',enabled:!S.approvals.usb});load()};
$('apC').onclick=async()=>{if(confirm(S.approvals.claudeHook?'Se quitará el gancho de Claude Code de su configuración.':'Se añadirá el gancho de aprobaciones a ~/.claude/settings.json. ¿Continuar?')){const r=await fetch('/api/orvex/hooks',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({product:'claude',install:!S.approvals.claudeHook})});if(!r.ok)alert((await r.json()).error);load()}};
$('apX').onclick=async()=>{if(confirm(S.approvals.codexHook?'Se quitará el gancho de Codex.':'Se creará/actualizará ~/.codex/hooks.json. ¿Continuar?')){const r=await fetch('/api/orvex/hooks',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({product:'codex',install:!S.approvals.codexHook})});if(!r.ok)alert((await r.json()).error);load()}};
$('idP').onclick=async()=>{await j('/api/orvex/identity',{field:'projects',enabled:!S.identity.projects});load()};$('idT').onclick=async()=>{await j('/api/orvex/identity',{field:'titles',enabled:!S.identity.titles});load()};$('idD').onclick=async()=>{await j('/api/orvex/identity',{field:'dirs',enabled:!S.identity.dirs});load()};
$('media').onclick=async()=>{await j('/api/orvex/media-controls',{enabled:!S.media.controls});load()};
$('obsOn').onclick=async()=>{await j('/api/orvex/obs',{enabled:!S.obs.enabled});load()};
$('reconnect').onclick=async()=>{await j('/api/orvex/reconnect',{});setTimeout(load,1500)};
$('obsSave').onclick=async()=>{const b={url:$('obsUrl').value};if($('obsPw').value)b.password=$('obsPw').value;
 try{await j('/api/orvex/obs',b);$('obsPw').value='';$('obsMsg').textContent='Guardado'}catch(e){$('obsMsg').textContent='No válido: obs-websocket solo en este PC (ws://127.0.0.1)'}load()};
$('refresh').onclick=()=>load();
// ---- quick controls ----
let rows=[],dirty=false,micChoices=null;
$('obsCtl').onclick=async()=>{await j('/api/orvex/obs-controls',{enabled:!S.quick.obsControls});load()};
$('launchOn').onclick=async()=>{await j('/api/orvex/quick-launch',{enabled:!S.quick.quickLaunch});load()};
for(const [id,k] of [['hqScenes','scenes'],['hqMics','mics'],['hqMaster','masterMute']])$(id).onclick=async()=>{await j('/api/orvex/home-quick',{[k]:!S.quick.home[k]});load()};
function drawMics(){const list=micChoices||S.quick.obsMics.map(n=>({name:n}));const box=$('mics');box.replaceChildren();
 for(const m of list){const l=document.createElement('label'),c=document.createElement('input');c.type='checkbox';c.checked=S.quick.obsMics.includes(m.name);
  c.onchange=async()=>{const set=new Set(S.quick.obsMics);c.checked?set.add(m.name):set.delete(m.name);
   try{await j('/api/orvex/obs-mics',{mics:[...set]});$('micsMsg').textContent=''}catch(e){c.checked=!c.checked;try{$('micsMsg').textContent=JSON.parse(e).error}catch(_){$('micsMsg').textContent='No válido'}}await load()};
  l.append(c,document.createTextNode(m.name));box.append(l)}
 if(!list.length)$('micsMsg').textContent='Sin micrófonos aprobados. Abre OBS y pulsa «Leer de OBS».'}
$('micsRefresh').onclick=async()=>{const r=await j('/api/orvex/obs-inputs');if(!r.connected){$('micsMsg').textContent='OBS no está conectado.';return}
 const names=new Set([...r.inputs.map(i=>i.name),...S.quick.obsMics]);micChoices=[...names].map(name=>({name}));$('micsMsg').textContent='';drawMics()};
function field(v,ph,cls){const i=document.createElement('input');i.value=v||'';i.placeholder=ph;if(cls)i.className=cls;i.oninput=()=>dirty=true;return i}
function drawRows(){const box=$('shortcuts');box.replaceChildren();
 rows.forEach((r,ix)=>{const d=document.createElement('div');d.className='sc'+(r.problem&&r.enabled?' bad':'');
  r.el={name:field(r.name,'Nombre'),path:field(r.path,'Ruta completa del .exe','p'),args:field(r.arguments,'Argumentos')};
  const en=document.createElement('button'),hm=document.createElement('button'),up=document.createElement('button'),dn=document.createElement('button'),rm=document.createElement('button');
  const tg=(b,v,a,z)=>{b.textContent=v?a:z;b.classList.toggle('on',!!v)};
  tg(en,r.enabled,'Activo','Inactivo');tg(hm,r.home,'En Inicio','No en Inicio');up.textContent='↑';dn.textContent='↓';rm.textContent='✕';
  en.onclick=()=>{sync();r.enabled=!r.enabled;dirty=true;drawRows()};hm.onclick=()=>{sync();r.home=!r.home;dirty=true;drawRows()};
  up.onclick=()=>{sync();if(ix>0){[rows[ix-1],rows[ix]]=[rows[ix],rows[ix-1]];dirty=true;drawRows()}};dn.onclick=()=>{sync();if(ix<rows.length-1){[rows[ix+1],rows[ix]]=[rows[ix],rows[ix+1]];dirty=true;drawRows()}};
  rm.onclick=()=>{sync();rows.splice(ix,1);dirty=true;drawRows()};
  const act=document.createElement('span');act.append(en,' ',hm);const mv=document.createElement('span');mv.append(up,dn,rm);
  const grid=document.createElement('div');grid.style.cssText='grid-column:1/-1;display:grid;grid-template-columns:1fr;gap:6px';
  d.append(r.el.name,r.el.path,r.el.args,act,mv);d.style.gridTemplateColumns='140px 1fr 150px auto auto';box.append(d)});}
function sync(){for(const r of rows){r.name=r.el.name.value;r.path=r.el.path.value;r.arguments=r.el.args.value}}
$('addShortcut').onclick=()=>{sync();if(rows.length>=12)return;rows.push({name:'',path:'',arguments:'',enabled:true,home:true});dirty=true;drawRows()};
$('saveShortcuts').onclick=async()=>{sync();try{await j('/api/orvex/shortcuts',{shortcuts:rows.map((r,i)=>({id:r.id,name:r.name,path:r.path,arguments:r.arguments||null,enabled:r.enabled,home:r.home,order:i}))});dirty=false;$('scMsg').textContent='Guardado'}
 catch(e){let m='No válido';try{m=JSON.parse(e).error}catch(_){}$('scMsg').textContent=m}load()};
function drawQuick(){const q=S.quick;tog($('obsCtl'),q.obsControls);tog($('launchOn'),q.quickLaunch);tog($('hqScenes'),q.home.scenes);tog($('hqMics'),q.home.mics);tog($('hqMaster'),q.home.masterMute);
 drawMics();
 if(!dirty){rows=q.shortcuts.map(x=>({...x}));drawRows()}
 const chips=$('addChips');chips.replaceChildren();for(const s of q.suggestions){if(rows.some(r=>r.path.toLowerCase()===s.path.toLowerCase()))continue;const b=document.createElement('button');b.textContent='+ '+s.name;b.onclick=()=>{sync();if(rows.length<12){rows.push({name:s.name,path:s.path,arguments:'',enabled:true,home:true});dirty=true;drawRows()}};chips.append(b)}}
const load0=load;load=async()=>{await load0();drawQuick()};
load();setInterval(()=>{if(!dirty&&!document.activeElement?.matches?.('input'))load()},5000);

// ---- wireless (Phase 11) ----
let W,pendKey='';
const ago=t=>{const s=Math.max(0,Math.round((Date.now()-t)/1000));return s<60?'hace '+s+' s':s<3600?'hace '+Math.round(s/60)+' min':'hace '+Math.round(s/3600)+' h'};
async function wload(){try{W=await j('/api/orvex/wireless')}catch(e){return}
 tog($('wEnable'),W.enabled);
 const st=$('wState');st.textContent=!W.enabled?'Desactivada':W.noAdapter?'Elige un adaptador':W.listening?'Escuchando (puerto '+W.activePort+')':'Pendiente de reinicio';st.className='pill '+(W.listening&&W.enabled?'ok':'warn');
 $('wRestart').hidden=!W.restartNeeded;
 const box=$('wAdapters');if(!box.contains(document.activeElement)){box.replaceChildren();
  for(const a of W.adapters){const l=document.createElement('label'),c=document.createElement('input');c.type='checkbox';c.checked=a.selected;
   c.onchange=async()=>{const ids=[...box.querySelectorAll('input')].filter(x=>x.checked).map(x=>x.dataset.id);try{await j('/api/orvex/wireless/interfaces',{ids})}catch(e){}wload()};c.dataset.id=a.id;
   l.append(c,document.createTextNode(a.name+' ('+a.addresses.join(', ')+')'+(a.suggested?'':' · no recomendado')));box.append(l)}
  if(!W.adapters.length)box.textContent='No hay adaptadores con dirección de red doméstica.'}
 const fw=$('wFw');fw.textContent=W.firewall.found===null?'Desconocido':W.firewall.found?'Regla presente':'Sin regla';fw.className='pill '+(W.firewall.found?'ok':'warn');
 $('wFwHint').textContent='Regla «'+W.firewall.rule+'»: solo ORVEX, solo el puerto '+W.port+', solo perfil Privado y subred local. Se crea con tools\\orvex-wireless-firewall.ps1 (administrador, con tu permiso).';
 if(document.activeElement!==$('wPref'))$('wPref').value=W.preferred;
 const p=W.pairing;$('wPair').textContent=p.active?'Cancelar emparejamiento':'Iniciar emparejamiento';$('wPairBox').hidden=!p.active;
 if(p.active){$('wQr').src='data:image/svg+xml;utf8,'+encodeURIComponent(p.qr||'');$('wLink').value=p.link||'';$('wCheck').textContent=W.check||'';$('wLeft').textContent=Math.max(0,Math.round((p.expiresAt-Date.now())/1000))+' s'}
 const pk=p.pending?[p.pending.since,p.pending.remote,p.pending.model].join('|'):'';if(pk!==pendKey){pendKey=pk;for(const i of ['pMedia','pObs','pQuick','pAppr','pDeck'])$(i).checked=false}
 $('wPending').hidden=!p.pending;if(p.pending)$('wPendText').textContent='«'+p.pending.model+'» ('+p.pending.remote+') solicita emparejarse';
 const d=$('wDevices');d.replaceChildren();
 if(!W.devices.length)d.textContent='Ninguna tablet emparejada.';
 for(const x of W.devices){const r=document.createElement('div');r.className='row';const n=document.createElement('span');n.textContent=x.name+' · última conexión '+ago(x.lastSeen);
  const cb=document.createElement('span');
  const ch={};for(const k of ['media','obs','quick','approvals','deck']){const l=document.createElement('label'),c=document.createElement('input');c.type='checkbox';c.checked=x.perms.includes(k);ch[k]=c;
   c.onchange=async()=>{await j('/api/orvex/wireless/devices/perms',{id:x.id,media:ch.media.checked,obs:ch.obs.checked,quick:ch.quick.checked,approvals:ch.approvals.checked,deck:ch.deck.checked});wload()};
   l.append(c,document.createTextNode({media:' Multimedia',obs:' OBS',quick:' Accesos',approvals:' Aprobaciones',deck:' Deck'}[k]+' '));cb.append(l)}
  const rv=document.createElement('button');rv.textContent='Revocar';rv.onclick=async()=>{if(confirm('¿Revocar «'+x.name+'»? Su conexión se cierra al instante.')){await j('/api/orvex/wireless/devices/revoke',{id:x.id});wload()}};
  r.append(n,cb,rv);d.append(r)}
 try{$('wDiag').textContent=await (await fetch('/api/orvex/wireless/diagnostics')).text()}catch(e){}}
$('wEnable').onclick=async()=>{try{await j('/api/orvex/wireless/enable',{enabled:!W.enabled})}catch(e){let m='No válido';try{m=JSON.parse(e).error}catch(_){}alert(m)}wload()};
$('wRestart').onclick=async()=>{if(confirm('Se reiniciará el agente (la tablet se reconectará sola).')){await fetch('/api/restart',{method:'POST'});setTimeout(wload,4000)}};
$('wPref').onchange=async()=>{await j('/api/orvex/wireless/preferred',{value:$('wPref').value})};
$('wPair').onclick=async()=>{try{await j('/api/orvex/wireless/pairing/'+(W.pairing.active?'cancel':'start'),{})}catch(e){let m='No válido';try{m=JSON.parse(e).error}catch(_){}alert(m)}wload()};
$('wApprove').onclick=async()=>{await j('/api/orvex/wireless/pairing/decision',{approve:true,media:$('pMedia').checked,obs:$('pObs').checked,quick:$('pQuick').checked,approvals:$('pAppr').checked,deck:$('pDeck').checked});wload()};
$('wReject').onclick=async()=>{await j('/api/orvex/wireless/pairing/decision',{approve:false});wload()};
wload();setInterval(wload,2000);
</script></body></html>
""";
    }
}
