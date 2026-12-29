using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

public class NetworkAdapterCacheTests
{
    private long _now, _rx;
    private int _discoveries;
    private bool _broken, _down;

    private NetworkAdapterCache Cache(long maxAge = 30_000) => new(
        chosen =>
        {
            _discoveries++;
            if (_down) throw new InvalidOperationException("no interfaces");
            return [("a", () => _broken ? throw new InvalidOperationException("gone") : (_rx, 0L))];
        },
        () => _now, maxAge);

    [Fact]
    public void CountersAreReadEveryTimeButTheListIsBuiltOnce()
    {
        var cache = Cache();
        _rx = 1; Assert.Equal(1, cache.Read([])["a"].Rx);
        _rx = 2; _now = 29_999; Assert.Equal(2, cache.Read([])["a"].Rx);
        Assert.Equal(1, _discoveries);
    }

    [Fact]
    public void AChangeTheAgeOrAnotherChoiceBuildsTheListAgain()
    {
        var cache = Cache();
        cache.Read([]);
        cache.Invalidate(); cache.Read([]);
        Assert.Equal(2, _discoveries);
        _now = 30_000; cache.Read([]);
        Assert.Equal(3, _discoveries);
        cache.Read(["Ethernet"]); cache.Read(["Ethernet"]);
        Assert.Equal(4, _discoveries);
    }

    [Fact]
    public void AnAdapterThatCannotBeReadIsLeftOutAndTheListIsBuiltAgain()
    {
        var cache = Cache();
        cache.Read([]);
        _broken = true;
        Assert.Empty(cache.Read([]));
        _broken = false;
        Assert.Single(cache.Read([]));
        Assert.Equal(2, _discoveries);
    }

    [Fact]
    public void AFailedDiscoveryIsTriedAgainOnTheNextReading()
    {
        var cache = Cache();
        _down = true;
        Assert.Throws<InvalidOperationException>(() => cache.Read([]));
        _down = false;
        Assert.Single(cache.Read([]));
    }

    [Fact]
    public void WithNoAgeTheListIsBuiltEveryTime()
    {
        var cache = Cache(maxAge: 0);
        cache.Read([]); cache.Read([]);
        Assert.Equal(2, _discoveries);
    }
}
