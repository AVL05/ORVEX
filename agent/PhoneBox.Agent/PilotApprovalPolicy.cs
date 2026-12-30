using System.Globalization;
using System.Text;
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

    /// <summary>
    /// D-14, the owner's own switch (PilotControls.ApproveCommands): any command that can be <b>shown whole</b> may be answered from
    /// the tablet. It claims nothing about what the command does — it is the same yes or no as the prompt on the PC. Every other
    /// check (one visible line, length, no credential or sensitive file, closed parameters) still applies.
    /// </summary>
    internal static readonly IReadOnlyList<Regex> WholeCommands = [new(@"\A[^\r\n]+\z", RegexOptions.CultureInvariant)];

    /// <summary>
    /// The operations a tablet may approve: whole-command patterns. <b>Empty on purpose</b> (audit finding H1): what a command really runs
    /// depends on how its name resolves (PATH, the working directory, shell aliases) and on configuration the request does not carry
    /// (git runs programs named by the repository's own config: fsmonitor, signature verification, filters). Nothing can be shown that
    /// guarantees the effect, so every request is left to the product's own prompt. An entry may only return with a way to verify what it
    /// runs; a pattern over the command text is not one. Tests pass their own list to exercise the rest of the mechanism.
    /// </summary>
    internal static readonly IReadOnlyList<Regex> Decidable = [];

    private static readonly string[] BashKeys = ["command", "description", "timeout", "run_in_background"];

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
    internal static (ApprovalSpec? Spec, string? Refusal) Evaluate(HookPayload p, string product = "claude", IReadOnlyList<Regex>? decidable = null)
    {
        // Codex's hook input does not tell a terminal command from a network-access approval, and gives no other evidence to tell them apart
        if (product != "claude") return (null, "this product's request cannot be told apart from a network approval");
        // file reads stay with the product until their effective context can be shown whole
        if (p.Tool is not "Bash") return (null, "this kind of action stays on the PC");
        if (p.Unrecognized) return (null, "it carries parameters that cannot be shown");
        if (!Plain(p.Cwd, MaxPath) || !Path.IsPathFullyQualified(p.Cwd)) return (null, "the working directory cannot be verified");
        if (p.Input.ValueKind != JsonValueKind.Object) return (null, "the request has no parameters");
        return Bash(p, decidable ?? Decidable);
    }

    private static (ApprovalSpec?, string?) Bash(HookPayload p, IReadOnlyList<Regex> decidable)
    {
        var seen = new HashSet<string>();
        foreach (var f in p.Input.EnumerateObject())
            if (!BashKeys.Contains(f.Name) || !seen.Add(f.Name)) return (null, "it carries parameters that cannot be shown");
        if (Str(p.Input, "command") is not { Length: > 0 } cmd) return (null, "the command is missing");
        var whole = ReferenceEquals(decidable, WholeCommands);
        if (!Plain(cmd, MaxCommand) || (!whole && cmd.IndexOfAny(ShellSyntax) >= 0))
            return (null, "the command is not a single line that can be shown whole");
        if (cmd != cmd.Trim()) return (null, "the command is not shown exactly");
        if (Secretish.IsMatch(cmd) || Opaque.IsMatch(cmd) || Sensitive(cmd)) return (null, "the command may carry a credential or touch a sensitive file");
        // the allow-list decides: a character filter alone is not enough
        if (!decidable.Any(r => r.IsMatch(cmd))) return (null, "no operation can be verified well enough to approve it remotely");
        string? note = null; int? timeout = null; var background = false;
        if (p.Input.TryGetProperty("description", out var d))
        {
            if (d.ValueKind != JsonValueKind.String || d.GetString() is not { } n || !Plain(n, MaxNote) || Secretish.IsMatch(n) || Opaque.IsMatch(n)) return (null, "the note cannot be shown");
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
            if (background) return (null, "a background run cannot be bounded");
        }
        return (new ApprovalSpec("bash", p.Cwd, Command: cmd, Description: note, TimeoutMs: timeout, Background: background, Whole: whole), null);
    }

    private static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    // text the tablet shows exactly as it is: one line, within the limit, with no ellipsis that would mean "cut", and nothing that is
    // invisible or reorders what is around it (bidi overrides, zero width, line separators, odd spaces), which could forge another line
    private static bool Plain(string s, int max)
    {
        if (s.Length > max || s.Contains('…')) return false;
        foreach (var r in s.EnumerateRunes()) // an unpaired surrogate comes out as U+FFFD
        {
            if (r.Value == 0xFFFD) return false;
            var category = Rune.GetUnicodeCategory(r);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned) return false;
            if (category == UnicodeCategory.SpaceSeparator && r.Value != ' ') return false;
        }
        return true;
    }

    private static bool Sensitive(string s) => SensitiveNames.Any(n => s.Contains(n, StringComparison.OrdinalIgnoreCase));
}
