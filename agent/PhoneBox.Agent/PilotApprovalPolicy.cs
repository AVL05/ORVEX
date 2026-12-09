using System.Text.Json;
using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

/// <summary>What a product's hook process reported, already reduced to the fields that matter (Phase 13B.1).</summary>
/// <param name="Unrecognized">The hook client saw input fields outside the known shape of this tool and did not forward them.</param>
internal sealed record HookPayload(string SessionId, string Cwd, string Tool, JsonElement Input = default, bool Unrecognized = false);

/// <summary>
/// The explicit list of what the tablet may approve: a terminal command and a file read, each as a closed schema whose every field is
/// shown. Anything else, any field the schema does not know, anything that cannot be shown whole and anything that looks like it carries a
/// credential is left to the product's own prompt. The structure decides first; the patterns below are only a second net.
/// </summary>
internal static class PilotApprovalPolicy
{
    private const int MaxCommand = 400, MaxPath = 260, MaxNote = 200;

    private static readonly string[] BashKeys = ["command", "description", "timeout", "run_in_background"];
    private static readonly string[] ReadKeys = ["file_path", "offset", "limit"];

    // a single simple command: no chaining, piping, redirection, substitution, expansion, escapes or line breaks
    private static readonly char[] ShellSyntax = [';', '&', '|', '<', '>', '`', '$', '(', ')', '{', '}', '^', '%', '!', '\n', '\r', '\t', '\0'];

    private static readonly Regex Secretish = new(
        @"api[_-]?key|secret|token|passw(or)?d|passwd|bearer\s|authorization|credential|-----BEGIN|\bsk-[A-Za-z0-9]{12,}|\bgh[pousr]_[A-Za-z0-9]{12,}|AKIA[0-9A-Z]{12,}|xox[baprs]-|eyJ[A-Za-z0-9_-]{10,}\.",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // a long run of letters and digits is more likely a key than a word
    private static readonly Regex Opaque = new(@"[A-Za-z0-9+/_=-]{32,}", RegexOptions.Compiled);

    private static readonly string[] SensitiveNames =
        [".env", ".ssh", ".aws", ".gnupg", ".kube", ".docker", ".npmrc", ".netrc", ".git-credentials", "id_rsa", "id_ed25519", "id_ecdsa", ".pem", ".key", ".pfx", ".p12", ".kdbx",
         "credential", "secret", "token", "password", "passwd", "apikey", "api_key", "keystore", ".claude", ".codex", "appdata", "config.json", "settings.json", "hooks.json", "auth.json"];

    /// <summary>The generic title a request that is not offered carries in the history (the tool's own name and input are not kept).</summary>
    internal static string DelegatedTitle(string tool) => tool switch
    {
        "Bash" => "Run a command",
        "Read" => "Read a file",
        "Edit" or "MultiEdit" or "Write" or "NotebookEdit" => "Change a file",
        "WebFetch" or "WebSearch" => "Use the web",
        "AskUserQuestion" => "Question",
        _ when tool.StartsWith("mcp__", StringComparison.Ordinal) => "Use an MCP tool",
        _ => "Another action",
    };

    /// <summary>The spec to offer, or null with why it stays on the PC. Fail closed.</summary>
    internal static (ApprovalSpec? Spec, string? Refusal) Evaluate(HookPayload p)
    {
        if (p.Tool is not ("Bash" or "Read")) return (null, "this kind of action stays on the PC");
        if (p.Unrecognized) return (null, "it carries parameters that cannot be shown");
        if (!Plain(p.Cwd, MaxPath) || !Path.IsPathFullyQualified(p.Cwd)) return (null, "the working directory cannot be verified");
        if (p.Input.ValueKind != JsonValueKind.Object) return (null, "the request has no parameters");
        return p.Tool == "Bash" ? Bash(p) : Read(p);
    }

    private static (ApprovalSpec?, string?) Bash(HookPayload p)
    {
        var seen = new HashSet<string>();
        foreach (var f in p.Input.EnumerateObject())
            if (!BashKeys.Contains(f.Name) || !seen.Add(f.Name)) return (null, "it carries parameters that cannot be shown");
        if (Str(p.Input, "command") is not { Length: > 0 } cmd) return (null, "the command is missing");
        if (cmd.Length > MaxCommand || cmd.IndexOfAny(ShellSyntax) >= 0 || cmd.Any(char.IsControl) || cmd.Contains('…'))
            return (null, "the command is not a single simple command that can be shown whole");
        if (cmd != cmd.Trim()) return (null, "the command is not shown exactly");
        if (Secretish.IsMatch(cmd) || Opaque.IsMatch(cmd) || Sensitive(cmd)) return (null, "the command may carry a credential or touch a sensitive file");
        string? note = null; int? timeout = null; var background = false;
        if (p.Input.TryGetProperty("description", out var d))
        {
            if (d.ValueKind != JsonValueKind.String || d.GetString() is not { } n || !Plain(n, MaxNote) || Secretish.IsMatch(n)) return (null, "the note cannot be shown");
            note = n.Length == 0 ? null : n;
        }
        if (p.Input.TryGetProperty("timeout", out var t))
        {
            if (t.ValueKind != JsonValueKind.Number || !t.TryGetInt32(out var ms) || ms is < 1 or > 3_600_000) return (null, "the timeout cannot be shown");
            timeout = ms;
        }
        if (p.Input.TryGetProperty("run_in_background", out var b))
        {
            if (b.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return (null, "the background flag cannot be shown");
            background = b.ValueKind == JsonValueKind.True;
        }
        return (new ApprovalSpec("bash", p.Cwd, Command: cmd, Description: note, TimeoutMs: timeout, Background: background), null);
    }

    private static (ApprovalSpec?, string?) Read(HookPayload p)
    {
        var seen = new HashSet<string>();
        foreach (var f in p.Input.EnumerateObject())
            if (!ReadKeys.Contains(f.Name) || !seen.Add(f.Name)) return (null, "it carries parameters that cannot be shown");
        if (Str(p.Input, "file_path") is not { Length: > 0 } path || !Plain(path, MaxPath) || !Path.IsPathFullyQualified(path)) return (null, "the file path cannot be verified");
        string full, cwd;
        try { full = Path.GetFullPath(path); cwd = Path.GetFullPath(p.Cwd); } catch (ArgumentException) { return (null, "the file path cannot be verified"); }
        if (!string.Equals(full, path, StringComparison.OrdinalIgnoreCase)) return (null, "the file path is not in its plain form");
        var root = cwd.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return (null, "the file is outside the working directory");
        if (Sensitive(full[root.Length..]) || Secretish.IsMatch(full[root.Length..])) return (null, "the file may be sensitive");
        int? offset = null, limit = null;
        if (p.Input.TryGetProperty("offset", out var o)) { if (o.ValueKind != JsonValueKind.Number || !o.TryGetInt32(out var v) || v is < 0 or > 10_000_000) return (null, "the offset cannot be shown"); offset = v; }
        if (p.Input.TryGetProperty("limit", out var l)) { if (l.ValueKind != JsonValueKind.Number || !l.TryGetInt32(out var v) || v is < 1 or > 10_000_000) return (null, "the limit cannot be shown"); limit = v; }
        return (new ApprovalSpec("read", p.Cwd, Path: path, Offset: offset, Limit: limit), null);
    }

    private static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    // printable text on one line, within the limit, with no ellipsis that would mean "cut"
    private static bool Plain(string s, int max) => s.Length <= max && !s.Any(char.IsControl) && !s.Contains('…');

    private static bool Sensitive(string s) => SensitiveNames.Any(n => s.Contains(n, StringComparison.OrdinalIgnoreCase));
}
