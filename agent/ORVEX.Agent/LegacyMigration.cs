using System.Security.Cryptography;
using System.Text;

namespace ORVEX.Agent;

/// <summary>
/// The one place that knows the names ORVEX had before (docs/custom/IDENTITY.md): it carries the settings, keys and pairings of an
/// earlier install into <c>%APPDATA%\ORVEX</c>, once. It copies, verifies and renames into place; the originals are never changed or
/// deleted, a configuration that already exists is never touched, and anything it cannot copy whole stops it. Only file names are
/// reported, never contents. Windows only: no other platform ever had a distributed ORVEX.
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

    // programs, installer files and logs stay where they are: this moves what the user made, not what was installed
    private static readonly string[] SkippedExtensions = [".exe", ".dll", ".pdb", ".ps1", ".lnk", ".log", ".old", ".tmp"];
    private static readonly string[] SkippedNames = ["LICENSE", "THIRD-PARTY-NOTICES.txt", "SHA256SUMS.txt", "unins000.dat", "unins000.msg"];
    private static readonly string[] SkippedFolders = ["app", "downloads", "tools"];
    private static readonly string PresentMon = Path.Combine("tools", "PresentMon", "PresentMon.exe");

    private static Report Nothing => new(Outcome.NothingToDo, "", []);
    private static Report Stop(string why) => new(Outcome.Blocked, why, []);

    /// <param name="target">The new settings folder. Migration happens only while it has no <c>config.json</c>.</param>
    /// <param name="programDir">Where this program runs from: the optional PresentMon next to the old agent is copied there.</param>
    /// <param name="legacyRunning">Asked only when there is something to migrate: a running old agent may be writing what is copied.</param>
    internal static Report Run(Locations from, string target, string? programDir, Func<bool> legacyRunning)
    {
        try
        {
            if (File.Exists(Path.Combine(target, "config.json"))) return Nothing;
            var source = new[] { from.PilotDir, from.SettingsDir }.FirstOrDefault(d => File.Exists(Path.Combine(d, "config.json")));
            if (source is null) return Nothing;
            if (legacyRunning()) return Stop("Cierra el agente anterior (icono de la bandeja > Salir) y vuelve a abrir ORVEX.");
            if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
                return Stop($"{target} ya contiene ficheros pero no config.json. Revísalo a mano: no se mezcla ni se sobrescribe.");

            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // relative path -> original
            foreach (var (relative, full) in Data(source)) files[relative] = full;
            var data = Path.Combine(from.SettingsDir, "data.json"); // pushed values were kept there whatever folder held the config
            if (!files.ContainsKey("data.json") && File.Exists(data)) files["data.json"] = data;

            // our own unfinished attempt: nothing reads it, so it is safe to start over
            var staging = target.TrimEnd(Path.DirectorySeparatorChar) + ".migrating";
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);
            try
            {
                foreach (var (relative, original) in files) Copy(original, Path.Combine(staging, relative));
                if (Directory.Exists(target)) Directory.Delete(target);
                Directory.Move(staging, target);
            }
            finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }

            var names = files.Keys.Order(StringComparer.OrdinalIgnoreCase).ToList();
            var presentMon = Path.Combine(from.PilotDir, PresentMon);
            if (programDir is not null && File.Exists(presentMon) && !File.Exists(Path.Combine(programDir, PresentMon)))
                Copy(presentMon, Path.Combine(programDir, PresentMon));
            return new(Outcome.Migrated, $"Migrados {names.Count} ficheros desde {source}. El origen se conserva sin cambios.", names);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Stop("No se pudo migrar la instalación anterior: " + e.Message);
        }
    }

    private static IEnumerable<(string Relative, string Full)> Data(string root)
    {
        var pending = new Stack<string>([root]);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                // a link could point anywhere: it is not copied and not followed
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException($"{entry.Name} es un enlace");
                if (entry is DirectoryInfo)
                {
                    if (!(dir == root && SkippedFolders.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))) pending.Push(entry.FullName);
                }
                else if (!SkippedExtensions.Contains(entry.Extension, StringComparer.OrdinalIgnoreCase)
                         && !SkippedNames.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
                    yield return (Path.GetRelativePath(root, entry.FullName), entry.FullName);
            }
        }
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(from, to, overwrite: false);
        if (!Hash(from).AsSpan().SequenceEqual(Hash(to))) throw new InvalidDataException($"la copia de {Path.GetFileName(from)} no coincide");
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
