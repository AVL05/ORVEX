using Microsoft.AspNetCore.Http;
using Xunit;
using ORVEX.Agent;

namespace ORVEX.Agent.Tests;

public class DailyOperationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "orvex-daily-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    // ---- the stable tunnel port ----

    [Fact]
    public void TheTunnelPortIsSavedAndReusedAcrossRestarts()
    {
        var first = UsbLink.PersistentPort(_dir);
        Assert.InRange(first, 49152, 65000);
        Assert.Equal(first.ToString(), File.ReadAllText(Path.Combine(_dir, "usb-port.txt")).Trim());
        Assert.Equal(first, UsbLink.PersistentPort(_dir));
        Assert.Equal(first, UsbLink.PersistentPort(_dir));
    }

    [Fact]
    public void ASavedPortThatAnotherProgramHoldsIsReplacedNotShared()
    {
        var first = UsbLink.PersistentPort(_dir);
        using var holder = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, first) { ExclusiveAddressUse = true };
        holder.Start();
        var second = UsbLink.PersistentPort(_dir);
        Assert.NotEqual(first, second);
        Assert.Equal(second.ToString(), File.ReadAllText(Path.Combine(_dir, "usb-port.txt")).Trim());
    }

    [Theory]
    [InlineData("80")] [InlineData("not a number")] [InlineData("70000")] [InlineData("")]
    public void ABadSavedPortIsIgnored(string text)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "usb-port.txt"), text);
        Assert.InRange(UsbLink.PersistentPort(_dir), 49152, 65000);
    }

    // ---- adoption: only an identical rule, only with a stable port ----

    [Theory]
    [InlineData(true, "tcp:50000", "tcp:50000", true)]    // the same rule as the one this agent would create
    [InlineData(true, "tcp:50001", "tcp:50000", false)]   // another target: foreign, left alone
    [InlineData(true, null, "tcp:50000", false)]          // no rule: created, not adopted
    [InlineData(false, "tcp:50000", "tcp:50000", false)]  // a random port is never adopted
    [InlineData(true, "tcp:8765", "tcp:50000", false)]
    public void OnlyAnIdenticalRuleIsAdopted(bool stable, string? current, string own, bool adopt) =>
        Assert.Equal(adopt, AdbReverse.CanAdopt(stable, current, own));

    // ---- Windows startup ----

    [Fact]
    public void TheStartupShortcutCarriesOnlyTheConfigPath()
    {
        Assert.Equal("", Autostart.ShortcutArguments(["--port", "9000"]));
        Assert.Equal("", Autostart.ShortcutArguments(["--config"]));
        Assert.Equal("", Autostart.ShortcutArguments(["--config", "a\"b.json"]));
        var one = Autostart.ShortcutArguments(["--config", "C:\\x\\config.json"]);
        Assert.Equal("--config \"C:\\x\\config.json\"", one);
    }

    // ---- the adb server: a known local adb.exe, nothing else ----

    [Fact]
    public void OnlyAKnownAdbExeIsUsedToStartAServer()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Android", "Sdk", "platform-tools"));
        var sdk = Path.Combine(_dir, "Android", "Sdk", "platform-tools", "adb.exe");
        Assert.Null(AdbServerStarter.TrustedAdb(null, _dir));                 // not there yet
        File.WriteAllText(sdk, "x");
        Assert.Equal(sdk, AdbServerStarter.TrustedAdb(null, _dir));
        Assert.Equal(sdk, AdbServerStarter.TrustedAdb(sdk, _dir));
        var other = Path.Combine(_dir, "tool.exe"); File.WriteAllText(other, "x");
        Assert.Null(AdbServerStarter.TrustedAdb(other, _dir));                // any other program is refused
        Assert.Null(AdbServerStarter.TrustedAdb(@"adb.exe", _dir));           // a relative name could be found anywhere
        Assert.Null(AdbServerStarter.TrustedAdb("\\\\server\\share\\adb.exe", _dir)); // not local
    }

    [Fact]
    public void AnExistingServerIsNeverStartedOver()
    {
        using var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        server.Start();
        var port = ((System.Net.IPEndPoint)server.LocalEndpoint).Port;
        Assert.True(AdbServerStarter.Listening(port));
        // StartAsync returns at once, without running the executable it is given
        var ran = AdbServerStarter.StartAsync(Path.Combine(_dir, "adb.exe"), port, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, CancellationToken.None).GetAwaiter().GetResult();
        Assert.True(ran);
    }

    // ---- the local page: loopback only, never over USB ----

    [Theory]
    [InlineData("GET", "/orvex")] [InlineData("GET", "/jarvis")] [InlineData("GET", "/api/jarvis/status")] [InlineData("GET", "/api/orvex/status")] [InlineData("GET", "/api/orvex/diagnostics")]
    [InlineData("POST", "/api/orvex/startup")] [InlineData("POST", "/api/orvex/media-controls")] [InlineData("POST", "/api/orvex/identity")] [InlineData("POST", "/api/orvex/approvals")] [InlineData("POST", "/api/orvex/hooks")] [InlineData("POST", "/api/orvex/obs")] [InlineData("POST", "/api/orvex/reconnect")] [InlineData("POST", "/api/orvex/deck")]
    public void TheTabletCannotReachTheLocalManagementPage(string method, string path) =>
        Assert.False(PilotProfile.PhoneAllowed(method, new PathString(path)));

    [Theory]
    [InlineData("ws://127.0.0.1:4455", true)] [InlineData("ws://localhost:4455", true)] [InlineData("ws://[::1]:4455", true)] [InlineData("wss://127.0.0.1:4455", true)]
    [InlineData("ws://192.168.1.5:4455", false)] [InlineData("ws://example.com:4455", false)] [InlineData("http://127.0.0.1:4455", false)]
    [InlineData("ws://user:pw@127.0.0.1:4455", false)] [InlineData("ws://127.0.0.1:4455/x?y=1", false)] [InlineData("", false)] [InlineData(null, false)]
    public void ObsIsOnlyEverReachedOnThisComputer(string? url, bool ok) => Assert.Equal(ok, OrvexLocal.LocalObsUrl(url));
}
