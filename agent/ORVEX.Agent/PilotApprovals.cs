using System.Security.Cryptography;
using System.Text;

namespace ORVEX.Agent;

/// <summary>
/// The one action a tablet may approve (Phase 13B.1). Everything that decides what runs is a field here, and both what the tablet
/// shows (<see cref="Show"/>) and what its answer is bound to (<see cref="PilotApprovals.Digest"/>) are derived from this same
/// validated, immutable record: there is no second representation that could differ.
/// </summary>
/// <param name="Kind">"bash" (a terminal command) or "read" (a file read).</param>
/// <param name="Cwd">The working directory the action runs in, exactly as the product sent it.</param>
internal sealed record ApprovalSpec(string Kind, string Cwd, string? Command = null, string? Path = null, int? Offset = null, int? Limit = null,
    string? Description = null, int? TimeoutMs = null, bool Background = false, bool Whole = false)
{
    /// <summary>The title of the card.</summary>
    public string Title => Kind == "bash" ? "Run a command" : "Read a file";

    /// <summary>
    /// The whole text of the action, one labelled line per field that affects it. Values contain no line break (the policy refuses
    /// them), so the lines cannot be forged by a value and the text is the same for the same spec.
    /// </summary>
    public string Show()
    {
        var sb = new StringBuilder();
        sb.Append("in: ").Append(Cwd);
        if (Kind == "bash")
        {
            sb.Append("\n$ ").Append(Command);
            if (Description is not null) sb.Append("\nnote: ").Append(Description);
            if (TimeoutMs is { } t) sb.Append("\ntimeout: ").Append(t).Append(" ms");
            if (Background) sb.Append("\nruns in the background");
        }
        else
        {
            sb.Append("\nread: ").Append(Path);
            if (Offset is { } o) sb.Append("\nfrom line: ").Append(o);
            if (Limit is { } l) sb.Append("\nlines: ").Append(l);
        }
        return sb.ToString();
    }
}

/// <summary>One real permission request: bound to an exact hook invocation of a verified product session.</summary>
/// <param name="Invocation">Random id of this hook invocation (one per connection of the hook process; never reused).</param>
/// <param name="Product">"claude" or "codex", as the agent verified it from the operating system, not as the payload claims.</param>
/// <param name="SessionKey">The id of the live session in <see cref="SessionMonitor"/> this request was bound to.</param>
internal sealed record PilotRequest(string Id, string Invocation, string Product, string SessionKey, ApprovalSpec Spec, long CreatedAt, long ExpiresAt);

/// <summary>How one request ended, for the tablet's history. No command, path or working directory is kept.</summary>
/// <param name="Outcome">"sent" (the decision reached the product's hook process), "unconfirmed" (the decision was taken but its delivery
/// was not acknowledged), "expired", "cancelled" (the hook process went away, the authorization was lost or the agent stopped) or
/// "delegated" (never offered: it is decided in the product's own prompt).</param>
/// <param name="Decision">"allow" or "deny" for "sent" and "unconfirmed".</param>
/// <param name="Confirmed">True only when the product itself confirmed the outcome. The official hooks give no such evidence, so this is
/// always false today; the tablet must not say "resolved" on anything less.</param>
internal sealed record PilotOutcome(string Id, string Product, string SessionKey, string Action, string Outcome, string? Decision, bool Confirmed, string? Reason, long At);

internal enum PilotDecideResult { Accepted, Gone, Mismatch, Revoked, Unrecorded }

/// <summary>What the hook channel is to do with the product's prompt: the decision, or none (the product asks as usual).</summary>
internal sealed record PilotAnswer(string? Decision, string Id);

/// <summary>
/// Pending permission requests of the pilot tablet. Everything is decided under one lock: the request being current, its digest, its
/// expiry and the authorization of whoever answers are checked and consumed in a single step, so a revocation, a disconnection, an expiry
/// and an answer can race and exactly one of them wins. Memory only: nothing survives a restart of the agent.
/// </summary>
internal sealed class PilotApprovals(TimeProvider? clock = null, ILogger<PilotApprovals>? log = null, ApprovalAudit? audit = null)
{
    private const int MaxPending = 8, MaxRecent = 20;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly object _gate = new();

    private enum S { Pending, Decided, Closed }

    private sealed class Entry(PilotRequest request)
    {
        public readonly PilotRequest Request = request;
        public S State;
        public string? Decision;
        public readonly TaskCompletionSource<string?> Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public long DecidedAt;
    }

    private readonly Dictionary<string, Entry> _byId = new(StringComparer.Ordinal);
    private readonly List<PilotOutcome> _recent = [];

    /// <summary>True while an authorized tablet is there to see requests (wired by <see cref="PilotApi"/>). Without it nothing is offered.</summary>
    internal Func<bool> RemoteReady { get; set; } = () => false;

    /// <summary>D-14: the owner's switch for commands offered whole, read now (wired by <see cref="PilotApi"/>). Off cancels the ones waiting.</summary>
    internal Func<bool> CommandsAllowed { get; set; } = () => false;

    public long Now() => _clock.GetUtcNow().ToUnixTimeMilliseconds();

    public static string NewId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
    public static string NewInvocation() => Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();

    /// <summary>What the tablet echoes with its answer: a hash of the request's identity and of the exact text it was shown.</summary>
    public static string Digest(PilotRequest r) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join('\n', r.Id, r.Invocation, r.Product, r.SessionKey, r.Spec.Kind, r.Spec.Show())))).ToLowerInvariant()[..16];

    /// <summary>Requests the tablet may still answer (not decided, not closed, not past their expiry), oldest first.</summary>
    public IReadOnlyList<PilotRequest> Pending()
    {
        lock (_gate)
        {
            SweepLocked();
            return _byId.Values.Where(e => e.State == S.Pending).Select(e => e.Request).OrderBy(r => r.CreatedAt).ToList();
        }
    }

    public IReadOnlyList<PilotOutcome> Recent() { lock (_gate) return _recent.ToList(); }

    /// <summary>Records a request that was not offered (its kind or shape cannot be shown whole, or it could not be verified).</summary>
    public void Delegate(string product, string sessionKey, string action, string reason)
    {
        lock (_gate)
        {
            if (!RemoteReady()) return; // no tablet to tell
            AddRecent(new PilotOutcome(NewId(), product, sessionKey, action, "delegated", null, false, reason, Now()));
        }
    }

    /// <summary>
    /// Offers the request and waits for its end. The answer is the tablet's decision, or no decision (expired, cancelled by the hook
    /// process going away or by a lost authorization): then the product asks in its own prompt. <paramref name="gone"/> is the hook
    /// process's connection, so only this exact invocation is cancelled by it.
    /// </summary>
    public async Task<PilotAnswer> RequestAsync(PilotRequest request, CancellationToken gone)
    {
        Entry e;
        lock (_gate)
        {
            SweepLocked();
            if (!RemoteReady()) { AddRecent(Closed(request, "delegated", null, "no authorized tablet")); return new(null, request.Id); }
            if (_byId.Count(kv => kv.Value.State != S.Closed) >= MaxPending) { AddRecent(Closed(request, "delegated", null, "too many requests")); return new(null, request.Id); }
            if (request.ExpiresAt <= Now()) { AddRecent(Closed(request, "expired", null, null)); return new(null, request.Id); }
            e = new Entry(request);
            _byId[request.Id] = e;
        }
        var wait = TimeSpan.FromMilliseconds(Math.Max(0, request.ExpiresAt - Now()));
        try { await Task.WhenAny(e.Done.Task, Task.Delay(wait, gone)); }
        catch (OperationCanceledException) { }
        lock (_gate)
        {
            if (e.State == S.Pending) CloseLocked(e, gone.IsCancellationRequested ? "cancelled" : "expired", gone.IsCancellationRequested ? "the hook process went away" : null);
            // a decision taken before this line wins even if the wait ended at the same moment; a decision that lost the race was refused
        }
        var decision = await e.Done.Task;
        return new(decision, request.Id);
    }

    /// <summary>
    /// The tablet's answer. The request being current, the digest, the expiry and <paramref name="authorized"/> (the owner's switch and the
    /// answering channel's permission, read now) are all checked inside the same critical section that consumes the request: an
    /// authorization revoked at any point before this line cannot complete the decision, and a second answer finds nothing.
    /// </summary>
    public PilotDecideResult Decide(string id, string digest, string decision, Func<bool> authorized, string channel = "")
    {
        var result = Consume(id, digest, decision, authorized, channel);
        // the audit trail of every answer: who (the channel, never a credential), to which request, with what result; never what it runs
        log?.LogInformation("approval {Id}: answer from {Channel} -> {Result}{Decision}", Loggable(id), channel.Length == 0 ? "?" : channel, result,
            result == PilotDecideResult.Accepted ? " (" + decision + ")" : "");
        return result;
    }

    // ids are 12 hex characters; anything else is not written to the log as it came
    private static string Loggable(string id) => id.Length == 12 && id.All(Uri.IsHexDigit) ? id : "(invalid)";

    private PilotDecideResult Consume(string id, string digest, string decision, Func<bool> authorized, string channel)
    {
        if (decision is not ("allow" or "deny")) return PilotDecideResult.Gone;
        lock (_gate)
        {
            SweepLocked();
            if (!_byId.TryGetValue(id, out var e) || e.State != S.Pending) return PilotDecideResult.Gone;
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(digest), Encoding.ASCII.GetBytes(Digest(e.Request)))) return PilotDecideResult.Mismatch;
            // Linearization point: from the evaluation of authorized() to the state change below, nothing else can touch this request
            // (every transition takes this lock). Revocation after this line finds a decision already consumed and cannot undo it.
            if (!authorized()) return PilotDecideResult.Revoked;
            // the switch for whole commands may have gone off since the sweep above
            if (e.Request.Spec.Whole && !CommandsAllowed()) { CloseLocked(e, "cancelled", "command approvals were switched off"); return PilotDecideResult.Gone; }
            if (e.Request.ExpiresAt <= Now()) { CloseLocked(e, "expired", null); return PilotDecideResult.Gone; } // it ran out while being authorized
            // the decision is on disk before anyone can act on it; with no trail there is no decision (the product asks as usual)
            if (audit is not null && !audit.TryAppend(new { at = Now(), stage = "decided", id, e.Request.Invocation, e.Request.Product, session = e.Request.SessionKey, channel, decision }))
                return PilotDecideResult.Unrecorded;
            // Point of no return: from here the decision reaches the product; a revocation, disconnection or expiry no longer stops it
            e.State = S.Decided;
            e.DecidedAt = Now();
            e.Decision = decision;
            e.Done.TrySetResult(decision);
            return PilotDecideResult.Accepted;
        }
    }

    /// <summary>The hook process says it handed the decision to the product (<paramref name="acknowledged"/>) or the delivery is unknown.</summary>
    public void Delivered(string id, bool acknowledged)
    {
        lock (_gate)
        {
            if (!_byId.TryGetValue(id, out var e) || e.State != S.Decided) return;
            e.State = S.Closed;
            AddRecent(new PilotOutcome(e.Request.Id, e.Request.Product, e.Request.SessionKey, e.Request.Spec.Title, acknowledged ? "sent" : "unconfirmed", e.Decision, false, null, Now()));
            _byId.Remove(id);
        }
    }

    /// <summary>
    /// Closes what can no longer be answered: expired requests, and every pending request while no authorized tablet is there. Called by
    /// the agent once a second and by every read.
    /// </summary>
    public void Sweep() { lock (_gate) SweepLocked(); }

    /// <summary>Cancels every pending request, for example when the owner turns the switch off or the agent stops.</summary>
    public void CancelAll(string why) { lock (_gate) foreach (var e in _byId.Values.Where(e => e.State == S.Pending).ToList()) CloseLocked(e, "cancelled", why); }

    private void SweepLocked()
    {
        var now = Now();
        var ready = RemoteReady();
        foreach (var e in _byId.Values.Where(e => e.State == S.Pending).ToList())
        {
            if (e.Request.ExpiresAt <= now) CloseLocked(e, "expired", null);
            else if (!ready) CloseLocked(e, "cancelled", "the authorized tablet is gone");
            else if (e.Request.Spec.Whole && !CommandsAllowed()) CloseLocked(e, "cancelled", "command approvals were switched off");
        }
        // a decision whose delivery was never reported (the hook channel died) is closed as unconfirmed, never left to pile up
        foreach (var e in _byId.Values.Where(e => e.State == S.Decided && now - e.DecidedAt > 15_000).ToList())
        {
            e.State = S.Closed;
            AddRecent(new PilotOutcome(e.Request.Id, e.Request.Product, e.Request.SessionKey, e.Request.Spec.Title, "unconfirmed", e.Decision, false, null, now));
            _byId.Remove(e.Request.Id);
        }
    }

    private void CloseLocked(Entry e, string outcome, string? why)
    {
        if (e.State != S.Pending) return;
        e.State = S.Closed;
        AddRecent(Closed(e.Request, outcome, null, why));
        _byId.Remove(e.Request.Id);
        e.Done.TrySetResult(null);
    }

    private PilotOutcome Closed(PilotRequest r, string outcome, string? decision, string? why) =>
        new(r.Id, r.Product, r.SessionKey, r.Spec.Title, outcome, decision, false, why, Now());

    private void AddRecent(PilotOutcome o)
    {
        log?.LogInformation("approval {Id}: {Outcome} {Decision} for {Product} session {Session}{Reason}",
            o.Id, o.Outcome, o.Decision ?? "-", o.Product, o.SessionKey, o.Reason is null ? "" : " (" + o.Reason + ")");
        audit?.TryAppend(new { at = o.At, stage = o.Outcome, id = o.Id, product = o.Product, session = o.SessionKey, decision = o.Decision });
        _recent.Add(o);
        if (_recent.Count > MaxRecent) _recent.RemoveAt(0);
    }
}
