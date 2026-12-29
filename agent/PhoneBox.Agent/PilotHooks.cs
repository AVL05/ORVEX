using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PhoneBox.Agent;

/// <summary>
/// Installs and removes ORVEX's one PermissionRequest hook in a Claude Code <c>settings.json</c> or a Codex <c>hooks.json</c> (Phase 13B.1).
/// It only ever touches entries that are unmistakably its own, keeps every other hook and setting exactly, refuses to write when the
/// file changed while it was working, is idempotent, and leaves a backup of the file as it was. It installs no Stop, PostToolUse or any
/// other event and uses no curl: the command is the agent's own executable (<see cref="OrvexHookClient"/>).
/// </summary>
internal static class PilotHooks
{
    internal const string Event = "PermissionRequest";
    private const string Tail = "\" " + OrvexHookClient.Arg + " permission";
    private const int KeepBackups = 5;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, object> Locks = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The exact command of the hook: the quoted path of this executable, the flag and the event.</summary>
    internal static string Command(string exePath) => "\"" + exePath + Tail;

    /// <summary>
    /// Whether a hook entry is ORVEX's: exactly the command of <paramref name="exePath"/> (its canonical full path, quoted, with the exact flag and event).
    /// A hook of someone else, even one that names a file called PhoneBoxAgent.exe elsewhere, is never matched. After moving the agent, remove the hook
    /// first (the entry of the old path is then no longer recognised as ours and stays untouched).
    /// </summary>
    internal static bool IsOurs(JsonNode? hook, string exePath)
    {
        if (hook is not JsonObject o || o["command"] is not JsonValue v || !v.TryGetValue<string>(out var cmd)) return false;
        return string.Equals(cmd, Command(Canon(exePath)), StringComparison.OrdinalIgnoreCase) && (o["type"] is null || (o["type"] is JsonValue t && t.TryGetValue<string>(out var ty) && ty == "command"));
    }

    private static string Canon(string exePath) => Path.GetFullPath(exePath);

    internal static bool Installed(string path, string exePath)
    {
        try { return File.Exists(path) && Parse(File.ReadAllText(path)) is { } root && Entries(root, exePath).Any(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { return false; }
    }

    private static JsonObject Parse(string text) =>
        string.IsNullOrWhiteSpace(text) ? new JsonObject()
        : JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
          ?? throw new InvalidDataException("the file is not a JSON object");

    private static IEnumerable<(JsonArray Hooks, JsonNode Hook)> Entries(JsonObject root, string exePath) =>
        root["hooks"] is JsonObject hooks && hooks[Event] is JsonArray groups
            ? groups.OfType<JsonObject>().Where(g => g["hooks"] is JsonArray).SelectMany(g => ((JsonArray)g["hooks"]!).Where(h => IsOurs(h, exePath)).Select(h => (((JsonArray)g["hooks"]!), h!)))
            : [];

    /// <summary>
    /// Adds (or with <paramref name="install"/> false removes) the entry. Returns null on success (also when nothing needed to change) or the reason.
    /// </summary>
    internal static string? Configure(bool install, string path, string exePath, int timeoutSec = 330, Action? beforeReplace = null)
    {
        // ORVEX's own operations on one file never overlap; another program's writes are caught by the comparison below
        lock (Locks.GetOrAdd(Path.GetFullPath(path), _ => new object()))
        try
        {
            exePath = Canon(exePath);
            // the hook is a shell command: a path that a shell would expand inside the quotes is never written into it
            if (install && exePath.IndexOfAny(['$', '`', '%', '"']) >= 0)
                return "the agent's path has characters a shell would expand ($ ` % \"): move it to another folder first";
            byte[]? original = null;
            try { original = File.ReadAllBytes(path); } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
            var text = original is null ? null : Encoding.UTF8.GetString(original);
            if (!install && string.IsNullOrWhiteSpace(text)) return null;
            var root = Parse(text ?? "");
            if (root["hooks"] is { } hn && hn is not JsonObject) return "\"hooks\" is not an object: not changed";
            var hooks = root["hooks"] as JsonObject ?? new JsonObject();
            if (hooks[Event] is { } gn && gn is not JsonArray) return "\"hooks." + Event + "\" is not a list: not changed";
            var groups = hooks[Event] as JsonArray ?? new JsonArray();

            var mine = Entries(root, exePath).ToList();
            var wanted = Command(exePath);
            // idempotent: one entry, already exactly what would be written
            if (install && mine.Count == 1 && mine[0].Hook is JsonObject one && one["command"]?.GetValue<string>() == wanted
                && one["timeout"]?.GetValue<int>() == timeoutSec) return null;
            if (!install && mine.Count == 0) return null; // nothing of ours: the file stays byte for byte as the user wrote it

            foreach (var g in groups.OfType<JsonObject>().ToList())
            {
                if (g["hooks"] is not JsonArray hs) continue;
                foreach (var h in hs.Where(h => IsOurs(h, exePath)).ToList()) hs.Remove(h);
                if (hs.Count == 0) groups.Remove(g); // only a group that held nothing but ours
            }
            if (install)
                groups.Add(new JsonObject
                {
                    ["matcher"] = "*",
                    ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = wanted, ["timeout"] = timeoutSec }),
                });
            if (groups.Count > 0) hooks[Event] = groups; else hooks.Remove(Event);
            if (hooks.Count > 0) root["hooks"] = hooks; else root.Remove("hooks");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string? backup = null;
            if (original is not null)
            {
                backup = path + ".orvex-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff") + "-" + Guid.NewGuid().ToString("N")[..6] + ".bak";
                AppPaths.WriteAllTextPrivate(backup, text!);
            }
            var tmp = path + ".orvex-" + Guid.NewGuid().ToString("N") + ".tmp"; // exclusive to this operation
            AppPaths.WriteAllTextPrivate(tmp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            try
            {
                beforeReplace?.Invoke();
                // another program may have written the file since it was read: then nothing is replaced
                byte[]? now = null;
                try { now = File.ReadAllBytes(path); } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
                if (!Same(original, now)) { File.Delete(tmp); return "the file changed while ORVEX was editing it: nothing was written, try again"; }
                File.Move(tmp, path, overwrite: true);
            }
            catch { try { File.Delete(tmp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } throw; }
            if (backup is not null) Prune(path);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { return ex.Message; }
    }

    private static bool Same(byte[]? a, byte[]? b) => a is null ? b is null : b is not null && SHA256.HashData(a).AsSpan().SequenceEqual(SHA256.HashData(b));

    private static void Prune(string path)
    {
        try
        {
            var dir = Path.GetDirectoryName(path)!; var name = Path.GetFileName(path);
            foreach (var old in Directory.GetFiles(dir, name + ".orvex-*.bak").OrderByDescending(f => f, StringComparer.Ordinal).Skip(KeepBackups)) File.Delete(old);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
