using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace PhoneBox.Agent;

internal enum ClaimOutcome { Approved, Rejected, Invalid, TimedOut }

/// <summary>A tablet that presented a valid code and waits for the owner's decision on this computer.</summary>
internal sealed record PendingClaim(string Model, string Remote, long Since);

/// <summary>
/// One pairing session at a time, started explicitly on this computer. The code is 128 random bits, valid for
/// <see cref="LifetimeMs"/>, consumed by the first claim that presents it (single use), and the session dies after
/// <see cref="MaxFailures"/> wrong codes. A valid code is not enough: the owner must also approve the named tablet here
/// within <see cref="ConfirmMs"/>. The server certificate's identity travels in the QR/link (a trusted channel), never in the code.
/// </summary>
internal sealed class WirelessPairing(Func<long>? clock = null)
{
    public const long LifetimeMs = 3 * 60_000;
    public const long ConfirmMs = 60_000;
    public const int MaxFailures = 5;

    private readonly Func<long> _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    private readonly Lock _lock = new();
    private byte[]? _code;
    private long _expiresAt;
    private int _failures;
    private PendingClaim? _pending;
    private TaskCompletionSource<WirelessPerm?>? _decision;

    /// <summary>Starts (or restarts) a session; any previous code and pending claim stop working.</summary>
    public (string Code, long ExpiresAt) Start()
    {
        var code = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        lock (_lock)
        {
            _decision?.TrySetResult(null);
            _pending = null;
            _code = Encoding.UTF8.GetBytes(code);
            _expiresAt = _clock() + LifetimeMs;
            _failures = 0;
            return (code, _expiresAt);
        }
    }

    public void Cancel()
    {
        lock (_lock)
        {
            _code = null;
            _pending = null;
            _decision?.TrySetResult(null);
        }
    }

    /// <summary>The state the management page shows: whether a code is live, until when, and the tablet waiting for approval.</summary>
    public (bool Active, long ExpiresAt, PendingClaim? Pending) State()
    {
        lock (_lock)
        {
            if (_code is not null && _clock() > _expiresAt) _code = null;
            return (_code is not null, _expiresAt, _pending);
        }
    }

    /// <summary>The owner's answer to the pending claim; false when nothing waits. <paramref name="perms"/> is what the new device may do.</summary>
    public bool Decide(bool approve, WirelessPerm perms = WirelessPerm.None)
    {
        lock (_lock)
        {
            if (_pending is null || _decision is null) return false;
            _decision.TrySetResult(approve ? perms & WirelessPerm.All : null);
            return true;
        }
    }

    /// <summary>Checks the code (constant time, single use) and waits for the owner. The approved permissions come back with <see cref="ClaimOutcome.Approved"/>.</summary>
    public async Task<(ClaimOutcome Outcome, WirelessPerm Perms)> ClaimAsync(string? code, string model, string remote, CancellationToken ct)
    {
        TaskCompletionSource<WirelessPerm?> decision;
        lock (_lock)
        {
            if (_code is null || string.IsNullOrEmpty(code) || _pending is not null) return (ClaimOutcome.Invalid, WirelessPerm.None);
            if (_clock() > _expiresAt) { _code = null; return (ClaimOutcome.Invalid, WirelessPerm.None); }
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(code), _code))
            {
                if (++_failures >= MaxFailures) _code = null;
                return (ClaimOutcome.Invalid, WirelessPerm.None);
            }
            _code = null; // single use: a second claim (or a replay) finds nothing
            decision = _decision = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending = new PendingClaim(WirelessDevices.CleanName(model), remote, _clock());
        }
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMilliseconds(ConfirmMs));
            using (timeout.Token.Register(() => decision.TrySetCanceled()))
            {
                var perms = await decision.Task;
                return perms is { } p ? (ClaimOutcome.Approved, p) : (ClaimOutcome.Rejected, WirelessPerm.None);
            }
        }
        catch (OperationCanceledException) { return (ClaimOutcome.TimedOut, WirelessPerm.None); }
        finally { lock (_lock) { if (ReferenceEquals(_decision, decision)) { _pending = null; _decision = null; } } }
    }
}

/// <summary>Failed authentications per remote address: too many in a minute are refused with 429 for the rest of the minute. Bounded.</summary>
internal sealed class WirelessLimiter(Func<long>? clock = null, int maxFailures = 10, long windowMs = 60_000)
{
    private readonly Func<long> _clock = clock ?? (() => Environment.TickCount64);
    private readonly ConcurrentDictionary<string, (long Start, int Count)> _fails = new();

    public bool Blocked(string key)
    {
        if (!_fails.TryGetValue(key, out var f)) return false;
        if (_clock() - f.Start > windowMs) { _fails.TryRemove(key, out _); return false; }
        return f.Count >= maxFailures;
    }

    public void Fail(string key)
    {
        var now = _clock();
        if (_fails.Count > 1024) foreach (var kv in _fails) if (now - kv.Value.Start > windowMs) _fails.TryRemove(kv.Key, out _);
        if (_fails.Count > 2048) return; // a flood of addresses: stop remembering rather than grow
        _fails.AddOrUpdate(key, (now, 1), (_, f) => now - f.Start > windowMs ? (now, 1) : (f.Start, f.Count + 1));
    }

    public void Reset(string key) => _fails.TryRemove(key, out _);
}

/// <summary>
/// Remembers the request id of every write per device for a few minutes: a repeated id (a retry after a lost answer, a
/// transport switch, a captured request) is refused instead of running the action twice. Bounded per device.
/// </summary>
internal sealed class WirelessReplayGuard(Func<long>? clock = null, int capacity = 512, long ttlMs = 5 * 60_000)
{
    private readonly Func<long> _clock = clock ?? (() => Environment.TickCount64);
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Queue<(string Id, long At)>> _seen = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _index = new(StringComparer.Ordinal);

    internal static bool ValidId(string? id) => id is { Length: >= 8 and <= 64 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>True the first time <paramref name="requestId"/> is seen for the device within the window.</summary>
    public bool TryAccept(string deviceId, string requestId)
    {
        if (!ValidId(requestId)) return false;
        lock (_lock)
        {
            var now = _clock();
            if (!_seen.TryGetValue(deviceId, out var queue)) { _seen[deviceId] = queue = new(); _index[deviceId] = []; }
            var index = _index[deviceId];
            while (queue.Count > 0 && (now - queue.Peek().At > ttlMs || queue.Count >= capacity)) index.Remove(queue.Dequeue().Id);
            if (!index.Add(requestId)) return false;
            queue.Enqueue((requestId, now));
            return true;
        }
    }

    public void Forget(string deviceId) { lock (_lock) { _seen.Remove(deviceId); _index.Remove(deviceId); } }
}

/// <summary>One live telemetry stream per device: a new one replaces the old (no duplicate subscriptions), and a revoked device loses its stream at once.</summary>
internal sealed class WirelessStreams
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, CancellationTokenSource> _open = new(StringComparer.Ordinal);

    public sealed class Slot(WirelessStreams owner, string device, CancellationTokenSource cts) : IDisposable
    {
        public CancellationToken Token => cts.Token;
        public void Dispose() => owner.Release(device, cts);
    }

    public Slot Acquire(string deviceId)
    {
        var cts = new CancellationTokenSource();
        lock (_lock)
        {
            if (_open.TryGetValue(deviceId, out var old)) old.Cancel();
            _open[deviceId] = cts;
        }
        return new Slot(this, deviceId, cts);
    }

    private void Release(string deviceId, CancellationTokenSource cts)
    {
        lock (_lock) { if (_open.TryGetValue(deviceId, out var cur) && ReferenceEquals(cur, cts)) _open.Remove(deviceId); }
        cts.Dispose();
    }

    public void CloseAll(string deviceId)
    {
        lock (_lock) { if (_open.Remove(deviceId, out var cts)) cts.Cancel(); }
    }

    public int Count { get { lock (_lock) return _open.Count; } }
}
