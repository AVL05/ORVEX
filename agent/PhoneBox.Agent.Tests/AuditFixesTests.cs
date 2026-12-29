using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using PhoneBox.Agent;

/// <summary>Independent audit of 91b779a: H2 (the local port knows who is calling) and M3 (wireless persistence fails closed).</summary>
public sealed class AuditFixesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pb-audit-fix-" + Guid.NewGuid().ToString("N"));

    public AuditFixesTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task TheCallerOfALoopbackConnectionIsIdentifiedByTheOperatingSystem()
    {
        if (!OperatingSystem.IsWindows()) return;
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
            using var served = await listener.AcceptTcpClientAsync();
            var clientPort = ((IPEndPoint)client.Client.LocalEndPoint!).Port;
            var serverPort = ((IPEndPoint)listener.LocalEndpoint).Port;
            Assert.True(LocalCaller.Check(clientPort, serverPort));
            Assert.False(LocalCaller.Check(clientPort == 1 ? 2 : 1, serverPort)); // no such connection: refused, never assumed
        }
        finally { listener.Stop(); }
    }

    [Fact]
    public void AProcessOfAnotherAccountOrNoProcessAtAllIsNotTheOwner()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.True(LocalCaller.SameUser(Environment.ProcessId));
        Assert.False(LocalCaller.SameUser(4));  // System
        Assert.False(LocalCaller.SameUser(0));
    }

    [Theory]
    [InlineData(false, 403)]
    [InlineData(true, 200)]
    public async Task TheLocalPortRefusesACallerThatIsNotTheOwnerWhateverItsHeadersSay(bool owner, int status)
    {
        var path = Path.Combine(_root, "config.json"); File.WriteAllText(path, "{}");
        var gate = new RequestGate(8765, ["http://127.0.0.1:8765"], new UsbLink(1, "pin") { Pilot = true }, null, new ConfigStore(path), _ => false,
            NullLogger.Instance, pilot: true, localCaller: _ => owner);
        var ctx = new DefaultHttpContext();
        ctx.Connection.LocalPort = 8765;
        ctx.Request.Method = "POST";
        ctx.Request.Path = "/api/jarvis/wireless/devices/perms";
        ctx.Request.Host = new HostString("127.0.0.1", 8765);
        ctx.Request.Headers.Origin = "http://127.0.0.1:8765";
        await gate.InvokeAsync(ctx, () => Task.CompletedTask);
        Assert.Equal(status, ctx.Response.StatusCode);
    }

    private string Devices => Path.Combine(_root, "devices.dat");
    private void BlockWrites() => Directory.CreateDirectory(Devices + ".tmp"); // the temporary file cannot be created

    [Fact]
    public void ARevocationThatCannotBeSavedNeverComesBackAfterARestart()
    {
        var store = new WirelessDevices(Devices);
        var (gone, goneToken) = store.Create("a", WirelessPerm.Media)!.Value;
        var (_, keptToken) = store.Create("b")!.Value;
        BlockWrites();
        Assert.False(store.Revoke(gone.Id));                        // reported, not hidden
        Assert.Null(store.Authenticate("Bearer " + goneToken));     // and applied at once
        var after = new WirelessDevices(Devices);                   // restart with the old file still on disk
        Assert.Null(after.Authenticate("Bearer " + goneToken));
        Assert.Null(after.Authenticate("Bearer " + keptToken));     // uncertain state: everyone pairs again
    }

    [Fact]
    public void APermissionRemovalThatCannotBeSavedDoesNotReturnAndAGrantThatCannotBeSavedIsNotGiven()
    {
        var store = new WirelessDevices(Devices);
        var (d, token) = store.Create("a", WirelessPerm.Media)!.Value;
        BlockWrites();
        Assert.False(store.SetPerms(d.Id, WirelessPerm.Media | WirelessPerm.Obs));
        Assert.Equal(WirelessPerm.Media, store.Authenticate("Bearer " + token)!.Perms);
        Assert.Null(store.Create("b"));
        Assert.False(store.SetPerms(d.Id, WirelessPerm.None));
        Assert.Equal(WirelessPerm.None, store.Authenticate("Bearer " + token)!.Perms);
        Assert.Null(new WirelessDevices(Devices).Authenticate("Bearer " + token));
    }

    [Fact]
    public void ACorruptDeviceFileTrustsNobody()
    {
        File.WriteAllBytes(Devices, [1, 2, 3]);
        Assert.Empty(new WirelessDevices(Devices).List());
    }

    [Fact]
    public void TurningWirelessOffStaysOffEvenWhenItCannotBeSaved()
    {
        var path = Path.Combine(_root, "wireless.json");
        var store = new WirelessSettingsStore(path);
        Assert.Null(store.Update(c => { c.Enabled = true; c.Interfaces = ["x"]; }));
        Directory.CreateDirectory(path + ".tmp");
        Assert.NotNull(store.Update(c => c.Enabled = false));
        Assert.False(store.Get().Enabled);
        Assert.False(new WirelessSettingsStore(path).Get().Enabled);
    }
}
