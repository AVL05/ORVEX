using System.Security.Cryptography;
using System.Text;

namespace ORVEX.Agent;

/// <summary>
/// The one place that knows the names ORVEX had before (docs/custom/IDENTITY.md): it carries the settings and keys of an
/// earlier install into <c>%APPDATA%\ORVEX</c>, once. It copies a fixed list of data files, flushes and verifies each, and renames
/// the folder into place; the originals are never changed or deleted, a configuration that already exists is never touched, and
/// anything it cannot copy whole stops it. A marker outside the settings folder records that it happened, so that emptying that
/// folder never brings old keys back. Wi-Fi tablets are not carried over: the app has a new identity and pairs again, and the
/// previous one must not keep an access nobody granted here. No program is copied. Windows only: no other platform had a
/// distributed ORVEX.
/// </summary>
internal static class LegacyMigration
{
    /// <summary>Held by an agent of the previous name while it runs.</summary>
    internal const string LegacyMutexName = @"Local\PhoneBox.Agent";

    internal enum Outcome { NothingToDo, Migrated, Blocked }

    internal sealed record Report(Outcome Outcome, string Message, IReadOnlyList<string> Files);

    /// <summary>The previous locations, in order of preference: the pilot's folder (binaries and settings together), then the older one.</summary>
    internal sealed record Locations(string PilotDir, string SettingsDir)
    {
        public static Locations Current() => new(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhoneBoxPilot"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhoneBox"));
    }

    // what the agent keeps beside its configuration: anything else in those folders is a program, a log, transient state
    // (usb-handoff.json) or not ours
    private static readonly string[] DataFiles =
    [
        "config.json", "config.json.bak", "config.json.spotify.json", "usb-port.txt", "lan-cert.pfx", "wireless-cert.pfx",
        "wireless.json", "approvals-audit.jsonl",
        "approvals-audit.jsonl.1", "data.json", "discord-token.json", "github-stars.json", "standby-originals.json",
        "equalizer.json", "equalizer.conf", "claude-hook-wsl.json", "cursor-hook-wsl.json",
        "wallpaper.jpg", "wallpaper.png", "wallpaper.webp",
    ];
    private static readonly string[] DataFolders = ["icons", "sounds", "page-pictures"];

    private static Report Nothing => new(Outcome.NothingToDo, "", []);
    private static Report Stop(string why) => new(Outcome.Blocked, why, []);

    /// <summary>
    /// Whether a held lock of the previous agent stops this one. On another port the ordinary ORVEX instance may be the one
    /// holding it, which is no previous agent.
    /// </summary>
    internal static bool Blocks(bool lockIsOurs, int port, string ordinaryInstance)
    {
        if (lockIsOurs) return false;
        if (port == 8765 || !Mutex.TryOpenExisting(ordinaryInstance, out var sibling)) return true;
        sibling.Dispose();
        return false;
    }

    /// <summary>Takes a named mutex and says whether it is ours; the previous owner may still be on its way out.</summary>
    internal static (Mutex Mutex, bool Owned) Hold(string name, int waitMs)
    {
        var mutex = new Mutex(false, name);
        try { return (mutex, mutex.WaitOne(waitMs)); }
        catch (AbandonedMutexException) { return (mutex, true); }
    }

    /// <param name="target">The new settings folder. Migration happens only while it has no <c>config.json</c>.</param>
    /// <param name="marker">Outside <paramref name="target"/>: once it exists nothing is imported again.</param>
    /// <param name="legacyRunning">Asked only when there is something to migrate: a running old agent may be writing what is copied.</param>
    internal static Report Run(Locations from, string target, string marker, Func<bool> legacyRunning)
    {
        var current = "";
        try
        {
            if (File.Exists(marker)) return Nothing;
            var source = new[] { from.PilotDir, from.SettingsDir }.FirstOrDefault(d => File.Exists(Path.Combine(d, "config.json")));
            if (File.Exists(Path.Combine(target, "config.json")))
            {
                // also what completes a migration cut between the rename and the marker
                if (source is not null) TryMark(marker);
                return Nothing;
            }
            if (source is null) return Nothing;
            if (legacyRunning()) return Stop("Cierra el agente anterior (icono de la bandeja > Salir) y vuelve a abrir ORVEX.");
            // a link could point anywhere, roots included: nothing is read or written through one
            if (IsLink(from.PilotDir) || IsLink(from.SettingsDir) || IsLink(target))
                return Stop("Una de las carpetas de configuración es un enlace. Revísalo a mano: no se migra a través de enlaces.");
            var aside = false;
            if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
            {
                // values pushed to an agent run with --config are written here even so: set aside, never overwritten
                if (Directory.GetFileSystemEntries(target) is not [var only] || Path.GetFileName(only) != "data.json" || IsLink(only))
                    return Stop(@"%APPDATA%\ORVEX ya contiene ficheros pero no config.json. Revísalo a mano: no se mezcla ni se sobrescribe.");
                aside = true;
            }

            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // relative path -> original
            foreach (var (relative, full) in Data(source)) files[relative] = full;
            var data = Path.Combine(from.SettingsDir, "data.json"); // pushed values were kept there whatever folder held the config
            if (!files.ContainsKey("data.json") && File.Exists(data))
            {
                if (IsLink(data)) throw new InvalidDataException("data.json es un enlace");
                files["data.json"] = data;
            }

            // our own unfinished attempt: nothing reads it, so it is safe to start over
            var staging = target.TrimEnd(Path.DirectorySeparatorChar) + ".migrating";
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);
            try
            {
                foreach (var (relative, original) in files)
                {
                    current = relative;
                    Copy(original, Path.Combine(staging, relative));
                }
                current = "";
                // the whole folder is renamed, never emptied: whatever happens next, those values are still on disk
                if (aside) Directory.Move(target, Free(target.TrimEnd(Path.DirectorySeparatorChar) + ".before-migration"));
                else if (Directory.Exists(target)) Directory.Delete(target);
                Directory.Move(staging, target);
            }
            finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
            TryMark(marker);

            var names = files.Keys.Order(StringComparer.OrdinalIgnoreCase).ToList();
            return new(Outcome.Migrated, $"Migrados {names.Count} ficheros desde la instalación anterior. El origen se conserva sin cambios.", names);
        }
        // the system's own message carries full paths, the user's name among them: only the file and the kind of error are kept
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            var why = e is InvalidDataException ? e.Message : e.GetType().Name;
            return Stop($"No se pudo migrar la instalación anterior ({(current == "" ? why : current + ": " + why)}).");
        }
    }

    // a name an interrupted attempt already used must not block every later start
    private static string Free(string path)
    {
        var name = path;
        for (var i = 2; Path.Exists(name); i++) name = $"{path}-{i}";
        return name;
    }

    private static bool IsLink(string path)
    {
        var info = new FileInfo(path);
        return (int)info.Attributes != -1 && info.Attributes.HasFlag(FileAttributes.ReparsePoint);
    }

    // a marker that cannot be written must not stop an agent whose settings are fine: the next start writes it
    private static void TryMark(string marker)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            File.WriteAllText(marker, DateTimeOffset.Now.ToString("O"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static IEnumerable<(string Relative, string Full)> Data(string root)
    {
        foreach (var name in DataFiles)
        {
            var path = Path.Combine(root, name);
            if (IsLink(path)) throw new InvalidDataException($"{name} es un enlace");
            if (File.Exists(path)) yield return (name, path);
        }
        var pending = new Stack<string>(DataFolders.Select(f => Path.Combine(root, f)).Where(Directory.Exists));
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            if (IsLink(dir)) throw new InvalidDataException($"{Path.GetFileName(dir)} es un enlace");
            foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException($"{entry.Name} es un enlace");
                if (entry is DirectoryInfo) pending.Push(entry.FullName);
                else yield return (Path.GetRelativePath(root, entry.FullName), entry.FullName);
            }
        }
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        using (var input = File.OpenRead(from))
        using (var output = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            input.CopyTo(output);
            output.Flush(flushToDisk: true); // the rename must never publish a file that a power cut can still empty
        }
        if (!Hash(from).AsSpan().SequenceEqual(Hash(to))) throw new InvalidDataException("la copia no coincide");
    }

    private static byte[] Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return SHA256.HashData(stream);
    }

    /// <summary>A line per migration or refusal in the new log: names only.</summary>
    internal static void Record(Report report, string logPath)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            var line = new StringBuilder($"{DateTimeOffset.Now:O} migration {report.Outcome}: {report.Message}");
            if (report.Files.Count > 0) line.Append(" [").Append(string.Join(", ", report.Files)).Append(']');
            File.AppendAllText(logPath, line.AppendLine().ToString());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
