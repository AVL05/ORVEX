namespace PhoneBox.Agent;

/// <summary>
/// Remembers which adapters are counted, so that reading the byte counters every second does not list every interface of the
/// computer again. The list is built again when Windows reports an address or availability change (<see cref="Invalidate"/>),
/// when the chosen adapters change, when an adapter can no longer be read and, as a safety net, every <paramref name="maxAgeMs"/>.
/// Not thread-safe except for <see cref="Invalidate"/>: one sampling loop owns it.
/// </summary>
internal sealed class NetworkAdapterCache(
    Func<IReadOnlyList<string>, IReadOnlyList<(string Id, Func<(long Rx, long Tx)> Read)>> discover, Func<long> clockMs, long maxAgeMs)
{
    private IReadOnlyList<(string Id, Func<(long Rx, long Tx)> Read)> _adapters = [];
    private string[] _chosen = [];
    private long _at;
    private int _stale = 1;

    public void Invalidate() => Volatile.Write(ref _stale, 1);

    public Dictionary<string, (long Rx, long Tx)> Read(IReadOnlyList<string> chosen)
    {
        var now = clockMs();
        if (Interlocked.Exchange(ref _stale, 0) == 1 || now - _at >= maxAgeMs || !chosen.SequenceEqual(_chosen))
        {
            // a failed discovery leaves the list stale, so the next reading tries again
            try { _adapters = discover(chosen); }
            catch { Invalidate(); throw; }
            (_chosen, _at) = ([.. chosen], now);
        }
        var counters = new Dictionary<string, (long Rx, long Tx)>(_adapters.Count);
        foreach (var (id, read) in _adapters)
        {
            try { counters[id] = read(); }
            catch { Invalidate(); }
        }
        return counters;
    }
}
