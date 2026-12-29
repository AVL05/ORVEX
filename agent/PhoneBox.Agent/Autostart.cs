namespace PhoneBox.Agent;

/// <summary>
/// Optional start after the user signs in to Windows: a shortcut in the user's own Startup folder (no administrator, no service,
/// no registry machine key). The shortcut carries the same <c>--config</c> this process runs with, so a pilot started at login
/// uses the pilot configuration, and the single-instance mutex keeps a second copy from starting. Only the user turns it on.
/// </summary>
internal static class Autostart
{
    public static bool IsEnabled => File.Exists(AppPaths.StartupShortcut);

    /// <summary>The command-line arguments the shortcut passes: only <c>--config &lt;file&gt;</c> is carried over.</summary>
    internal static string ShortcutArguments(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count - 1; i++)
            if (args[i] == "--config" && args[i + 1].Length > 0 && args[i + 1].IndexOfAny(['"', '\r', '\n']) < 0)
                return $"--config \"{Path.GetFullPath(args[i + 1])}\"";
        return "";
    }

    /// <summary>Turns it on or off; null on success, else the reason.</summary>
    public static string? Set(bool enabled)
    {
        if (!OperatingSystem.IsWindows()) return "Start at sign-in is only available on Windows";
        try
        {
            if (!enabled) { if (File.Exists(AppPaths.StartupShortcut)) File.Delete(AppPaths.StartupShortcut); return null; }
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return "The agent's own path is unknown";
            var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is not available");
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic lnk = shell.CreateShortcut(AppPaths.StartupShortcut);
            lnk.TargetPath = exe;
            lnk.Arguments = ShortcutArguments(Environment.GetCommandLineArgs().Skip(1).ToList());
            lnk.WorkingDirectory = Path.GetDirectoryName(exe);
            lnk.WindowStyle = 7; // minimized: nothing flashes at login
            lnk.Description = PilotProfile.Active ? "JARVIS agent" : "PhoneBox agent";
            lnk.Save();
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }
}
