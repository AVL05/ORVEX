using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Resources;
using System.Windows.Forms;

namespace ORVEX.Agent;

/// <summary>System tray icon: status, settings, logs, start with Windows, quit.</summary>
public sealed class Tray : IHostedService
{
    private readonly string SettingsUrl;

    private readonly IHostApplicationLifetime _life;
    private readonly AdbReverse _adb;
    private readonly ConfigStore _config;
    private static readonly ResourceManager Strings = new("ORVEX.Agent.TrayStrings", typeof(Tray).Assembly);
    private Thread? _thread;
    private ApplicationContext? _ctx;
    private Control? _invoker;
    private NotifyIcon? _icon;

    public Tray(IHostApplicationLifetime life, AdbReverse adb, AgentEndpoint endpoint, ConfigStore config)
    {
        SettingsUrl = endpoint.SettingsUrl;
        _life = life;
        _adb = adb;
        _config = config;
    }

    public Task StartAsync(CancellationToken ct)
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "tray" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct)
    {
        try { _invoker?.BeginInvoke(() => { if (_icon != null) _icon.Visible = false; _ctx?.ExitThread(); }); } catch { }
        return Task.CompletedTask;
    }

    private CultureInfo UiCulture() => Culture(_config);

    private static CultureInfo Culture(ConfigStore config) => config.Get().Display.Language switch
    {
        "auto" => CultureInfo.CurrentUICulture,
        "zh" => CultureInfo.GetCultureInfo("zh-Hans"),
        var language => CultureInfo.GetCultureInfo(language),
    };

    /// <summary>Says why the agent stops before it starts (#710): its port is taken, by <paramref name="program"/> when known, or reserved.</summary>
    public static void ShowPortProblem(ConfigStore config, int port, string? program, bool reserved)
    {
        var culture = Culture(config);
        var text = program is not null ? string.Format(culture, Text("portTaken", culture), port, program)
            : string.Format(culture, Text(reserved ? "portReserved" : "portTakenUnknown", culture), port);
        var options = culture.TextInfo.IsRightToLeft ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : 0;
        Application.EnableVisualStyles();
        MessageBox.Show(text, "ORVEX", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, options);
    }

    /// <summary>Says why the agent stops before it has read any configuration: an earlier install is in the way (LegacyMigration).</summary>
    public static void ShowStartProblem(string text)
    {
        Application.EnableVisualStyles();
        MessageBox.Show(text, "ORVEX", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private static string Text(string key, CultureInfo culture) =>
        Strings.GetString(key, culture) ?? throw new MissingManifestResourceException(key);

    // USB or Wi-Fi, like the settings badge (#1161)
    private string? Via() => ApprovalStore.LinkVia(_adb.Connected);

    private string Tooltip(CultureInfo culture) =>
        Text(Via() is null ? "tooltipWaiting" : "tooltipConnected", culture);

    private string Status(CultureInfo culture) => Via() switch
    {
        null => Text("disconnected", culture),
        "USB" => string.Format(culture, Text("connected", culture), _adb.Devices),
        var via => string.Format(culture, Text("connected", culture), via),
    };

    private void Run()
    {
        Application.EnableVisualStyles();
        // Invisible control used to marshal calls onto this UI thread (its handle is created here).
        var host = new Control();
        _ = host.Handle;
        _invoker = host;
        _ctx = new ApplicationContext();

        using var iconStream = AppPaths.Resource("orvex.ico");
        var status = new ToolStripMenuItem { Enabled = false };
        var autostart = new ToolStripMenuItem();
        autostart.Click += (_, _) => { ToggleAutostart(UiCulture()); autostart.Checked = File.Exists(AppPaths.StartupShortcut); };

        if (PilotProfile.Active) { RunJarvis(host); return; }
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem($"ORVEX {AppPaths.Version}") { Enabled = false });
        menu.Items.Add(status);
        menu.Items.Add(new ToolStripSeparator());
        var settings = new ToolStripMenuItem("", null, (_, _) => OpenUrl(SettingsUrl)) { Font = new Font(menu.Font, FontStyle.Bold) };
        menu.Items.Add(settings);
        // cancelled while Windows is ending the session (no adb is started then, for at most a minute): nothing to show
        var openPanel = menu.Items.Add("", null, async (_, _) => { try { await _adb.OpenPanelAsync(); } catch (OperationCanceledException) { } });
        menu.Items.Add(new ToolStripSeparator());
        var editConfig = menu.Items.Add("", null, (_, _) => Open("notepad.exe", AppPaths.ConfigPath));
        var openLog = menu.Items.Add("", null, (_, _) => Open("notepad.exe", AppPaths.LogPath));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(autostart);
        menu.Items.Add(new ToolStripSeparator());
        var quit = menu.Items.Add("", null, (_, _) => _life.StopApplication());
        menu.Opening += (_, _) =>
        {
            var culture = UiCulture();
            menu.RightToLeft = culture.TextInfo.IsRightToLeft ? RightToLeft.Yes : RightToLeft.No;
            settings.Text = Text("settings", culture);
            openPanel.Text = Text("openPanel", culture);
            editConfig.Text = Text("editConfig", culture);
            openLog.Text = Text("openLog", culture);
            autostart.Text = Text("autostart", culture);
            quit.Text = Text("quit", culture);
            status.Text = Status(culture);
            _icon!.Text = Tooltip(culture);
            autostart.Checked = File.Exists(AppPaths.StartupShortcut);
        };

        _icon = new NotifyIcon
        {
            Icon = iconStream is null ? SystemIcons.Application : new Icon(iconStream, 32, 32),
            Text = Tooltip(UiCulture()),
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => OpenUrl(SettingsUrl);
        _adb.StateChanged += () =>
        {
            try { host.BeginInvoke(() => _icon.Text = Tooltip(UiCulture())); } catch { }
        };
        // a Wi-Fi phone coming or going raises no adb event: look again every few seconds (#1161)
        using var linkTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        linkTimer.Tick += (_, _) =>
        {
            var text = Tooltip(UiCulture());
            if (_icon.Text != text) _icon.Text = text;
        };
        linkTimer.Start();

        Application.Run(_ctx);
        _icon.Visible = false;
        _icon.Dispose();
    }

    // ---- the pilot's ORVEX menu: what a person needs day to day, nothing the tablet can reach ----

    private static bool Spanish(CultureInfo c) => c.TwoLetterISOLanguageName == "es";

    private string JarvisTablet(CultureInfo c) => Via() is null
        ? (Spanish(c) ? "Tablet: sin conexión" : "Tablet: not connected")
        : (Spanish(c) ? "Tablet: conectada por USB" : "Tablet: connected over USB");

    /// <summary>A small teal ring with an O, drawn once: the fallback identity without shipping another icon file.</summary>
    private static Icon JarvisIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            using var back = new SolidBrush(Color.FromArgb(10, 13, 17));
            using var ring = new Pen(Color.FromArgb(45, 212, 191), 3f);
            g.FillEllipse(back, 1, 1, 29, 29); g.DrawEllipse(ring, 2, 2, 27, 27);
            using var font = new Font("Segoe UI", 14f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var text = new SolidBrush(Color.FromArgb(240, 253, 250));
            var size = g.MeasureString("O", font);
            g.DrawString("O", font, text, (32 - size.Width) / 2f + 0.5f, (32 - size.Height) / 2f);
        }
        var handle = bmp.GetHicon();
        try { return (Icon)Icon.FromHandle(handle).Clone(); } finally { DestroyIcon(handle); }
    }

    /// <summary>The approved ORVEX tray icon for the connection state (dark-taskbar set); the drawn fallback if the resource is missing.</summary>
    private static Icon? _onIcon, _offIcon;
    private static Icon StateIcon(bool connected)
    {
        if ((connected ? _onIcon : _offIcon) is { } cached) return cached;
        Icon? icon = null;
        try
        {
            using var s = AppPaths.Resource(connected ? "orvex-tray-connected.ico" : "orvex-tray-disconnected.ico");
            if (s is not null) icon = new Icon(s, 16, 16);
        }
        catch { }
        icon ??= JarvisIcon();
        if (connected) _onIcon = icon; else _offIcon = icon;
        return icon;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);

    private void RunJarvis(Control host)
    {
        var jarvisUrl = SettingsUrl.TrimEnd('/') + "/jarvis";
        var title = new ToolStripMenuItem($"ORVEX {AppPaths.Version}") { Enabled = false, Font = new Font(SystemFonts.MenuFont!, FontStyle.Bold) };
        var agent = new ToolStripMenuItem { Enabled = false };
        var tablet = new ToolStripMenuItem { Enabled = false };
        var open = new ToolStripMenuItem("", null, (_, _) => OpenUrl(jarvisUrl)) { Font = new Font(SystemFonts.MenuFont!, FontStyle.Bold) };
        var reconnect = new ToolStripMenuItem("", null, (_, _) => _adb.Nudge());
        var diag = new ToolStripMenuItem("", null, (_, _) => OpenUrl(jarvisUrl + "#diagnostics"));
        var wireless = new ToolStripMenuItem("", null, (_, _) => OpenUrl(jarvisUrl + "#wireless"));
        var help = new ToolStripMenuItem("", null, (_, _) => UsbHelp());
        var editConfig = new ToolStripMenuItem("", null, (_, _) => Open("notepad.exe", AppPaths.ConfigPath));
        var openLog = new ToolStripMenuItem("", null, (_, _) => Open("notepad.exe", AppPaths.LogPath));
        var autostart = new ToolStripMenuItem();
        autostart.Click += (_, _) => { ToggleAutostart(UiCulture()); autostart.Checked = Autostart.IsEnabled; };
        var quit = new ToolStripMenuItem("", null, (_, _) => _life.StopApplication());
        var menu = new ContextMenuStrip();
        menu.Items.AddRange([title, agent, tablet, new ToolStripSeparator(), open, reconnect, wireless, diag, help, new ToolStripSeparator(),
            editConfig, openLog, new ToolStripSeparator(), autostart, new ToolStripSeparator(), quit]);
        void Texts()
        {
            var c = UiCulture(); var es = Spanish(c);
            agent.Text = es ? "Agente: en marcha" : "Agent: running";
            tablet.Text = JarvisTablet(c);
            open.Text = es ? "Abrir configuración de ORVEX" : "Open ORVEX settings";
            reconnect.Text = es ? "Reconectar la tablet" : "Reconnect the tablet";
            wireless.Text = es ? "Conexión inalámbrica y dispositivos…" : "Wireless connection and devices…";
            diag.Text = es ? "Diagnóstico" : "Diagnostics";
            help.Text = es ? "Ayuda: conexión USB atascada…" : "Help: stuck USB connection…";
            editConfig.Text = es ? "Editar config.json" : "Edit config.json";
            openLog.Text = es ? "Abrir el registro" : "Open the log";
            autostart.Text = es ? "Iniciar con Windows" : "Start with Windows";
            quit.Text = es ? "Salir de ORVEX" : "Quit ORVEX";
            autostart.Checked = Autostart.IsEnabled;
            if (_icon is not null) _icon.Icon = StateIcon(Via() is not null);
            if (_icon is not null) _icon.Text = (es ? "ORVEX · " : "ORVEX · ") + (Via() is null ? (es ? "esperando la tablet" : "waiting for the tablet") : (es ? "tablet conectada" : "tablet connected"));
        }
        menu.Opening += (_, _) => Texts();
        _icon = new NotifyIcon { Icon = StateIcon(false), ContextMenuStrip = menu, Visible = true };
        Texts();
        _icon.DoubleClick += (_, _) => OpenUrl(jarvisUrl);
        _adb.StateChanged += () => { try { host.BeginInvoke(Texts); } catch { } };
        using var tick = new System.Windows.Forms.Timer { Interval = 5000 };
        tick.Tick += (_, _) => Texts();
        tick.Start();
        Application.Run(_ctx!); // Run() creates it before calling this
        _icon.Visible = false;
        _icon.Dispose();
    }

    /// <summary>What to do when the tablet's tcp:8765 rule points at a port this agent does not listen on. Nothing here deletes anything.</summary>
    private void UsbHelp()
    {
        var c = UiCulture();
        var text = Spanish(c)
            ? "ORVEX nunca borra reglas de la tablet por su cuenta.\n\nCon el puerto USB estable, una regla de un reinicio anterior se reutiliza sola. Si otro programa ocupaba ese puerto, ORVEX eligió otro y la regla vieja queda sin uso: la tablet muestra «sin conexión».\n\nSolución guiada (solo si estás seguro de que no hay otra herramienta usando ADB):\n1. Cierra ORVEX desde este menú.\n2. Abre /jarvis#diagnostics y anota el id de la tablet.\n3. Ejecuta: adb -t <id> reverse --list  (debe mostrar tcp:8765 tcp:<puerto viejo>).\n4. Ejecuta: adb -t <id> reverse --remove tcp:8765  (nunca --remove-all ni kill-server).\n5. Abre ORVEX de nuevo.\n\nMás detalle en docs/custom/OPERATIONS.md."
            : "ORVEX never deletes tablet rules on its own.\n\nWith the stable USB port a rule from an earlier run is reused automatically. If another program held that port, ORVEX chose a new one and the old rule is unused: the tablet shows 'offline'.\n\nGuided fix (only when nothing else is using ADB):\n1. Quit ORVEX from this menu.\n2. Open /jarvis#diagnostics and note the tablet id.\n3. Run: adb -t <id> reverse --list  (it must show tcp:8765 tcp:<old port>).\n4. Run: adb -t <id> reverse --remove tcp:8765  (never --remove-all or kill-server).\n5. Start ORVEX again.\n\nSee docs/custom/OPERATIONS.md.";
        MessageBox.Show(text, "ORVEX", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private static void Open(string app, string path)
    {
        try { Process.Start(new ProcessStartInfo(app, $"\"{path}\"") { UseShellExecute = true }); } catch { }
    }

    /// <summary>Adds/removes a Startup-folder shortcut (only when the user clicks the menu item).</summary>
    private static void ToggleAutostart(CultureInfo culture)
    {
        if (Autostart.Set(!Autostart.IsEnabled) is not { } error) return;
        var options = culture.TextInfo.IsRightToLeft ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : 0;
        MessageBox.Show(string.Format(culture, Text("autostartError", culture), error), "ORVEX",
            MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, options);
    }
}

/// <summary>Windows has the tray icon above; the macOS menu bar icon lives in Unix/Tray.cs and Unix/MacMenuBar.cs.</summary>
public static class MenuBarHost
{
    public static bool TryRun(WebApplication app, string[] args, AgentEndpoint endpoint, string configDir) => false;
}
