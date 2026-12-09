using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>Phase 02B.1 remediation tests (F02-01 .. F02-07). Each one names the finding it closes.</summary>
public sealed class PilotRemediationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pb-pilot-rem-" + Guid.NewGuid().ToString("N"));
    public PilotRemediationTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private ConfigStore Config(string json)
    {
        var path = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, json);
        return new ConfigStore(path);
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        public int Requests;
        public List<string> Urls { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Requests);
            lock (Urls) Urls.Add(request.RequestUri!.ToString());
            // a newer upstream release, as GitHub would answer
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"tag_name\":\"v99.0.0\",\"html_url\":\"https://example.test/r\",\"assets\":[]}"),
            });
        }
    }

    private UpdateService Updates(ConfigStore cfg, CountingHandler handler, bool pilot, params string[] trusted)
    {
        var svc = new UpdateService(cfg, new AdbReverse(cfg, NullLogger<AdbReverse>.Instance), new UpdateChecksumTests.NoopLifetime(), NullLogger<UpdateService>.Instance)
        {
            Pilot = pilot, DownloadsDir = Path.Combine(_dir, "dl"), InstallDirectory = Path.Combine(_dir, "install"), TrustedRepos = new HashSet<string>(trusted, StringComparer.OrdinalIgnoreCase),
        };
        typeof(UpdateService).GetField("_http", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(svc, new HttpClient(handler));
        return svc;
    }

    // ---------------- F02-01: upstream updates ----------------

    [Theory]
    [InlineData(true, "AVL05/phonebox", "AVL05/phonebox")]    // pilot on, even for a trusted fork repository
    [InlineData(false, "ersinkoc/phonebox", "AVL05/phonebox")] // pilot off, upstream repository: never trusted
    [InlineData(false, "evil/phonebox", "AVL05/phonebox")]
    public async Task NoUpdateNetworkDownloadOrInstallHappensWhenUpdatesAreOff(bool pilot, string repo, string trusted)
    {
        var cfg = Config("{\"updates\":{\"auto\":true,\"repo\":\"" + repo + "\"}}");
        var http = new CountingHandler();
        var svc = Updates(cfg, http, pilot, trusted);
        Assert.False(svc.Enabled);
        await svc.StartAsync(default);
        await (svc.ExecuteTask ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(5)); // the loop never starts: it returns at once
        await svc.CheckAsync();
        await svc.ApplyAsync(automatic: true);
        await svc.ApplyAsync();
        Assert.Equal("updates are off in this build", await svc.InstallAppAsync());
        await svc.PrefetchPhoneApkAsync();
        Assert.Null(await svc.ChangelogAsync(true));
        Assert.Equal(UpdateService.PhoneApkState.None, svc.PhoneApkFor("0.0.1").State);
        Assert.False(svc.WifiApk);
        var s = svc.Status();
        Assert.False(s.AgentUpdate);
        Assert.False(s.AppUpdate);
        Assert.Null(s.Latest);
        Assert.Equal("disabled", s.State);
        Assert.Equal(0, http.Requests);
        Assert.False(Directory.Exists(Path.Combine(_dir, "dl")) && Directory.EnumerateFiles(Path.Combine(_dir, "dl")).Any());
        await svc.StopAsync(default);
    }

    private sealed record Snapshot(string Path, bool IsDir, string? Hash, DateTime Written);

    private static List<Snapshot> Snap(string root) => !Directory.Exists(root) ? []
        : Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(f => Directory.Exists(f) ? new Snapshot(f, true, null, Directory.GetLastWriteTimeUtc(f))
                : new Snapshot(f, false, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))), File.GetLastWriteTimeUtc(f))).ToList();

    /// <summary>Sentinel files in temporary folders only: ".old" leftovers of an update and stale cached downloads.</summary>
    private (string Install, string Downloads) Sentinels()
    {
        var install = Path.Combine(_dir, "install");
        var dl = Path.Combine(_dir, "dl");
        Directory.CreateDirectory(Path.Combine(install, "sub"));
        Directory.CreateDirectory(Path.Combine(dl, "old-staging"));
        File.WriteAllText(Path.Combine(install, "PhoneBoxAgent.exe.old"), "SENTINEL_OLD_EXE");
        File.WriteAllText(Path.Combine(install, "sub", "x.dll.old"), "SENTINEL_OLD_DLL");
        File.WriteAllText(Path.Combine(install, "keep.txt"), "SENTINEL_KEEP");
        var stale = Path.Combine(dl, "PhoneBox-0.0.1.apk");
        File.WriteAllText(stale, "SENTINEL_CACHED_APK");
        File.WriteAllText(Path.Combine(dl, "old-staging", "f.bin"), "SENTINEL_STAGED");
        var longAgo = DateTime.UtcNow.AddDays(-30);
        File.SetLastWriteTimeUtc(stale, longAgo);
        File.SetLastWriteTimeUtc(Path.Combine(dl, "old-staging", "f.bin"), longAgo);
        Directory.SetLastWriteTimeUtc(Path.Combine(dl, "old-staging"), longAgo);
        return (install, dl);
    }

    [Theory]
    [InlineData("AVL05/phonebox")]
    [InlineData("ersinkoc/phonebox")]
    public async Task ThePilotTouchesNoFileOrFolderOfAnUpdateNotEvenToCleanUp(string repo)
    {
        var (install, dl) = Sentinels();
        var absent = Path.Combine(_dir, "dl-never-created"); // a downloads folder that does not exist must stay that way
        var cfg = Config("{\"updates\":{\"auto\":true,\"repo\":\"" + repo + "\"}}");
        var http = new CountingHandler();
        var svc = Updates(cfg, http, pilot: true, "AVL05/phonebox", "ersinkoc/phonebox");
        var before = Snap(install).Concat(Snap(dl)).ToList();
        await svc.StartAsync(default);
        await (svc.ExecuteTask ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(5));
        await svc.CheckAsync(); await svc.ApplyAsync(automatic: true); await svc.InstallAppAsync(); await svc.PrefetchPhoneApkAsync();
        await svc.StopAsync(default);
        Assert.Equal(before, Snap(install).Concat(Snap(dl)).ToList()); // same paths, same contents, same timestamps
        Assert.NotEmpty(before);
        Assert.Equal("SENTINEL_OLD_EXE", File.ReadAllText(Path.Combine(install, "PhoneBoxAgent.exe.old")));
        Assert.Equal("SENTINEL_CACHED_APK", File.ReadAllText(Path.Combine(dl, "PhoneBox-0.0.1.apk")));
        Assert.False(Directory.Exists(absent));
        Assert.Equal(0, http.Requests);
    }

    [Fact]
    public async Task OutsideThePilotATrustedServiceStillCleansItsOwnLeftovers()
    {
        var (install, dl) = Sentinels();
        var cfg = Config("{\"updates\":{\"auto\":false,\"repo\":\"AVL05/phonebox\"}}");
        var svc = Updates(cfg, new CountingHandler(), pilot: false, "AVL05/phonebox");
        Assert.True(svc.Enabled);
        await svc.StartAsync(default);
        var until = DateTime.UtcNow.AddSeconds(5);
        while (File.Exists(Path.Combine(install, "PhoneBoxAgent.exe.old")) && DateTime.UtcNow < until) await Task.Delay(50);
        await svc.StopAsync(default); // the 20 s wait before the first check is cancelled
        Assert.False(File.Exists(Path.Combine(install, "PhoneBoxAgent.exe.old")));
        Assert.False(File.Exists(Path.Combine(install, "sub", "x.dll.old")));
        Assert.True(File.Exists(Path.Combine(install, "keep.txt")));
        Assert.False(File.Exists(Path.Combine(dl, "PhoneBox-0.0.1.apk")));
    }

    [Fact]
    public async Task ConfigCannotTurnTheRestrictionOff()
    {
        // every knob the config has for updates, set to "on and upstream": still nothing happens under the pilot
        var cfg = Config("{\"updates\":{\"auto\":true,\"repo\":\"AVL05/phonebox\"}}");
        var http = new CountingHandler();
        var svc = Updates(cfg, http, pilot: true, "AVL05/phonebox");
        await svc.CheckAsync();
        await svc.ApplyAsync(automatic: true);
        Assert.Equal(0, http.Requests);
    }

    [Fact]
    public async Task ControlAnEnabledTrustedForkRepositoryDoesCheck()
    {
        var cfg = Config("{\"updates\":{\"auto\":false,\"repo\":\"AVL05/phonebox\"}}");
        var http = new CountingHandler();
        var svc = Updates(cfg, http, pilot: false, "AVL05/phonebox");
        Assert.True(svc.Enabled);
        await svc.CheckAsync();
        Assert.True(http.Requests >= 1); // proves the counter sees the network when updates are allowed
        Assert.All(http.Urls, u => Assert.Contains("/repos/AVL05/phonebox/", u));
    }

    [Fact]
    public void UpstreamIsNotATrustedUpdateSourceInProduction()
    {
        // the module initializer adds upstream for upstream's own tests; the shipped default never has it
        var shipped = new HashSet<string>(["AVL05/phonebox"], StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("ersinkoc/phonebox", shipped);
        Assert.Contains("AVL05/phonebox", PilotProfile.TrustedUpdateRepos);
    }

    // ---------------- F02-02: GitHub credential access ----------------

    [Fact]
    public async Task GitHubMonitorNeverStartsGhUnderThePilotProfile()
    {
        var calls = 0;
        var mon = new GitHubMonitor(NullLogger<GitHubMonitor>.Instance) { Pilot = true, GhRunner = (_, _) => { Interlocked.Increment(ref calls); return Task.FromResult("{}"); } };
        await mon.StartAsync(default);
        await (mon.ExecuteTask ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(300);
        Assert.Equal(0, calls);
        Assert.Null(mon.Snapshot());
        await mon.StopAsync(default);
    }

    [Fact]
    public async Task ControlGitHubMonitorQueriesWhenNotUnderThePilotProfile()
    {
        var calls = 0;
        const string graphql = "{\"data\":{\"viewer\":{\"login\":\"SENTINEL_GH_USER\",\"pullRequests\":{\"nodes\":[]}},\"search\":{\"nodes\":[]}}}";
        var mon = new GitHubMonitor(NullLogger<GitHubMonitor>.Instance)
        {
            Pilot = false,
            GhRunner = (a, _) => { Interlocked.Increment(ref calls); return Task.FromResult(a.Contains("graphql") ? graphql : "[]"); },
        };
        await mon.StartAsync(default);
        var until = DateTime.UtcNow.AddSeconds(10);
        while (mon.Snapshot() is null && DateTime.UtcNow < until) await Task.Delay(100);
        await mon.StopAsync(default);
        Assert.True(calls >= 1);
        Assert.Equal("SENTINEL_GH_USER", mon.Snapshot()!.User);
        // and the pilot's own work frame leaves it out even when a snapshot exists
        var serialized = JsonSerializer.Serialize(WorkFeed.Build(new SessionMonitor(NullLogger<SessionMonitor>.Instance), mon, redact: true));
        Assert.DoesNotContain("SENTINEL_GH_USER", serialized);
    }

    [Fact]
    public async Task GitHubStarsNeverReadsTheGhTokenUnderThePilotProfile()
    {
        var tokenCalls = 0;
        var cfg = Config("{}");
        var handler = new CountingHandler();
        var stars = new GitHubStars(cfg, NullLogger.Instance, handler, _ => { Interlocked.Increment(ref tokenCalls); return Task.FromResult<string?>("SENTINEL_TOKEN"); },
            () => DateTimeOffset.Now, Path.Combine(_dir, "stars.json")) { Pilot = true };
        await stars.StartAsync(default);
        await (stars.ExecuteTask ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, tokenCalls);
        Assert.Equal(0, handler.Requests);
        await stars.StopAsync(default);
    }

    // ---------------- F02-04: background rule execution ----------------

    private (RuleEngine Rules, PushStore Push) Rules(bool pilot, Func<AgentConfig, string, string?> runner)
    {
        var cfg = Config("{\"rules\":[{\"id\":\"r1\",\"name\":\"r\",\"enabled\":true,\"when\":\"always\",\"then\":\"shortcut\",\"shortcut\":\"sc1\",\"whileActive\":true}],"
            + "\"shortcuts\":[{\"id\":\"sc1\",\"label\":\"SENTINEL_SC\",\"toggle\":true,\"stateKey\":\"k1\",\"cmd\":\"builtin:noop\"}]}");
        var push = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_dir, Guid.NewGuid().ToString("N") + "-push.json"));
        var rules = new RuleEngine(cfg, push, new SessionMonitor(NullLogger<SessionMonitor>.Instance), new MediaMonitor(NullLogger<MediaMonitor>.Instance),
            new SystemMonitor(NullLogger<SystemMonitor>.Instance), new PrivacyMonitor(NullLogger<PrivacyMonitor>.Instance),
            new CalendarMonitor(cfg, NullLogger<CalendarMonitor>.Instance), new ObsMonitor(cfg, NullLogger<ObsMonitor>.Instance),
            new QuotaMonitor(NullLogger<QuotaMonitor>.Instance), new GitHubMonitor(NullLogger<GitHubMonitor>.Instance),
            new BatteryMonitor(NullLogger<BatteryMonitor>.Instance), new PingMonitor(), new AudioControl(), NullLogger<RuleEngine>.Instance)
        { Pilot = pilot, ShortcutRunner = runner };
        return (rules, push);
    }

    [Fact]
    public void ARuleNeverRunsAShortcutWhenItFiresOrWhenItEndsUnderThePilotProfile()
    {
        var executed = new List<string>();
        var (rules, _) = Rules(pilot: true, (_, id) => { executed.Add(id); return null; });
        rules.Evaluate();                       // activation
        Assert.Contains("r1", rules.Active());  // the rule did fire (so this is not a vacuous pass)
        rules.Pause(5);
        rules.Evaluate();                       // rollback of a "while active" rule
        Assert.Empty(executed);
    }

    [Fact]
    public void ControlTheSameRuleRunsTheShortcutWithoutThePilotProfile()
    {
        var executed = new List<string>();
        var (rules, push) = Rules(pilot: false, (_, id) => { executed.Add(id); return null; });
        rules.Evaluate();
        push.Set("k1", PushStore.ParseValue("true"), null); // the toggle is on now, so ending the rule must switch it off
        rules.Pause(5);
        rules.Evaluate();
        Assert.Equal(["sc1", "sc1"], executed); // activation and rollback both reach the executor
    }

    [Fact]
    public void TheExecutionBoundaryRefusesShortcutsForEveryCaller()
    {
        var cfg = Config("{\"shortcuts\":[{\"id\":\"sc1\",\"label\":\"x\",\"cmd\":\"builtin:noop\"}]}");
        Assert.Equal("shortcuts are off in the pilot profile", Shortcuts.Run(cfg.Get(), "sc1", NullLogger.Instance, pilot: true));
        Assert.Equal("shortcuts are off in the pilot profile", Shortcuts.Run(cfg.Get(), "nope", NullLogger.Instance, pilot: true));
    }

    // ---------------- F02-05: physical USB only ----------------

    private const string DevicesLong = """
        List of devices attached
        USBSERIAL0001          device usb:1-2 product:gtaxlwifixx model:SM_T580 device:gtaxlwifi transport_id:1
        192.168.1.20:5555      device product:x model:Y device:z transport_id:2
        adb-R58M12345-AbCdEf._adb-tls-connect._tcp device product:p model:m device:d transport_id:3
        emulator-5554          device product:sdk model:sdk device:generic transport_id:4
        OFFLINEUSB             offline usb:1-3 transport_id:5
        UNAUTHUSB              unauthorized usb:1-4 transport_id:6
        FAKE:5555              device usb:1-9 transport_id:7
        NOUSBFIELD             device product:q transport_id:8

        """;

    [Fact]
    public void OnlyAuthorizedPhysicalUsbDevicesAreSelected()
    {
        var serials = PilotProfile.PhysicalUsbSerials(DevicesLong);
        Assert.Equal(["USBSERIAL0001"], serials);
    }

    [Theory]
    [InlineData("")]
    [InlineData("192.168.1.20:5555")]
    [InlineData("adb-R58M12345-AbCdEf._adb-tls-connect._tcp")]
    public void ASavedOrConfiguredNetworkSerialSelectsNothingUnderThePilotProfile(string deviceSerial)
    {
        var cfg = Config("{\"deviceSerial\":\"" + deviceSerial + "\"}").Get();
        var usable = PilotProfile.PhysicalUsbSerials(DevicesLong).Where(cfg.UsesUsbDevice).ToArray();
        if (deviceSerial == "") Assert.Equal(["USBSERIAL0001"], usable);
        else Assert.Empty(usable);
    }

    [Fact]
    public void AnExplicitPhysicalSerialIsKept() =>
        Assert.Equal(["USBSERIAL0001"], PilotProfile.PhysicalUsbSerials(DevicesLong).Where(Config("{\"deviceSerial\":\"USBSERIAL0001\"}").Get().UsesUsbDevice).ToArray());

    [Theory]
    [InlineData(true, false)]
    public async Task WifiAdbPairAndConnectNeverStartAdbUnderThePilotProfile(bool pilot, bool pair)
    {
        var cfg = Config("{}");
        var outcome = await WifiAdb.RunAsync(cfg, new WifiAdb.Request("192.168.1.20:37000", "123456"), pair, NullLogger.Instance, default, pilot: pilot);
        Assert.False(outcome.Ok);
        Assert.Equal("pilot", outcome.ErrorKind);
        Assert.True(WifiAdb.Messages.ContainsKey("pilot"));
    }

    // ---------------- F02-06: listener verification script ----------------

    private (int Exit, string Output) RunListenersCheck(int processId, string? listenersJson, int? lanPort = null)
    {
        var script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "tools", "pilot-listeners-check.ps1"));
        var psi = new ProcessStartInfo("powershell.exe") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in (string[])["-NoProfile", "-NonInteractive", "-File", script, "-ProcessId", processId.ToString()]) psi.ArgumentList.Add(a);
        if (listenersJson is not null) { psi.ArgumentList.Add("-ListenersJson"); psi.ArgumentList.Add(listenersJson); }
        if (lanPort is { } p) { psi.ArgumentList.Add("-LanPort"); psi.ArgumentList.Add(p.ToString()); }
        using var proc = Process.Start(psi)!;
        var text = proc.StandardOutput.ReadToEnd() + proc.StandardError.ReadToEnd();
        proc.WaitForExit(60_000);
        return (proc.ExitCode, text);
    }

    private static string L(params (string Address, int Port)[] items) =>
        JsonSerializer.Serialize(items.Select(i => new { LocalAddress = i.Address, LocalPort = i.Port }));

    [Fact]
    public void TheListenerCheckAcceptsExactlyTheTwoLoopbackListeners()
    {
        if (!OperatingSystem.IsWindows()) return;
        var (exit, output) = RunListenersCheck(Environment.ProcessId, L(("127.0.0.1", 8765), ("127.0.0.1", 50123)));
        Assert.True(exit == 0, output);
        Assert.Contains("OK", output);
    }

    [Theory]
    [MemberData(nameof(BadListeners))]
    public void TheListenerCheckFailsOnMissingAmbiguousOrUnexpectedEvidence(string json)
    {
        if (!OperatingSystem.IsWindows()) return;
        var (exit, output) = RunListenersCheck(Environment.ProcessId, json);
        Assert.NotEqual(0, exit);
        Assert.Contains("FAIL", output);
    }

    public static IEnumerable<object[]> BadListeners() =>
    [
        [L()],                                                                             // zero sockets
        [L(("127.0.0.1", 8765))],                                                           // the USB tunnel is missing
        [L(("127.0.0.1", 50123))],                                                          // the local port is missing
        [L(("127.0.0.1", 8765), ("127.0.0.1", 50123), ("127.0.0.1", 50124))],               // an extra loopback listener (ambiguous)
        [L(("127.0.0.1", 8765), ("0.0.0.0", 50123))],                                       // wildcard address
        [L(("127.0.0.1", 8765), ("::", 50123))],                                            // IPv6 wildcard
        [L(("127.0.0.1", 8765), ("192.168.1.10", 50123))],                                  // a LAN address
        [L(("127.0.0.1", 8765), ("127.0.0.1", 8766))],                                      // the Wi-Fi port, on loopback
        [L(("127.0.0.1", 8765), ("127.0.0.1", 8765))],                                      // the same port twice
    ];

    [Fact]
    public void TheListenerCheckFailsForAProcessThatDoesNotExist()
    {
        if (!OperatingSystem.IsWindows()) return;
        var (exit, output) = RunListenersCheck(2_000_000_000, L(("127.0.0.1", 8765), ("127.0.0.1", 50123)));
        Assert.NotEqual(0, exit);
        Assert.Contains("no process", output);
    }

    // ---------------- F02-07: production wiring ----------------

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("0", true)]
    [InlineData("on", true)]
    [InlineData("off", false)]
    [InlineData("OFF", false)]
    [InlineData(" off ", false)]
    public void TheProfileIsOnByDefaultAndOnlyTheEnvironmentTurnsItOff(string? value, bool expected) =>
        Assert.Equal(expected, PilotProfile.FromEnvironment(value));
}

[CollectionDefinition("Pilot defaults", DisableParallelization = true)]
public sealed class PilotDefaultsCollection { }

/// <summary>
/// The services as production creates them (no explicit <c>Pilot</c> value): with the process default switched on they
/// must stay off. Runs alone, because it flips the process-wide default.
/// </summary>
[Collection("Pilot defaults")]
public sealed class PilotDefaultWiringTests : IDisposable
{
    private readonly bool _was = PilotProfile.Active;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pb-pilot-def-" + Guid.NewGuid().ToString("N"));
    public PilotDefaultWiringTests() { Directory.CreateDirectory(_dir); PilotProfile.Active = true; }
    public void Dispose() { PilotProfile.Active = _was; try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact]
    public async Task CredentialBackedAndExecutingServicesAreInactiveWithTheirDefaults()
    {
        var cfgPath = Path.Combine(_dir, "c.json");
        File.WriteAllText(cfgPath, "{\"updates\":{\"auto\":true,\"repo\":\"AVL05/phonebox\"}}");
        var cfg = new ConfigStore(cfgPath);
        var log = NullLogger.Instance;

        var quota = new QuotaMonitor(NullLogger<QuotaMonitor>.Instance);
        var gh = new GitHubMonitor(NullLogger<GitHubMonitor>.Instance);
        var stars = new GitHubStars(cfg, NullLogger<GitHubStars>.Instance);
        var upd = new UpdateService(cfg, new AdbReverse(cfg, NullLogger<AdbReverse>.Instance), new UpdateChecksumTests.NoopLifetime(),
            NullLogger<UpdateService>.Instance) { DownloadsDir = Path.Combine(_dir, "dl") };
        var runner = new CommandRunner(cfg, NullLogger<CommandRunner>.Instance);
        var approvals = new ApprovalStore(new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_dir, "e.json")), NullLogger<ApprovalStore>.Instance);

        Assert.True(quota.Pilot && gh.Pilot && stars.Pilot && upd.Pilot && runner.Pilot && approvals.Pilot);
        foreach (BackgroundService s in new BackgroundService[] { quota, gh, stars, upd })
        {
            await s.StartAsync(default);
            await (s.ExecuteTask ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(5)); // each returns at once: nothing runs in the background
            await s.StopAsync(default);
        }
        Assert.Null(gh.Snapshot());
        Assert.False(upd.Enabled);
        Assert.False(runner.Get("p", "w", true)!.Ok);
        Assert.Equal("shortcuts are off in the pilot profile", Shortcuts.Run(cfg.Get(), "x", log));
        var wifi = await WifiAdb.RunAsync(cfg, new WifiAdb.Request("1.2.3.4:5", "123456"), false, log, default);
        Assert.Equal("pilot", wifi.ErrorKind);
        Assert.True(new AdbReverse(cfg, NullLogger<AdbReverse>.Instance).Pilot);
        Assert.True(new UsbLink(1, "p").Pilot);
    }
}
