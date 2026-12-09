using System.Collections.Concurrent;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <param name="Tool">The tool Claude Code wants to use (Bash, Edit, Write, WebFetch, an MCP tool…).</param>
/// <param name="Detail">What it wants to do: the command, the file path, the URL…</param>
/// <param name="Tool">The tool the coding agent wants to use (Bash, Edit, Write, WebFetch, an MCP tool…).</param>
/// <param name="Detail">What it wants to do: the command, the file path, the URL…</param>
/// <param name="Kind">"permission" (Allow / Deny) or "question" (an agent question; OpenCode's can be answered on the phone).</param>
/// <param name="Options">For a question: the answers to pick from, in order.</param>
/// <param name="Custom">For a question: a typed answer is accepted too (OpenCode's "custom" field flag).</param>
/// <param name="Always">Offer an Allow always button: true for OpenCode's permission prompts (OpenCode saves the pattern).</param>
/// <param name="AlwaysNotBefore">Earliest moment Allow always may be taken: the countdown, checked here too — the
/// phone's own countdown is a guard rail, not the security check.</param>
/// <param name="AlwaysPattern">What Allow always would save for the project (OpenCode's proposed pattern), shown on
/// the card so the user can see what they would allow from then on.</param>
/// <param name="HighRisk">The agent judged this request a high-risk write (see ClaudeHook.IsHighRisk);
/// the phone asks for a second tap before allowing such a card.</param>
/// <param name="Reply">A question that is a reply to a finished Claude Code turn (Reply from the phone): besides the
/// typed answer it takes "skip" (Done), which ends the turn at once, and the phone does not point to the terminal.</param>
public sealed record Approval(string Id, string Source, string Session, string Project, string Cwd, string Tool, string Detail,
    string? Description, long CreatedAt, long ExpiresAt, string Kind = "permission",
    ApprovalOption[]? Options = null, bool Custom = false, bool Always = false,
    long AlwaysNotBefore = 0, string? AlwaysPattern = null, bool HighRisk = false, bool Reply = false, string? ToolName = null);

/// <summary>How a request ended, for the tablet's history (Phase 13B): no detail, command or path is kept.</summary>
public sealed record ApprovalOutcome(string Id, string Source, string Session, string Project, string Action, string Outcome, long At, bool HighRisk);

/// <summary>One answer an agent question can be answered with.</summary>
public sealed record ApprovalOption(string Value, string Label, string? Description);

/// <summary>
/// Permission prompts waiting for an answer from the phone. An AI coding-agent hook posts the request and waits; the
/// phone shows Allow / Deny and posts the decision back. If no phone is around, or nobody answers in time, the request
/// ends without a decision and the coding agent asks in its normal UI as usual.
/// </summary>
public sealed class ApprovalStore(PushStore events, ILogger<ApprovalStore> log)
{
    private readonly TimeProvider _clock = TimeProvider.System;
    internal ApprovalStore(PushStore events, ILogger<ApprovalStore> log, TimeProvider clock) : this(events, log) => _clock = clock;

    private sealed record Pending(Approval Approval, TaskCompletionSource<string?> Decision);
    private readonly ConcurrentDictionary<string, Pending> _pending = new();

    /// <summary>When the phone last polled the agent; approvals are only offered to a phone that is actually there.</summary>
    public static long PhoneLastSeen;

    public static bool PhoneConnected => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - Interlocked.Read(ref PhoneLastSeen) < 5000;

    /// <summary>How the phone reaches the agent right now: "USB" (adb), "Wi-Fi" (a live stream from the phone in the last
    /// few seconds, over Wi-Fi or Tailscale), or null when it does not. The settings badge, the tray and the macOS menu bar
    /// all go by this, so none of them says "waiting for phone" while the panel runs over Wi-Fi (#1161).</summary>
    public static string? LinkVia(bool usb) => usb ? "USB" : PhoneConnected ? "Wi-Fi" : null;

    /// <summary>The requests the phone can still answer; one past its expiry is left out even before it is cleaned up.</summary>
    public IReadOnlyList<Approval> Snapshot()
    {
        var now = _clock.GetUtcNow().ToUnixTimeMilliseconds();
        return _pending.Values.Select(p => p.Approval).Where(a => a.ExpiresAt > now).OrderBy(a => a.CreatedAt).ToList();
    }

    /// <summary>This agent's clock in epoch milliseconds; the phone's countdown is corrected by
    /// the offset between this and its own clock, so a drifting phone clock never locks a card
    /// early (or rings one back after the agent has already moved on).</summary>
    public long AgentNow() => _clock.GetUtcNow().ToUnixTimeMilliseconds();

    /// <summary>Shows the request on the phone and waits for "allow" / "deny"; null = no answer (fall back to the terminal).</summary>
    /// <summary>Notes in the log why a coding agent's prompt was left to its own window instead of the phone.</summary>
    public void Skipped(string source, string reason) =>
        log.LogInformation("{Source} permission prompt left to the computer: {Reason}", source, reason);

    /// <summary>The audit line for a request allowed without a card because the phone allowed it always before
    /// (WorkBuddy's Allow always): the tool and the workspace's folder name, never what the request would do.</summary>
    public void AllowedAlways(string source, string tool, string folder) =>
        log.LogInformation("{Source} permission prompt allowed without a card: {Tool} in {Folder} was allowed always from the phone", source, tool, folder);

    /// <summary>The audit line for a new Allow always: the tool and the workspace's folder name only.</summary>
    public void NotRemembered(string source, string tool, string folder) =>
        log.LogInformation("{Source} permission prompt allowed once: Allow always for {Tool} in {Folder} could not be saved", source, tool, folder);

    public void RememberedAlways(string source, string tool, string folder) =>
        log.LogInformation("{Source} Allow always remembered: {Tool} in {Folder}", source, tool, folder);

    /// <summary>Restricted pilot profile: a permission prompt reaches the tablet only through <see cref="PilotRemote"/> and <see cref="PilotOffer"/>.</summary>
    internal bool Pilot { get; init; } = PilotProfile.Active;

    /// <summary>Pilot only (Phase 13B): true while the owner's switch is on AND a tablet that may answer (USB switch, or a Wi-Fi
    /// device with the approvals permission) has asked for the approvals in the last few seconds. Set where the sources are known.</summary>
    internal Func<bool>? PilotRemote { get; set; }

    private const int MaxOffered = 800;
    private static readonly System.Text.RegularExpressions.Regex Secretish = new(
        @"api[_-]?key|secret|token|passw(or)?d|bearer\s|authorization:|-----BEGIN|sk-[A-Za-z0-9]{16,}|gh[pousr]_[A-Za-z0-9]{20,}|AKIA[0-9A-Z]{16}|xox[baprs]-",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// Why a request must be answered on the PC and not on the tablet, or null when it may be offered (Phase 13B). Fail closed:
    /// only requests whose whole action fits the card are offered. A file change (Edit, Write, notebooks) shows only a path, not what
    /// it writes, so it stays local; so does anything long, shaped like a credential, a question, an "always" or an unknown tool.
    /// </summary>
    internal static string? PilotRefusal(Approval a)
    {
        if (a.Source is not ("Claude Code" or "Codex")) return "only Claude Code and Codex requests reach the tablet";
        if (a.Kind != "permission" || a.Always) return "only a plain allow-once / deny request reaches the tablet";
        var tool = a.ToolName ?? "";
        var known = tool is "Bash" or "Read" or "Glob" or "Grep" or "LS" or "WebFetch" or "WebSearch" || tool.StartsWith("mcp__", StringComparison.Ordinal);
        if (!known) return "this kind of action cannot be shown in full on the tablet";
        if (a.Detail.Length == 0 || a.Detail.Length > MaxOffered || a.Detail.EndsWith('…')) return "the action is too long to show in full";
        if (Secretish.IsMatch(a.Detail) || a.Detail.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) return "the action looks like it carries a credential";
        return null;
    }

    /// <summary>What the tablet echoes back with its decision: it ties the answer to the exact request that was shown.</summary>
    internal static string Digest(Approval a) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(a.Id + "|" + a.ToolName + "|" + a.Detail))).ToLowerInvariant()[..16];

    private readonly object _recentLock = new();
    private readonly List<ApprovalOutcome> _recent = [];

    /// <summary>The last few requests offered to the tablet and how each ended (newest last). Memory only: gone on restart.</summary>
    public IReadOnlyList<ApprovalOutcome> Recent() { lock (_recentLock) return _recent.ToList(); }

    private void Record(Approval a, string? result)
    {
        var now = _clock.GetUtcNow().ToUnixTimeMilliseconds();
        var outcome = result is "allow" or "always" ? "approved" : result == "deny" ? "denied" : now >= a.ExpiresAt - 250 ? "expired" : "local";
        lock (_recentLock) { _recent.Add(new ApprovalOutcome(a.Id, a.Source, a.Session, a.Project, a.Tool, outcome, now, a.HighRisk)); if (_recent.Count > 20) _recent.RemoveAt(0); }
    }

    /// <summary>
    /// The tablet's answer: allow once or deny, for one request still pending, with the digest of what it showed. An unknown or
    /// finished request, a changed one, an expired one, a second answer and anything but allow / deny are refused.
    /// </summary>
    internal bool DecidePilot(string id, string digest, string decision)
    {
        if (!Pilot || decision is not ("allow" or "deny")) return false;
        if (!_pending.TryGetValue(id, out var p) || !string.Equals(Digest(p.Approval), digest, StringComparison.Ordinal)) return false;
        return Decide(id, decision);
    }

    public async Task<string?> AskAsync(Approval a, CancellationToken aborted)
    {
        if (Pilot)
        {
            if (PilotRemote?.Invoke() != true) { Skipped(a.Source, "remote approvals are off or no tablet that may answer is connected"); return null; }
            if (PilotRefusal(a) is { } why) { Skipped(a.Source, why + ": answer it on this computer"); return null; }
        }
        else if (!PhoneConnected)
        {
            // said in the log: a prompt that never reaches the phone is otherwise invisible (#497)
            var seen = Interlocked.Read(ref PhoneLastSeen);
            Skipped(a.Source, seen == 0 ? "the phone has not been seen since the agent started"
                : $"the phone was last seen {Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - seen) / 1000} s ago");
            return null;
        }
        if (a.ExpiresAt <= _clock.GetUtcNow().ToUnixTimeMilliseconds()) return null;
        var pending = new Pending(a, new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously));
        string? ended = null;
        _pending[a.Id] = pending;
        events.Emit("approval", JsonSerializer.SerializeToElement(new { id = a.Id }));
        log.LogInformation("approval {Id}: {Tool} in {Project} sent to the phone", a.Id, a.Tool, a.Project);
        try
        {
            // exactly the time left: Decide refuses an answer from the expiry on, so waiting longer only delays the terminal
            var timeout = TimeSpan.FromMilliseconds(Math.Max(0, a.ExpiresAt - _clock.GetUtcNow().ToUnixTimeMilliseconds()));
            // The hook process goes away when the user answers in the terminal; that cancels the request here.
            await Task.WhenAny(pending.Decision.Task, Task.Delay(timeout, aborted));
            // The decision task is the one outcome: a timeout or cancel closes it with null, so a Decide that loses
            // the race reports false; a Decide that won before this line is returned even though the wait ended.
            pending.Decision.TrySetResult(null);
            return ended = await pending.Decision.Task;
        }
        catch (OperationCanceledException) { pending.Decision.TrySetResult(null); return null; }
        finally
        {
            if (Pilot) Record(a, ended);
            // Only this ask's own pending entry goes: a withdrawn offer whose id was re-offered in the meantime
            // must not drop the newer card's pending (same id, newer approval)
            if (_pending.TryGetValue(a.Id, out var current) && ReferenceEquals(current, pending))
                _pending.TryRemove(new KeyValuePair<string, Pending>(a.Id, current));
            events.Emit("approval-done", JsonSerializer.SerializeToElement(new { id = a.Id }));
        }
    }

    public bool Decide(string id, string decision, string? value = null)
    {
        if (!_pending.TryGetValue(id, out var p)) return false;
        var a = p.Approval;
        var now = _clock.GetUtcNow().ToUnixTimeMilliseconds();
        if (a.ExpiresAt <= now) return false;
        // An answer is tied to the card it answers — the phone's countdown is a guard rail, not the security check.
        // A permission card takes allow / deny, and "always" only when the card offers it (OpenCode saves the
        // pattern) and not before the countdown. A question card takes an answer: one of the card's choices, or a
        // typed answer when the card allows one. "skip" ("Got it") ends a question the phone cannot answer, without
        // a decision; on a reply card it is Done, handled first. Anything else is not this card's answer and is refused.
        string? result;
        if (a.Kind == "question" && a.Reply && decision == "skip")
        {
            // Done on a reply card ends the wait with no answer at all, so it can never be mistaken for a reply that
            // reads "skip"
            if (!p.Decision.TrySetResult(null)) return false;
            log.LogInformation("approval {Id}: {Decision} from the phone", id, decision);
            return true;
        }
        if (a.Kind == "question")
        {
            var raw = value ?? "";
            // the card's choices are matched exactly as they were offered (no trimming or capping first); a typed
            // answer is trimmed and capped for the reply
            string Typed(string s) { var t = s.Trim(); return t.Length > 500 ? t[..500] : t; }
            if (decision == "skip" && a.Options is not { Length: > 0 } && !a.Custom) result = "skip";
            else if (decision == "answer" && raw.Length > 0
                && a.Options is { Length: > 0 } opts && Array.Find(opts, o => o.Value == raw) is { } hit)
                result = hit.Value;
            else if (decision == "answer" && a.Custom && Typed(raw) is { Length: > 0 } typed)
                result = typed; // a typed answer — also one that is not among the card's choices; blank is no answer
            else result = null;
        }
        else
        {
            result = decision switch
            {
                "allow" or "deny" => decision,
                "always" when a.Always && now >= a.AlwaysNotBefore => "always",
                _ => null,
            };
        }
        if (result is null)
        {
            log.LogDebug("approval {Id}: refused {Decision} (not an answer this card takes)", id, decision);
            return false;
        }
        // accepted only if it wins against the timeout and the cancel (see AskAsync), and only then logged as such
        if (!p.Decision.TrySetResult(result)) return false;
        log.LogInformation("approval {Id}: {Decision} from the phone", id, decision);
        return true;
    }

    /// <summary>
    /// The coding agent went on without the phone (the user answered in its own window), so its cards leave the phone
    /// now instead of at their expiry. With a tool and detail, only the card for that request; without, every card of
    /// the session, except the cards titled <paramref name="exceptTool"/>. Returns how many cards were withdrawn.
    /// </summary>
    public int Withdraw(string source, string session, string? tool = null, string? detail = null, string? exceptTool = null)
    {
        var n = 0;
        foreach (var p in _pending.Values)
        {
            var a = p.Approval;
            if (a.Source != source || a.Session != session) continue;
            if (tool is not null && (a.Tool != tool || a.Detail != detail)) continue;
            if (exceptTool is not null && a.Tool == exceptTool) continue;
            // AskAsync wakes with no decision, drops the pending entry and tells the phone (approval-done)
            if (!p.Decision.TrySetResult(null)) continue;
            n++;
            log.LogInformation("approval {Id}: answered on the computer, removed from the phone", a.Id);
        }
        return n;
    }

    public static string NewId() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
}
