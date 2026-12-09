using Xunit;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;

namespace PhoneBox.Agent.Tests;

public class GamingTests
{
    // 60 fps for 10 s, one frame per 16.67 ms, with a stutter of 100 ms in the middle
    private static FrameStats Steady(int seconds = 10, double ms = 1000.0 / 60)
    {
        var s = new FrameStats(); double t = 1_000_000;
        for (var i = 0; i < seconds * 60; i++) { s.Add((long)t, ms); t += ms; }
        return s;
    }

    [Fact]
    public void SteadyFramesGiveTheirFpsAndNoFakeLows()
    {
        var s = Steady();
        var now = 1_000_000 + 10_000;
        var n = s.Now(now);
        Assert.InRange(n.Fps!.Value, 58, 61);
        Assert.InRange(n.Avg!.Value, 58, 61);
        Assert.InRange(n.Low1!.Value, 59, 61);       // all frames equal: the 1% low is the average
        Assert.InRange(n.FrameMs!.Value, 16.5, 16.9);
        Assert.InRange(n.P99!.Value, 16.5, 16.9);
    }

    [Fact]
    public void TheOnePercentLowIsTheMeanOfTheSlowestOnePercent()
    {
        var s = new FrameStats();
        long t = 1_000_000;
        for (var i = 0; i < 980; i++) { s.Add(t, 10); t += 10; }   // 980 frames of 10 ms
        for (var i = 0; i < 20; i++) { s.Add(t, 50); t += 50; }    // 20 frames of 50 ms: the slowest 2% of 1000
        var n = s.Now(t);
        Assert.Equal(20.0, n.Low1!.Value, 3);                      // 1000 / 50
        Assert.Equal(50.0, n.P99!.Value, 3);
    }

    [Fact]
    public void BelowOneHundredFramesThereIsNoOnePercentLow()
    {
        var s = new FrameStats();
        for (var i = 0; i < 50; i++) s.Add(1_000_000 + i * 16, 16);
        Assert.Null(s.Now(1_000_900).Low1);
        Assert.NotNull(s.Now(1_000_900).Fps);
    }

    [Fact]
    public void TheWindowAndTheHistoryAreBounded()
    {
        var s = new FrameStats();
        long t = 0;
        for (var i = 0; i < 200_000; i++) { s.Add(t, 5); t += 5; }   // 1000 s of 200 fps
        var n = s.Now(t);
        Assert.InRange(n.Avg!.Value, 190, 210);
        var h = s.History(t);
        Assert.Equal(FrameStats.HistorySeconds, h.Count);
        Assert.All(h, p => Assert.InRange(p.Fps!.Value, 195, 205));
    }

    [Fact]
    public void ASilentSecondIsAGapNotAZero()
    {
        var s = new FrameStats();
        for (var i = 0; i < 60; i++) s.Add(5_000 + i * 16, 16);
        s.Add(9_100, 16);
        var h = s.History(10_500);
        Assert.Contains(h, p => p.Fps is null);
    }

    [Fact]
    public void NonsenseFrameTimesAreIgnored()
    {
        var s = new FrameStats();
        s.Add(1000, 0); s.Add(1001, -3); s.Add(1002, double.NaN); s.Add(1003, 99_999);
        Assert.False(s.Any);
    }

    [Fact]
    public void PresentMonCsvIsReadByColumnName()
    {
        var csv = new PresentMonCsv();
        Assert.False(csv.TryFrame("game.exe,1,2", out string _, out _));
        Assert.True(csv.TryHeader("Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,AllowsTearing,PresentMode,FrameType,CPUStartTime,MsBetweenSimulationStart,MsBetweenPresents,MsBetweenDisplayChange"));
        Assert.True(csv.TryFrame("eldenring.exe,4242,0x1,DXGI,0,0,1,Hardware: Independent Flip,Application,1.5,NA,6.94,7.1", out string app, out var ms));
        Assert.Equal("eldenring.exe", app);
        Assert.Equal(6.94, ms, 2);
        Assert.False(csv.TryFrame("eldenring.exe,4242,0x1", out string _, out _));          // a short line
        Assert.False(csv.TryFrame("a.exe,1,x,y,0,0,1,m,t,1,NA,NA,NA", out string _, out _)); // "NA" is not a frame time
        Assert.False(new PresentMonCsv().TryHeader("some,other,header"));
    }

    private PilotApi Api(GamingSnapshot? g)
    {
        var cfg = Path.Combine(Path.GetTempPath(), "pb-gaming-" + Guid.NewGuid().ToString("N") + ".json"); File.WriteAllText(cfg, "{}");
        var store = new ConfigStore(cfg);
        var usb = new UsbLink(UsbLink.FreeLoopbackPort(), "pin") { Pilot = true };
        return new PilotApi(new PilotSources(() => null, () => [], () => [], () => store.Get(), () => "v", () => (0, 0), g is null ? null : () => g),
            new RequestGate(1, [], usb, null, store, _ => false, NullLogger.Instance, pilot: true), 1);
    }

    [Fact]
    public void TheGamingDtoCarriesAggregatesAndAnAliasOnly()
    {
        var snap = new GamingSnapshot("capturing", new string('x', 90), 1_700_000_000_000, 143.2, 140.1, 98.7, 6.98, 11.2, [new GamingPoint(140, 7.1, 12.3)]);
        var json = JsonSerializer.Serialize(Api(snap).Gaming(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"state\":\"capturing\"", json);
        Assert.Contains("\"metric\":\"presented\"", json);
        Assert.Contains("\"fps1Low\":98.7", json);
        Assert.Equal(48, JsonDocument.Parse(json).RootElement.GetProperty("game").GetString()!.Length); // the name is clipped
        foreach (var bad in new[] { "path", "cmd", "args", "pid", "exe\\" }) Assert.DoesNotContain(bad, json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WithoutAMonitorTheStateIsUnsupportedNotMadeUp()
    {
        var d = Api(null).Gaming();
        Assert.Equal("unsupported", d.State);
        Assert.Null(d.Fps);
        Assert.Empty(d.History);
    }
}
