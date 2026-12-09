using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// Phase 02B.3: physical-USB identification on Windows where adb prints no <c>usb:</c> field (adb 37 with the libusb
/// backend), and the binding of every later call to the verified transport. Controlled fixtures: a simulated adb server
/// and a simulated Windows inventory; nothing here touches a real adb server, device or driver.
/// </summary>
[Collection("adb session")]
public sealed class PilotUsbTransportTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "phonebox-usbt-" + Guid.NewGuid().ToString("N"));
    public PilotUsbTransportTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private const string Tablet = "5200401af4d2b465";

    /// <summary>A simulated adb server: its device table, what <c>-d</c> answers, and a log of the calls.</summary>
    private sealed class Server
    {
        public List<string> Rows = [$"{Tablet}       device product:p model:m device:d transport_id:2"];
        public string? UsbSerial = Tablet;                 // what "-d get-serialno" prints; null = adb errors (none or several USB transports)
        public Dictionary<string, string> BySelector = new() { ["2"] = Tablet }; // "-t id get-serialno"
        public string State = "device";
        public List<string> Calls = [];

        public Task<string> Run(IReadOnlyList<string> args, CancellationToken ct)
        {
            Calls.Add(string.Join(' ', args));
            switch (args)
            {
                case ["devices", "-l"]: return Task.FromResult("List of devices attached\r\n" + string.Join("\r\n", Rows) + "\r\n\r\n");
                case ["-d", "get-serialno"]: return UsbSerial is null ? throw new IOException("adb exit 1") : Task.FromResult(UsbSerial + "\r\n");
                case ["-t", var id, "get-serialno"]: return BySelector.TryGetValue(id, out var s) ? Task.FromResult(s + "\r\n") : throw new IOException("adb exit 1");
                case ["-t", _, "get-state"]: return Task.FromResult(State + "\r\n");
            }
            throw new InvalidOperationException("unexpected adb call: " + string.Join(' ', args));
        }
    }

    private static UsbAdbDevice Win(string serial = Tablet, string vid = "04E8", string pid = "6860") => new(vid, pid, serial.ToUpperInvariant());

    private static Task<Dictionary<string, PilotUsbBinding>> Identify(Server s, IReadOnlyList<UsbAdbDevice>? windows, bool windowsFallback = true) =>
        PilotUsbTransport.IdentifyAsync(s.Run, 1, windowsFallback, () => windows, CancellationToken.None);

    // ---------------- primary: adb's own usb: field ----------------

    [Fact]
    public async Task TheUsbFieldIsStillTheMainMechanismAndNeedsNoWindowsInventory()
    {
        var s = new Server { Rows = [$"{Tablet} device usb:1-2 product:p model:m device:d transport_id:7"] };
        var bound = await Identify(s, windows: null);
        Assert.Equal(new PilotUsbBinding(Tablet, "7", false, 1), bound[Tablet]);
        Assert.DoesNotContain(s.Calls, c => c.StartsWith("-d", StringComparison.Ordinal)); // the fallback was never consulted
    }

    [Fact]
    public async Task ARowWithoutATransportIdIsNeverAcceptedNotEvenWithTheUsbField()
    {
        var s = new Server { Rows = [$"{Tablet} device usb:1-2 product:p"] };
        Assert.Empty(await Identify(s, null)); // the pilot writes only to a numbered transport, never by serial alone
    }

    [Fact]
    public async Task ABindingOfAnotherServerInstanceNeverEqualsAFreshOne()
    {
        var s = new Server();
        var old = new PilotUsbBinding(Tablet, "2", true, 1);
        var onNewServer = (await PilotUsbTransport.IdentifyAsync(s.Run, 2, true, () => [Win()], CancellationToken.None))[Tablet];
        Assert.NotEqual(old, onNewServer); // same serial, same id, other instance: a reused transport id authorizes nothing
    }

    // ---------------- Windows fallback ----------------

    [Fact]
    public async Task AValidWindowsPhysicalUsbDeviceIsBoundToItsTransportId()
    {
        var s = new Server();
        var b = (await Identify(s, [Win()]))[Tablet];
        Assert.Equal(new PilotUsbBinding(Tablet, "2", true, 1), b);
    }

    [Fact]
    public async Task TheFallbackIsOffOutsideWindowsAndForARemoteAdbServer() =>
        Assert.Empty(await Identify(new Server(), [Win()], windowsFallback: false));

    [Theory]
    [InlineData("no interface")]
    [InlineData("windows could not be asked")]
    [InlineData("another serial")]
    [InlineData("serial of another case-different device only")]
    public async Task WithoutAMatchingWindowsAdbInterfaceNothingIsAccepted(string why)
    {
        IReadOnlyList<UsbAdbDevice>? windows = why switch
        {
            "no interface" => [],
            "windows could not be asked" => null,
            "another serial" => [Win("OTHERSERIAL")],
            _ => [Win(Tablet + "X")],
        };
        Assert.Empty(await Identify(new Server(), windows));
    }

    [Fact]
    public async Task AWindowsSerialIsComparedWithoutCase() =>
        Assert.True((await Identify(new Server(), [Win(Tablet.ToUpperInvariant())])).ContainsKey(Tablet));

    [Fact]
    public async Task TwoWindowsDevicesClaimingTheSerialAreAmbiguous() =>
        Assert.Empty(await Identify(new Server(), [Win(), Win(vid: "18D1", pid: "4EE7")]));

    [Fact]
    public async Task TheSameWindowsDeviceListedTwiceIsNotAmbiguous() =>
        Assert.True((await Identify(new Server(), [Win(), Win()])).ContainsKey(Tablet));

    [Fact]
    public async Task AnAdbUsbSelectorThatNamesAnotherSerialRejectsTheRow() =>
        Assert.Empty(await Identify(new Server { UsbSerial = "SOMETHINGELSE" }, [Win()]));

    [Fact]
    public async Task ASerialThatTheTransportIdDoesNotAnswerForIsRejected() =>
        Assert.Empty(await Identify(new Server { BySelector = new() { ["2"] = "ANOTHER" } }, [Win()]));

    [Fact]
    public async Task SeveralUsbTransportsMakeAdbDFailAndNothingIsAccepted() =>
        Assert.Empty(await Identify(new Server { UsbSerial = null }, [Win()]));

    [Fact]
    public async Task ASerialListedTwiceIsAmbiguous()
    {
        var s = new Server { Rows = [$"{Tablet} device product:p transport_id:2", $"{Tablet} device product:p transport_id:3"] };
        Assert.Empty(await Identify(s, [Win()]));
    }

    [Theory]
    [InlineData("192.168.1.20:5555 device product:p transport_id:2", "192.168.1.20:5555")]          // network ADB, serial matches the "USB" one
    [InlineData("adb-R58M12345-AbCdEf._adb-tls-connect._tcp device product:p transport_id:2", "adb-R58M12345-AbCdEf._adb-tls-connect._tcp")] // mDNS
    [InlineData("emulator-5554 device product:sdk transport_id:2", "emulator-5554")]                 // emulator
    [InlineData("TABLET1 unauthorized transport_id:2", "TABLET1")]
    [InlineData("TABLET1 offline transport_id:2", "TABLET1")]
    [InlineData("TABLET1 device product:p", "TABLET1")]                                              // no transport id: nothing to bind to
    public async Task NetworkMdnsEmulatorUnauthorizedOfflineAndUnnumberedDevicesAreNeverAccepted(string row, string serial)
    {
        var s = new Server { Rows = [row], UsbSerial = serial, BySelector = new() { ["2"] = serial } };
        Assert.Empty(await Identify(s, [Win(serial)]));
    }

    [Fact]
    public async Task ANetworkDeviceWithAPlainSerialIsNotAUsbTransport()
    {
        // a serial that looks like a USB one but adb reached over TCP: "-d" finds no USB transport, so it errors
        var s = new Server { UsbSerial = null };
        Assert.Empty(await Identify(s, [Win()]));
    }

    [Fact]
    public async Task OnlyTheVerifiedDeviceIsBoundAndUnrelatedDevicesAreLeftAlone()
    {
        var s = new Server();
        s.Rows.Add("emulator-5554 device product:sdk transport_id:3");
        s.Rows.Add("192.168.1.20:5555 device product:x transport_id:4");
        var bound = await Identify(s, [Win()]);
        Assert.Equal([Tablet], bound.Keys);
        Assert.DoesNotContain(s.Calls, c => c.Contains("emulator-5554") || c.Contains("192.168") || c.Contains("-t 3") || c.Contains("-t 4"));
    }

    // ---------------- revalidation ----------------

    private static Task<bool> Still(Server s, PilotUsbBinding b, IReadOnlyList<UsbAdbDevice>? windows) =>
        PilotUsbTransport.StillValidAsync(b, s.Run, true, () => windows, CancellationToken.None);

    private static readonly PilotUsbBinding Bound = new(Tablet, "2", true, 1);

    [Fact]
    public async Task AnUnchangedDeviceStaysValid() => Assert.True(await Still(new Server(), Bound, [Win()]));

    [Fact]
    public async Task AChangedTransportIdInvalidatesTheBinding()
    {
        var s = new Server { Rows = [$"{Tablet} device product:p transport_id:5"], BySelector = new() { ["5"] = Tablet } };
        Assert.False(await Still(s, Bound, [Win()]));
    }

    [Fact]
    public async Task AnAdbServerRestartThatRenumbersOrEmptiesTheListInvalidatesTheBinding()
    {
        Assert.False(await Still(new Server { Rows = [] }, Bound, [Win()]));                   // the new server has not seen the device yet
        Assert.False(await Still(new Server { Rows = [$"{Tablet} device product:p transport_id:1"], BySelector = new() { ["1"] = Tablet } }, Bound, [Win()]));
    }

    [Fact]
    public async Task AFreshServerThatLists_TheSameVerifiedDeviceUnderTheSameIdIsJustVerifiedAgain() =>
        Assert.True(await Still(new Server(), Bound, [Win()]));

    [Fact]
    public async Task UsbDisconnectionLossOfAuthorizationAndLossOfWindowsEvidenceInvalidateTheBinding()
    {
        Assert.False(await Still(new Server { Rows = [] }, Bound, [Win()]));                                                    // unplugged
        Assert.False(await Still(new Server { Rows = [$"{Tablet} unauthorized transport_id:2"] }, Bound, [Win()]));            // authorization lost
        Assert.False(await Still(new Server { Rows = [$"{Tablet} offline transport_id:2"] }, Bound, [Win()]));
        Assert.False(await Still(new Server(), Bound, []));                                                                    // interface gone
        Assert.False(await Still(new Server(), Bound, null));                                                                  // Windows enumeration failed
        Assert.False(await Still(new Server { UsbSerial = null }, Bound, [Win()]));                                            // adb no longer calls it USB
    }

    [Fact]
    public async Task AdbFailingMidVerificationInvalidatesInsteadOfThrowing()
    {
        var failing = new PilotUsbTransport.AdbRun((_, _) => throw new IOException("adb exit 1"));
        Assert.False(await PilotUsbTransport.StillValidAsync(Bound, failing, true, () => [Win()], CancellationToken.None));
    }

    [Theory]
    [InlineData("reverse --list", true)]
    [InlineData("shell getprop ro.build.version.sdk", true)]
    [InlineData("shell pm path net.oxog.phonebox.deskpanel", true)]
    [InlineData("shell settings get global stay_on_while_plugged_in", true)]
    [InlineData("reverse tcp:8765 tcp:1234", false)]
    [InlineData("reverse --remove tcp:8765", false)]
    [InlineData("shell content insert --uri x", false)]
    [InlineData("shell settings put global stay_on_while_plugged_in 7", false)]
    [InlineData("shell am start -n x", false)]
    [InlineData("shell input keyevent KEYCODE_SLEEP", false)]
    public void OnlyReadingCommandsSkipTheFreshVerification(string args, bool readOnly) =>
        Assert.Equal(readOnly, PilotUsbTransport.ReadOnly(args.Split(' ')));

    // ---------------- Windows instance ids ----------------

    [Theory]
    [InlineData("USB\\VID_04E8&PID_6860\\5200401AF4D2B465", "04E8", "6860", "5200401AF4D2B465")]
    [InlineData("usb\\vid_18d1&pid_4ee7\\ABC123", "18D1", "4EE7", "ABC123")]
    public void AUsbInstanceIdIsParsedIntoVidPidAndSerial(string id, string vid, string pid, string serial) =>
        Assert.Equal(new UsbAdbDevice(vid, pid, serial), PilotUsbTransport.ParseUsbInstanceId(id));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("USB\\VID_04E8&PID_6860&MI_01\\7&2A6B0D4F&0&0001")] // a composite function is resolved to its parent first
    [InlineData("USB\\VID_04E8&PID_6860\\6&1b5ff153&0&2")]          // a generated id, not a serial
    [InlineData("ROOT\\VID_04E8&PID_6860\\ABC")]
    [InlineData("SWD\\VID_04E8&PID_6860\\ABC")]
    [InlineData("USB\\VID_04E8&PID_6860\\")]
    [InlineData("USB\\VID_XYZ1&PID_6860\\ABC")]
    public void AnythingElseIsNotAUsbDeviceWithASerial(string? id) => Assert.Null(PilotUsbTransport.ParseUsbInstanceId(id));

    // ---------------- the real thing, only when asked for (read-only: adb queries and the Windows device list) ----------------

    // The Samsung driver enumerates the ADB function as its own node (USB\VID_04E8&PID_6860&ADB\...): a child, resolved to the
    // parent USB\VID&PID\serial like an &MI_nn function. The node itself is never a device with a serial.
    [Theory]
    [InlineData("USB\\VID_04E8&PID_6860&ADB\\6&1B5FF153&0&0000", true)]
    [InlineData("usb\\vid_04e8&pid_6860&adb\\6&1b5ff153&0&0000", true)]
    [InlineData("USB\\VID_04E8&PID_6860&MI_03\\6&1B5FF153&0&0003", true)]
    [InlineData("USB\\VID_04E8&PID_6860\\5200401AF4D2B465", false)]
    [InlineData("USB\\VID_04E8&PID_6860\\SERIAL&ADB", false)]       // the serial may not smuggle the suffix in
    [InlineData("ROOT\\VID_04E8&PID_6860&ADB\\0000", false)]          // another bus
    [InlineData("USB\\VID_04E8&PID_6860&ADB\\6&1B\\extra", false)]
    public void TheAdbFunctionNodeIsAChildLikeACompositeFunction(string id, bool child)
    {
        Assert.Equal(child, WindowsAdbInterfaces.IsChild(id));
        if (id.StartsWith("USB\\VID_04E8&PID_6860&ADB", StringComparison.OrdinalIgnoreCase) && child)
            Assert.Null(PilotUsbTransport.ParseUsbInstanceId(id)); // not a device by itself: only its parent counts
    }

    [Fact]
    public async Task LiveIdentificationOfTheConnectedTablet()
    {
        if (Environment.GetEnvironmentVariable("PHONEBOX_LIVE_ADB") is not { Length: > 0 } || !OperatingSystem.IsWindows()) return;
        var windows = WindowsAdbInterfaces.Present();
        Assert.NotNull(windows);
        using var link = await AdbServerLink.ConnectAsync(5037, TimeSpan.FromSeconds(5), LoopbackTcpOwner.ServerPid, CancellationToken.None);
        var run = new PilotUsbTransport.AdbRun((args, ct) => args switch
        {
            ["devices", "-l"] => link.HostAsync("host:devices-l", ct),
            ["-d", "get-serialno"] => link.HostAsync("host-usb:get-serialno", ct),
            ["-t", var id, "get-serialno"] => link.HostAsync("host-transport-id:" + id + ":get-serialno", ct),
            ["-t", var id, "get-state"] => link.HostAsync("host-transport-id:" + id + ":get-state", ct),
            _ => throw new IOException("no"),
        });
        var bound = await PilotUsbTransport.IdentifyAsync(run, link.Generation, true, () => windows, CancellationToken.None);
        var b = Assert.Single(bound).Value;
        Assert.True(link.Alive);
        // read-only device services over the same link: the Android version and the reverse list (no rule is created)
        var sdk = await link.DeviceAsync(b.TransportId, "shell:getprop ro.build.version.sdk", AdbServerLink.Answer.Stream, CancellationToken.None);
        var list = await link.DeviceAsync(b.TransportId, "reverse:list-forward", AdbServerLink.Answer.Prefixed, CancellationToken.None);
        Console.WriteLine($"LIVE serial={b.Serial} transport={b.TransportId} fallback={b.ByFallback} generation={b.Generation} sdk={sdk.Trim()} reverseRules=[{list.Trim()}] windows={string.Join(",", windows!.Select(w => $"{w.Vid}:{w.Pid}"))}");
        Assert.True(b.ByFallback);
    }
}
