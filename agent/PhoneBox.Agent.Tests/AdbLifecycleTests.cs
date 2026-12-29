using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// Phase 02B.4: the pilot talks to ONE adb server over the host protocol (never the adb command line), keeps only rules it
/// created, creates them with no-rebind, never kills or replaces a server, and never starts PhoneMic. A fake adb server on
/// a loopback port stands in for the real one; a fake adb.cmd/sh next to it proves that the command line is never run.
/// </summary>
[Collection("adb session")]
public sealed class AdbLifecycleTests : IDisposable
{
    private const string Tablet = "5200401af4d2b465";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "phonebox-life-" + Guid.NewGuid().ToString("N"));
    private readonly List<FakeAdbServer> _servers = [];
    public AdbLifecycleTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { foreach (var s in _servers) s.Dispose(); try { Directory.Delete(_dir, true); } catch { } }

    /// <summary>Just enough of the adb server: host queries, track-devices, transport selection and a few device services.</summary>
    private sealed class FakeAdbServer : IDisposable
    {
        private TcpListener _listener;
        private readonly List<TcpClient> _clients = [];
        public int Port { get; private set; }
        public List<string> Rows = [$"{Tablet}       device product:p model:m device:d transport_id:2"];
        public string? UsbSerial = Tablet;
        public Dictionary<string, string> SerialById = new() { ["2"] = Tablet };
        public Dictionary<string, List<string>> Rules = new() { ["2"] = [] };
        public bool HangAll;
        public Action<string>? BeforeForward; // runs with the transport id after the list was answered, before the forward is applied
        public List<string> Log = [];
        /// <summary>The "process" that owns this server; a replacement is another one, even on the same port with the same ids.</summary>
        public int Pid = 1000;
        public Action? OwnerQuery; // runs whenever the pilot asks who owns a connection (before it may send anything on it)

        public FakeAdbServer(int port = 0)
        {
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = AcceptLoop(_listener);
        }

        /// <summary>The server dies: its listener and every connection (the device tracker included) close.</summary>
        public void Kill()
        {
            _listener.Stop();
            lock (_clients) { foreach (var c in _clients) c.Dispose(); _clients.Clear(); }
        }

        public void Restart() { Pid++; _listener = new TcpListener(IPAddress.Loopback, Port); _listener.Start(); _ = AcceptLoop(_listener); }
        public void Dispose() => Kill();

        private async Task AcceptLoop(TcpListener listener)
        {
            try { while (true) { var c = await listener.AcceptTcpClientAsync(); lock (_clients) _clients.Add(c); _ = Handle(c); } }
            catch (Exception) { }
        }

        private static byte[] Frame(string text) => Encoding.ASCII.GetBytes(Encoding.UTF8.GetByteCount(text).ToString("x4") + text);
        private static async Task<string> ReadService(NetworkStream s)
        {
            var h = new byte[4]; await s.ReadExactlyAsync(h);
            var b = new byte[Convert.ToInt32(Encoding.ASCII.GetString(h), 16)]; await s.ReadExactlyAsync(b);
            return Encoding.UTF8.GetString(b);
        }
        private static Task Send(NetworkStream s, string text) => s.WriteAsync(Encoding.ASCII.GetBytes(text)).AsTask();
        private string Devices() => "\n".Replace("\n", "") + string.Join("\n", Rows) + "\n";

        private async Task Handle(TcpClient client)
        {
            try
            {
                var s = client.GetStream();
                var service = await ReadService(s);
                if (HangAll) { await Task.Delay(Timeout.Infinite); }
                lock (Log) Log.Add(service);
                if (service == "host:track-devices-l") { await Send(s, "OKAY"); await s.WriteAsync(Frame(Devices())); await Task.Delay(Timeout.Infinite); return; }
                if (service == "host:devices-l") { await Send(s, "OKAY"); await s.WriteAsync(Frame(Devices())); return; }
                if (service == "host-usb:get-serialno")
                {
                    if (UsbSerial is null) { await Send(s, "FAIL"); await s.WriteAsync(Frame("more than one device/emulator")); return; }
                    await Send(s, "OKAY"); await s.WriteAsync(Frame(UsbSerial)); return;
                }
                if (service.StartsWith("host-transport-id:", StringComparison.Ordinal))
                {
                    var parts = service.Split(':'); // host-transport-id:N:get-serialno
                    if (!SerialById.TryGetValue(parts[1], out var serial)) { await Send(s, "FAIL"); await s.WriteAsync(Frame($"no device with transport id '{parts[1]}'")); return; }
                    await Send(s, "OKAY"); await s.WriteAsync(Frame(parts[2] == "get-state" ? "device" : serial)); return;
                }
                if (service.StartsWith("host:transport-id:", StringComparison.Ordinal))
                {
                    var id = service["host:transport-id:".Length..];
                    if (!SerialById.ContainsKey(id)) { await Send(s, "FAIL"); await s.WriteAsync(Frame($"no device with transport id '{id}'")); return; }
                    await Send(s, "OKAY");
                    var device = await ReadService(s);
                    lock (Log) Log.Add($"[{id}] {device}");
                    await Send(s, "OKAY");
                    var rules = Rules.TryGetValue(id, out var r) ? r : Rules[id] = [];
                    if (device == "reverse:list-forward") { await s.WriteAsync(Frame(string.Concat(rules.Select(x => "UsbFfs " + x + "\n")))); BeforeForward?.Invoke(id); return; }
                    if (device.StartsWith("reverse:forward:norebind:", StringComparison.Ordinal))
                    {
                        var spec = device["reverse:forward:norebind:".Length..].Split(';'); // remote;local
                        if (rules.Any(x => x.StartsWith(spec[0] + " ", StringComparison.Ordinal))) { await Send(s, "FAIL"); await s.WriteAsync(Frame("cannot rebind existing socket")); return; }
                        rules.Add(spec[0] + " " + spec[1]); await Send(s, "OKAY"); return;
                    }
                    if (device.StartsWith("reverse:killforward:", StringComparison.Ordinal))
                    {
                        var remote = device["reverse:killforward:".Length..];
                        rules.RemoveAll(x => x.StartsWith(remote + " ", StringComparison.Ordinal)); await Send(s, "OKAY"); return;
                    }
                    if (device.StartsWith("shell:getprop", StringComparison.Ordinal)) { await Send(s, "32\n"); return; }
                    if (device.StartsWith("shell:pm path", StringComparison.Ordinal)) { await Send(s, "package:/data/app/base.apk\n"); return; }
                    return;
                }
            }
            catch (Exception) { }
            finally { client.Dispose(); } // every service but the device tracker ends by closing the connection
        }

        public string[] Services { get { lock (Log) return Log.ToArray(); } }
    }

    private FakeAdbServer Server()
    {
        var s = new FakeAdbServer();
        _servers.Add(s);
        return s;
    }

    private string _adbPath = "";

    private sealed class ListLog : ILogger<AdbReverse>
    {
        public readonly List<string> Lines = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception) + (exception is null ? "" : " :: " + exception.Message));
    }
    private readonly ListLog _log = new();
    private string Said => string.Join(" | ", _log.Lines);

    /// <summary>A fake adb command line that logs every call: the pilot must never run it.</summary>
    private string CommandLine()
    {
        if (OperatingSystem.IsWindows())
        {
            var cmd = Path.Combine(_dir, "adb.cmd");
            File.WriteAllText(cmd, "@echo off\r\n>>\"%~dp0calls.log\" echo %*\r\nexit /b 0\r\n");
            return cmd;
        }
        var sh = Path.Combine(_dir, "adb");
        File.WriteAllText(sh, "#!/bin/sh\necho \"$*\" >> \"$(dirname \"$0\")/calls.log\"\nexit 0\n");
        File.SetUnixFileMode(sh, (UnixFileMode)0b111_101_101);
        return sh;
    }

    private bool CommandLineRan => File.Exists(Path.Combine(_dir, "calls.log"));

    private static Func<int, int, int?> Owner(FakeAdbServer server) => (_, _) => { server.OwnerQuery?.Invoke(); return server.Pid; };

    // startAdbServer is off: with an Android SDK installed the pilot would otherwise start a real adb.exe on the fake's port
    private AdbReverse Agent(FakeAdbServer server, string? json = null, bool pilot = true)
    {
        _adbPath = CommandLine();
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new { adbPath = _adbPath, pilotControls = new { startAdbServer = false }, display = new { homeScreen = true, keepAwake = true, openOnConnect = true } }));
        return new AdbReverse(new ConfigStore(path), _log)
        {
            Pilot = pilot, Windows = true, WindowsAdbDevices = () => [new UsbAdbDevice("04E8", "6860", Tablet.ToUpperInvariant())],
            ServerPort = () => server.Port, TcpOwner = Owner(server), ServerTimeout = TimeSpan.FromMilliseconds(800), StopBudget = TimeSpan.FromSeconds(20),
        };
    }

    private static Task Pass(AdbReverse adb) =>
        (Task)typeof(AdbReverse).GetMethod("Ensure", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(adb, [CancellationToken.None])!;

    private Task<string> Send(AdbReverse adb, params string[] args) =>
        (Task<string>)typeof(AdbReverse).GetMethod("AdbOn", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(adb, [_adbPath, args, CancellationToken.None, false])!;

    private static string[] Rules(FakeAdbServer s, string id = "2") => s.Rules[id].ToArray();

    [Theory]
    [InlineData(0, true, 0)]   // no device on the bus: no server is started
    [InlineData(1, true, 1)]
    [InlineData(1, false, 0)]  // switched off
    public async Task AnAdbServerIsStartedOnlyForAPluggedInDeviceAndOnlyWhenAllowed(int devices, bool allowed, int expected)
    {
        var free = new TcpListener(IPAddress.Loopback, 0);
        free.Start();
        var port = ((IPEndPoint)free.LocalEndpoint).Port;
        free.Stop();
        Directory.CreateDirectory(Path.Combine(_dir, "tools"));
        var exe = Path.Combine(_dir, "tools", "adb.exe");
        File.WriteAllText(exe, ""); // found by TrustedAdb, never run: StartServer stands in
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new { pilotControls = new { startAdbServer = allowed, adbPath = exe } }));
        var started = 0;
        using var adb = new AdbReverse(new ConfigStore(path), _log)
        {
            Pilot = true, Windows = true, ServerPort = () => port, ServerTimeout = TimeSpan.FromMilliseconds(800),
            WindowsAdbDevices = () => devices == 0 ? [] : [new UsbAdbDevice("04E8", "6860", Tablet.ToUpperInvariant())],
            StartServer = (_, _, _) => { started++; return Task.FromResult(false); },
        };
        await Pass(adb);
        Assert.Equal(expected, started);
    }

    // ---------------- Task 2: reverse mappings ----------------

    [Fact]
    public async Task ASuccessfulRoundCreatesItsOwnRuleWithNoRebindAndRunsNoCommandLine()
    {
        var server = Server();
        using var adb = Agent(server);
        await Pass(adb);
        Assert.True(Tablet == adb.Devices, Said);
        Assert.Equal(["tcp:8765 tcp:8765"], Rules(server));
        Assert.Contains("[2] reverse:forward:norebind:tcp:8765;tcp:8765", server.Services);
        Assert.DoesNotContain(server.Services, x => x.Contains("reverse:forward:tcp") || x.Contains("input keyevent") || x.Contains("settings") || x.Contains("set-home") || x.Contains("am start"));
        Assert.False(CommandLineRan);
        await Pass(adb); // the next round recognizes its own rule and does nothing more
        Assert.Single(server.Services, x => x.StartsWith("[2] reverse:forward", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("tcp:8765 tcp:5555")] // conflicting: another application's destination
    [InlineData("tcp:8765 tcp:8765")] // same destination as ours, but not created by this session: matching alone is not ownership
    public async Task AnExistingMappingNotCreatedByThisSessionIsNeverReplacedNorRemoved(string existing)
    {
        var server = Server();
        server.Rules["2"].Add(existing);
        using var adb = Agent(server);
        await Pass(adb);
        Assert.Equal([existing], Rules(server));
        Assert.DoesNotContain(server.Services, x => x.Contains("reverse:forward") || x.Contains("killforward"));
        await adb.RemoveOwnRulesAsync(CancellationToken.None); // stopping must not take a foreign rule off
        Assert.Equal([existing], Rules(server));
        Assert.DoesNotContain(server.Services, x => x.Contains("killforward"));
        Assert.False(CommandLineRan);
    }

    [Fact]
    public async Task AMappingCreatedBetweenTheCheckAndTheCreationIsNotOverwrittenAndNotClaimed()
    {
        var server = Server();
        server.BeforeForward = id => server.Rules[id].Add("tcp:8765 tcp:9999"); // somebody wins the race right after the list
        using var adb = Agent(server);
        await Pass(adb);
        Assert.Equal(["tcp:8765 tcp:9999"], Rules(server)); // adbd refused to rebind it
        Assert.Contains("[2] reverse:forward:norebind:tcp:8765;tcp:8765", server.Services);
        await adb.RemoveOwnRulesAsync(CancellationToken.None);
        Assert.Equal(["tcp:8765 tcp:9999"], Rules(server)); // never claimed, never removed
        Assert.DoesNotContain(server.Services, x => x.Contains("killforward"));
    }

    [Fact]
    public async Task StoppingLeavesTheRuleItCreatedInPlaceAndSendsNothing()
    {
        var server = Server();
        using var adb = Agent(server);
        await Pass(adb);
        Assert.Equal(["tcp:8765 tcp:8765"], Rules(server));
        server.Log.Clear();
        await adb.RemoveOwnRulesAsync(CancellationToken.None);
        await adb.StopAsync(CancellationToken.None);
        Assert.Equal(["tcp:8765 tcp:8765"], Rules(server)); // orphaned on purpose: adb has no compare-and-delete
        Assert.Empty(server.Services);                       // not even a list: nothing is sent while stopping
        Assert.Contains("stays on the tablet", Said);

        // somebody replaced it in the meantime: still nothing is sent
        var other = Server();
        using var adb2 = Agent(other);
        await Pass(adb2);
        other.Rules["2"].Clear(); other.Rules["2"].Add("tcp:8765 tcp:7777");
        other.Log.Clear();
        await adb2.RemoveOwnRulesAsync(CancellationToken.None);
        Assert.Equal(["tcp:8765 tcp:7777"], Rules(other));
        Assert.Empty(other.Services);
    }

    private static bool Removal(string s) => s.Contains("killforward", StringComparison.Ordinal) || s.Contains("--remove", StringComparison.Ordinal);

    [Theory]
    [InlineData("stop")]
    [InlineData("cancelled-stop")]
    [InlineData("usb-unplugged")]
    [InlineData("transport-changed")]
    [InlineData("server-replaced")]
    [InlineData("server-lost")]
    [InlineData("phone-now-ignored")]
    [InlineData("failed-provisioning")]
    [InlineData("mapping-replaced-concurrently")]
    [InlineData("exception-during-round")]
    public async Task NoPilotLifecycleConditionEverSendsAReverseRemoval(string condition)
    {
        var server = Server();
        using var adb = Agent(server);
        if (condition == "failed-provisioning") server.BeforeForward = id => server.Rules[id].Add("tcp:8765 tcp:9999");
        await Pass(adb);
        switch (condition)
        {
            case "usb-unplugged": server.Rows = []; server.SerialById.Clear(); await Pass(adb); break;
            case "transport-changed":
                server.Rows = [$"{Tablet}       device product:p model:m device:d transport_id:5"];
                server.SerialById = new() { ["5"] = Tablet }; server.Rules["5"] = []; await Pass(adb); break;
            case "server-replaced": server.Kill(); server.Restart(); await Pass(adb); await Pass(adb); break;
            case "server-lost": server.Kill(); await Pass(adb); await Pass(adb); break;
            case "phone-now-ignored":
                File.WriteAllText(Path.Combine(_dir, "config.json"), System.Text.Json.JsonSerializer.Serialize(new { adbPath = _adbPath, pilotControls = new { startAdbServer = false }, ignoredDeviceSerials = new[] { Tablet } }));
                await Task.Delay(50); await Pass(adb); break;
            case "mapping-replaced-concurrently": server.Rules["2"].Clear(); server.Rules["2"].Add("tcp:8765 tcp:7777"); await Pass(adb); break;
            case "exception-during-round": server.OwnerQuery = () => throw new IOException("boom"); await Pass(adb); break;
        }
        using var cancelled = new CancellationTokenSource();
        if (condition == "cancelled-stop") cancelled.Cancel();
        await adb.RemoveOwnRulesAsync(cancelled.Token);
        try { await adb.StopAsync(cancelled.Token); } catch (OperationCanceledException) { }
        Assert.DoesNotContain(server.Services, Removal);
        Assert.False(CommandLineRan);
    }

    [Fact]
    public async Task ReverseRemovalIsNotInTheAdbOnAllowListAtAll()
    {
        var server = Server();
        using var adb = Agent(server);
        await Pass(adb);
        server.Log.Clear();
        foreach (var args in new[]
        {
            new[] { "-s", Tablet, "reverse", "--remove", "tcp:8765" },
            new[] { "-s", Tablet, "reverse", "--remove-all" },
            new[] { "-s", Tablet, "reverse", "--killforward", "tcp:8765" },
        })
            await Assert.ThrowsAsync<IOException>(() => Send(adb, args));
        Assert.Empty(server.Services);
        Assert.Equal(["tcp:8765 tcp:8765"], Rules(server));
    }

    [Fact]
    public async Task ANewServerOrANewTransportNeverInheritsOwnership()
    {
        // server replaced: same port, same serial and even the same transport id, but a different instance
        var server = Server();
        using var adb = Agent(server);
        await Pass(adb);
        server.Kill();
        server.Rules["2"].Clear(); server.Rules["2"].Add("tcp:8765 tcp:8765"); // the replacement server's phone has a rule equal to ours
        server.Restart();
        server.Log.Clear();
        await Pass(adb); // sees the old connection dead, drops everything
        await Pass(adb); // connects to the new instance and verifies from scratch
        Assert.Equal(["tcp:8765 tcp:8765"], Rules(server));
        Assert.DoesNotContain(server.Services, x => x.StartsWith("[2] reverse:forward", StringComparison.Ordinal)); // treated as foreign
        await adb.RemoveOwnRulesAsync(CancellationToken.None);
        Assert.DoesNotContain(server.Services, x => x.Contains("killforward"));
        Assert.Equal(["tcp:8765 tcp:8765"], Rules(server));

        // transport changed (the tablet was replugged): the old rule belonged to the old transport
        var second = Server();
        using var adb2 = Agent(second);
        await Pass(adb2);
        second.Rows = [$"{Tablet}       device product:p model:m device:d transport_id:5"];
        second.SerialById = new() { ["5"] = Tablet };
        second.Rules["5"] = [];
        await Pass(adb2);
        Assert.Equal(["tcp:8765 tcp:8765"], Rules(second, "5")); // created anew on the new transport
        Assert.Equal(["tcp:8765 tcp:8765"], Rules(second, "2")); // the old transport's rule is untouched
        await adb2.RemoveOwnRulesAsync(CancellationToken.None);
        Assert.Equal(["tcp:8765 tcp:8765"], Rules(second, "5")); // left in place (see StoppingLeavesTheRule…)
        Assert.Equal(["tcp:8765 tcp:8765"], Rules(second, "2"));
        Assert.DoesNotContain(second.Services, Removal);
    }

    // ---------------- 02B.5: the operation socket is tied to the server process that was verified ----------------

    private async Task<AdbServerLink> Link(FakeAdbServer server, Func<int, int, int?>? owner = null) =>
        await AdbServerLink.ConnectAsync(server.Port, TimeSpan.FromMilliseconds(800), owner ?? Owner(server), CancellationToken.None);

    [Theory]
    [InlineData("reverse:killforward:tcp:8765")]
    [InlineData("reverse:killforward-all")]
    [InlineData("reverse:forward:tcp:8765;tcp:8765")]            // may replace a rule
    [InlineData("reverse:forward:norebind:tcp:8765;localabstract:x")]
    [InlineData("shell:input keyevent KEYCODE_SLEEP")]
    [InlineData("shell:content insert --uri x --bind fp:s:AB;rm")]
    [InlineData("host:kill")]
    [InlineData("host:transport-id:2")]
    public async Task TheProtocolRefusesEverythingOutsideItsAllowListNamelyAnyReverseRemoval(string service)
    {
        var server = Server();
        using var link = await Link(server);
        server.Log.Clear();
        await Assert.ThrowsAsync<IOException>(() => link.DeviceAsync("2", service, AdbServerLink.Answer.Status, CancellationToken.None));
        await Assert.ThrowsAsync<IOException>(() => link.HostAsync(service, CancellationToken.None));
        await Assert.ThrowsAsync<IOException>(() => link.DeviceAsync("2;x", "reverse:list-forward", AdbServerLink.Answer.Prefixed, CancellationToken.None));
        Assert.Empty(server.Services);
        Assert.True(link.Alive);
    }

    [Fact]
    public async Task AllowedServicesStillGoThrough()
    {
        var server = Server();
        using var link = await Link(server);
        Assert.Contains("transport_id:2", await link.HostAsync("host:devices-l", CancellationToken.None));
        await link.DeviceAsync("2", "reverse:forward:norebind:tcp:8765;tcp:8765", AdbServerLink.Answer.Status, CancellationToken.None);
        Assert.Contains("tcp:8765", await link.DeviceAsync("2", "reverse:list-forward", AdbServerLink.Answer.Prefixed, CancellationToken.None));
    }

    [Fact]
    public async Task AServerReplacedBeforeTheOperationSocketOpensGetsNothingNotEvenTheTransportSelection()
    {
        var server = Server();
        using var link = await Link(server);
        server.Log.Clear();
        server.Pid++; // another process now answers on the port, numbering its phone 2 as well
        await Assert.ThrowsAsync<IOException>(() => link.DeviceAsync("2", "reverse:forward:norebind:tcp:8765;tcp:8765", AdbServerLink.Answer.Status, CancellationToken.None));
        Assert.Empty(Rules(server));
        Assert.DoesNotContain(server.Services, x => x.StartsWith("host:transport-id", StringComparison.Ordinal) || x.StartsWith("[", StringComparison.Ordinal));
        Assert.False(link.Alive);
    }

    [Fact]
    public async Task AServerReplacedBetweenConnectingAndSendingTheServiceGetsNothing()
    {
        var server = Server();
        using var link = await Link(server);
        server.Log.Clear();
        server.OwnerQuery = () => server.Pid++; // the swap happens while the operation socket is being checked
        await Assert.ThrowsAsync<IOException>(() => link.DeviceAsync("2", "reverse:forward:norebind:tcp:8765;tcp:8765", AdbServerLink.Answer.Status, CancellationToken.None));
        Assert.Empty(server.Services);
        Assert.Empty(Rules(server));
    }

    [Fact]
    public async Task AReusedTransportIdOnAReplacedServerIsNotTheSamePhone()
    {
        var server = Server();
        using var link = await Link(server);
        server.Kill(); server.Rules["2"].Clear(); server.Restart(); // same port, same transport id 2, same serial
        server.Log.Clear();
        await Assert.ThrowsAsync<IOException>(() => link.DeviceAsync("2", "reverse:forward:norebind:tcp:8765;tcp:8765", AdbServerLink.Answer.Status, CancellationToken.None));
        Assert.Empty(server.Services);
    }

    [Fact]
    public async Task TheOwnerQuestionIsAboutTheServerEndOfEachConnection()
    {
        var server = Server();
        var asked = new List<(int Server, int Client)>();
        using var link = await Link(server, (sp, cp) => { asked.Add((sp, cp)); return server.Pid; });
        await link.HostAsync("host:devices-l", CancellationToken.None);
        Assert.All(asked, a => Assert.Equal(server.Port, a.Server)); // the question is about the server end of the connection
        Assert.Equal(2, asked.Select(a => a.Client).Distinct().Count()); // observer and operation socket are different connections
    }

    [Fact]
    public async Task ALostObserverConnectionRefusesEveryLaterWriteEvenIfSomethingAnswersAgain()
    {
        var server = Server();
        using var link = await Link(server);
        server.Kill(); server.Restart(); // the tracker is gone; the same port answers again (pid changed by Restart, undo it)
        server.Pid--;
        await Task.Delay(200);
        server.Log.Clear();
        await Assert.ThrowsAsync<IOException>(() => link.DeviceAsync("2", "reverse:forward:norebind:tcp:8765;tcp:8765", AdbServerLink.Answer.Status, CancellationToken.None));
        Assert.Empty(server.Services);
        Assert.False(link.Alive);
    }

    [Fact]
    public async Task AfterAnInvalidationEveryWriteIsRefusedWithoutTouchingTheServer()
    {
        var server = Server();
        using var link = await Link(server);
        server.Pid++;
        await Assert.ThrowsAsync<IOException>(() => link.HostAsync("host:devices-l", CancellationToken.None));
        server.Pid--; // even if the old process were back, this link is finished: a new one must verify from scratch
        server.Log.Clear();
        foreach (var service in new[] { "reverse:forward:norebind:tcp:8765;tcp:8765", "reverse:list-forward" })
            await Assert.ThrowsAsync<IOException>(() => link.DeviceAsync("2", service, AdbServerLink.Answer.Status, CancellationToken.None));
        Assert.Empty(server.Services);
    }

    [Fact]
    public async Task AServerThatCannotBeAttributedToAProcessIsNotUsed()
    {
        var server = Server();
        await Assert.ThrowsAsync<IOException>(() => Link(server, (_, _) => null));
        Assert.Empty(server.Services.Where(x => x != "host:track-devices-l"));
    }

    [Fact]
    public async Task OnlyTheRuleOfTheNumberedPhoneIsCreatedAndUnrelatedMappingsAreUntouched()
    {
        var server = Server();
        server.Rules["2"] = ["tcp:9000 tcp:9000"]; // another application's mapping on the same phone
        server.SerialById["7"] = "OTHER"; server.Rules["7"] = ["tcp:8765 tcp:1111"];
        using var link = await Link(server);
        await link.DeviceAsync("2", "reverse:forward:norebind:tcp:8765;tcp:8765", AdbServerLink.Answer.Status, CancellationToken.None);
        Assert.Equal(["tcp:9000 tcp:9000", "tcp:8765 tcp:8765"], Rules(server));
        Assert.Equal(["tcp:8765 tcp:1111"], Rules(server, "7"));
        server.Pid++;
        await Assert.ThrowsAsync<IOException>(() => link.DeviceAsync("2", "reverse:forward:norebind:tcp:8766;tcp:8766", AdbServerLink.Answer.Status, CancellationToken.None));
        Assert.Equal(["tcp:9000 tcp:9000", "tcp:8765 tcp:8765"], Rules(server));
    }

    [Fact]
    public void TheOwnerLookupIsTheOperatingSystemsAnswerForARealLoopbackConnection()
    {
        if (!OperatingSystem.IsWindows()) { Assert.Null(LoopbackTcpOwner.ServerPid(1, 2)); return; }
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var accepted = listener.AcceptTcpClient();
        Assert.Equal(Environment.ProcessId, LoopbackTcpOwner.ServerPid(port, ((IPEndPoint)client.Client.LocalEndPoint!).Port));
        Assert.Null(LoopbackTcpOwner.ServerPid(port, 1)); // no such connection
    }

    // ---------------- Task 3: the selection is bound to the server instance ----------------

    [Fact]
    public async Task OnlyTheFewAllowedCallsAreSentAndAlwaysToANumberedTransport()
    {
        var server = Server();
        using var adb = Agent(server);
        await Pass(adb);
        server.Log.Clear();
        foreach (var args in new[]
        {
            new[] { "-s", Tablet, "shell", "input", "keyevent", "KEYCODE_SLEEP" },
            new[] { "-s", Tablet, "shell", "settings", "put", "global", "stay_on_while_plugged_in", "7" },
            new[] { "-s", Tablet, "shell", "am", "start", "-n", "x/.Y" },
            new[] { "-s", Tablet, "reverse", "tcp:8765", "tcp:1234" },     // not this session's target
            new[] { "-s", Tablet, "reverse", "--remove-all" },
            new[] { "-s", "emulator-5554", "reverse", "--list" },          // never verified
            new[] { "-s", Tablet, "shell", "content", "insert", "--uri", "x", "--bind", "fp:s:AB;rm -rf" },
            new[] { "-t", "2", "reverse", "--list" },                       // no addressing by id from outside either
        })
            await Assert.ThrowsAsync<IOException>(() => Send(adb, args));
        Assert.Empty(server.Services);
    }

    [Fact]
    public async Task AWriteAfterTheIdentityChangedIsRefusedAndTheSelectionDropped()
    {
        var server = Server();
        using var adb = Agent(server);
        await Pass(adb);
        server.Log.Clear();
        server.Rows = [$"{Tablet}       device product:p model:m device:d transport_id:2", "OTHER device product:q transport_id:3"];
        server.UsbSerial = null; // adb no longer finds a single USB transport: the evidence is gone before the write
        await Assert.ThrowsAsync<IOException>(() => Send(adb, "-s", Tablet, "reverse", "tcp:8765", "tcp:8765"));
        Assert.DoesNotContain(server.Services, x => x.Contains("reverse:forward") || x.Contains("killforward"));
        await Assert.ThrowsAsync<IOException>(() => Send(adb, "-s", Tablet, "reverse", "--list")); // dropped: not even reads
    }

    [Fact]
    public async Task AWriteOnAServerThatWasReplacedIsRefusedEvenWithTheSameTransportId()
    {
        var server = Server();
        using var adb = Agent(server);
        await Pass(adb);
        server.Kill(); server.Rules["2"].Clear(); server.Restart();
        server.Log.Clear();
        await Assert.ThrowsAsync<IOException>(() => Send(adb, "-s", Tablet, "reverse", "tcp:8765", "tcp:8765"));
        Assert.Empty(server.Services); // nothing reached the replacement, which has a phone numbered 2 as well
    }

    [Fact]
    public async Task ADisconnectedPhoneIsForgottenAndItsOwnershipWithIt()
    {
        var server = Server();
        using var adb = Agent(server);
        await Pass(adb);
        server.Rows = []; server.SerialById.Clear();
        await Pass(adb);
        Assert.Equal("", adb.Devices);
        server.Log.Clear();
        await adb.RemoveOwnRulesAsync(CancellationToken.None);
        Assert.Empty(server.Services); // nothing to vouch for: no command at all
    }

    // ---------------- Task 1: no destructive recovery ----------------

    [Fact]
    public async Task RepeatedTimeoutsNeverRestartKillOrReplaceTheServer()
    {
        var pids = 0;
        var before = AdbReverse.FindServerPid;
        AdbReverse.FindServerPid = (_, _) => { Interlocked.Increment(ref pids); return Task.FromResult<int?>(Environment.ProcessId); };
        try
        {
            var server = Server();
            server.HangAll = true; // accepts connections and never answers
            using var adb = Agent(server);
            for (var i = 0; i < 4; i++)
            {
                await Pass(adb);
                Assert.False(adb.RestartDue(Environment.TickCount64 + (i + 1) * 120_000L)); // the minute of silence the watchdog waited for
                await adb.RestartAdbServerAsync(_adbPath, CancellationToken.None);
            }
            Assert.Equal("", adb.Devices);
            Assert.Equal(0, pids);          // the server's process was never looked up, let alone ended
            Assert.False(CommandLineRan);   // no adb kill-server, start-server or any other command line
        }
        finally { AdbReverse.FindServerPid = before; }
    }

    [Fact]
    public async Task ServerLossIsRetriedWithBackoffAndNeverReplaced()
    {
        var server = Server();
        using var adb = Agent(server);
        await Pass(adb);
        Assert.Equal(Tablet, adb.Devices);
        server.Kill(); // gone, and it stays gone
        for (var i = 0; i < 6; i++) await Pass(adb);
        Assert.Equal("", adb.Devices);
        Assert.False(CommandLineRan);
        // a server that the user starts again is picked up (after the backoff), and verified from scratch
        server.Restart();
        var nextAttempt = typeof(AdbReverse).GetField("_nextLinkAttempt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        nextAttempt.SetValue(adb, 0L);
        await Pass(adb);
        Assert.Equal(Tablet, adb.Devices);
        Assert.False(CommandLineRan);
    }

    [Fact]
    public async Task OutsideThePilotTheWatchdogStillRestartsAHungServer()
    {
        var killed = new List<int>();
        var before = AdbReverse.FindServerPid;
        AdbReverse.FindServerPid = (_, _) => Task.FromResult<int?>(null); // found nothing to end: only kill-server is asked
        try
        {
            var server = Server();
            using var adb = Agent(server, pilot: false);
            await adb.RestartAdbServerAsync(_adbPath, CancellationToken.None);
            Assert.True(CommandLineRan); // "adb kill-server" went through the (fake) command line, as before
        }
        finally { AdbReverse.FindServerPid = before; }
    }

    // ---------------- Task 4: PhoneMic ----------------

    private sealed class NoOutput : IPcmOutput
    {
        public string DeviceName => "test";
        public bool Faulted => false;
        public void Dispose() { }
    }

    [Fact]
    public async Task PhoneMicNeverStartsUnderThePilotEvenWhenConfiguredOn()
    {
        var path = Path.Combine(_dir, "mic.json");
        File.WriteAllText(path, """{ "phoneMic": { "enabled": true, "serverPath": "C:/x/scrcpy-server" } }""");
        var calls = 0;
        var server = Server();
        using var adb = Agent(server);
        await Pass(adb);
        server.Log.Clear();
        using var mic = new PhoneMic(new ConfigStore(path), adb, NullLogger<PhoneMic>.Instance, (_, _, _) => { Interlocked.Increment(ref calls); return new NoOutput(); }) { Pilot = true };
        Assert.False(mic.Enabled);
        Assert.Null(mic.PhoneState());
        Assert.Contains("\"enabled\":false", System.Text.Json.JsonSerializer.Serialize(mic.Snapshot()));
        await mic.StartAsync(CancellationToken.None);
        await Task.Delay(1500); // longer than any of its loops' first pass
        await mic.StopAsync(CancellationToken.None);
        Assert.Equal("off", mic.State);
        Assert.Equal(0, calls);          // no audio output was even created
        Assert.Empty(server.Services);   // no adb exchange of any kind
        Assert.False(CommandLineRan);    // no push, forward, shell or server start
    }

    [Fact]
    public void PhoneMicStillWorksOutsideThePilot()
    {
        var path = Path.Combine(_dir, "mic2.json");
        File.WriteAllText(path, """{ "phoneMic": { "enabled": true } }""");
        using var mic = new PhoneMic(new ConfigStore(path), null, NullLogger<PhoneMic>.Instance, (_, _, _) => new NoOutput()) { Pilot = false };
        Assert.True(mic.Enabled);
        Assert.NotNull(mic.PhoneState());
    }

    [Theory]
    [InlineData("/api/phone-mic/setup")]
    [InlineData("/api/phone/open")]
    [InlineData("/api/adb")]
    public void TheSettingsRoutesThatTouchThePhoneAreBlockedOnEveryChannel(string path) =>
        Assert.True(PilotProfile.Blocked(path));
}
