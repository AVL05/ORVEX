using Xunit;
using ORVEX.Agent;

/// <summary>Carrying an earlier install into the ORVEX folders. Synthetic files only, in a temporary folder.</summary>
public sealed class LegacyMigrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "orvex-migration-" + Guid.NewGuid().ToString("N"));
    private string Pilot => Path.Combine(_root, "local", "old-pilot");
    private string Settings => Path.Combine(_root, "roaming", "old");
    private string Target => Path.Combine(_root, "roaming", "ORVEX");
    private string Marker => Path.Combine(_root, "local", "ORVEX", "migrated.txt");

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    private static void Put(string dir, string name, string text)
    {
        var path = Path.Combine(dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private LegacyMigration.Report Run(bool running = false) =>
        LegacyMigration.Run(new(Pilot, Settings), Target, Marker, () => running);

    private Dictionary<string, string> Snapshot(string dir) =>
        Directory.GetFiles(dir, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(dir, f), File.ReadAllText);

    private void PilotInstall()
    {
        foreach (var name in new[] { "config.json", "usb-port.txt", "lan-cert.pfx", "wireless.json", "wireless-devices.dat", "wireless-cert.pfx", "approvals-audit.jsonl" })
            Put(Pilot, name, "content of " + name);
        Put(Pilot, Path.Combine("icons", "a.png"), "icon");
        foreach (var name in new[] { "Agent.exe", "Agent.previous.exe", "Agent.20260101.exe.bak", "LICENSE", "unins000.dat", "agent.log",
                     Path.Combine("rollback", "app.apk"), Path.Combine("app", "x.json") })
            Put(Pilot, name, "program");
        Put(Pilot, Path.Combine("tools", "PresentMon", "PresentMon.exe"), "collector");
        Put(Settings, "data.json", "pushed");
    }

    [Fact]
    public void SettingsAndKeysAreCopiedAndTheOriginalsStay()
    {
        PilotInstall();
        var before = Snapshot(Pilot);
        var report = Run();
        Assert.Equal(LegacyMigration.Outcome.Migrated, report.Outcome);
        var copied = Snapshot(Target);
        Assert.Equal(["approvals-audit.jsonl", "config.json", "data.json", Path.Combine("icons", "a.png"), "lan-cert.pfx", "usb-port.txt",
            "wireless-cert.pfx", "wireless.json"], copied.Keys.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal("content of wireless-cert.pfx", copied["wireless-cert.pfx"]);
        Assert.Equal(before, Snapshot(Pilot));
        Assert.False(Directory.Exists(Target + ".migrating"));
        Assert.DoesNotContain("content of", report.Message); // names only, never contents
        Assert.Equal(LegacyMigration.Outcome.NothingToDo, Run().Outcome); // once
    }

    [Fact]
    public void EmptyingTheNewFolderNeverBringsOldKeysBack()
    {
        PilotInstall();
        Assert.Equal(LegacyMigration.Outcome.Migrated, Run().Outcome);
        Directory.Delete(Target, true); // the owner resets ORVEX
        Assert.Equal(LegacyMigration.Outcome.NothingToDo, Run().Outcome);
        Assert.False(Directory.Exists(Target));
    }

    [Fact]
    public void AMigrationCutBeforeItsMarkerIsStillCountedAsDone()
    {
        PilotInstall();
        Run();
        File.Delete(Marker);
        Assert.Equal(LegacyMigration.Outcome.NothingToDo, Run().Outcome);
        Assert.True(File.Exists(Marker));
    }

    [Fact]
    public void ALeftoverStagingFolderIsStartedOver()
    {
        PilotInstall();
        Put(Target + ".migrating", "lan-cert.pfx", "half");
        Assert.Equal(LegacyMigration.Outcome.Migrated, Run().Outcome);
        Assert.Equal("content of lan-cert.pfx", File.ReadAllText(Path.Combine(Target, "lan-cert.pfx")));
    }

    [Fact]
    public void AReadOnlyOriginalDoesNotBlockLaterStarts()
    {
        PilotInstall();
        var file = Path.Combine(Pilot, "usb-port.txt");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        try
        {
            Assert.Equal(LegacyMigration.Outcome.Migrated, Run().Outcome);
            Assert.False(File.GetAttributes(Path.Combine(Target, "usb-port.txt")).HasFlag(FileAttributes.ReadOnly));
        }
        finally { File.SetAttributes(file, FileAttributes.Normal); }
    }

    [Theory]
    [InlineData("source")]
    [InlineData("folder")]
    [InlineData("target")]
    public void NothingIsReadOrWrittenThroughALink(string where)
    {
        if (!OperatingSystem.IsWindows()) return; // junctions: what an unprivileged Windows user can create
        var outside = Path.Combine(_root, "outside");
        Put(outside, "config.json", "elsewhere");
        string link;
        if (where == "source") link = Pilot;
        else
        {
            PilotInstall();
            link = where == "target" ? Target : Path.Combine(Pilot, "sounds");
            if (where == "target") { Directory.Delete(outside, true); Directory.CreateDirectory(outside); }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{outside}\"") { CreateNoWindow = true })!)
            mklink.WaitForExit();
        Assert.True(Directory.Exists(link));
        try
        {
            Assert.Equal(LegacyMigration.Outcome.Blocked, Run().Outcome);
            Assert.False(File.Exists(Path.Combine(Target, "config.json")));
            Assert.False(File.Exists(Marker));
        }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public void TheOldAgentsLockIsOnlyOursOnceItIsReleased()
    {
        var name = "orvex-test-" + Guid.NewGuid().ToString("N");
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var owner = new Thread(() =>
        {
            var (mutex, _) = LegacyMigration.Hold(name, 0);
            held.Set(); release.Wait(); mutex.ReleaseMutex(); mutex.Dispose();
        });
        owner.Start(); held.Wait();
        var (busy, owned) = LegacyMigration.Hold(name, 0);
        Assert.False(owned);
        busy.Dispose();
        release.Set();
        var (next, ownedNow) = LegacyMigration.Hold(name, 5000); // a restart waits for the instance that is leaving
        Assert.True(ownedNow);
        next.ReleaseMutex(); next.Dispose(); owner.Join();
    }

    [Fact]
    public void NoTabletOfThePreviousInstallKeepsItsAccess()
    {
        if (!OperatingSystem.IsWindows()) return; // the pairing file is sealed with DPAPI
        Put(Pilot, "config.json", "{}");
        var before = new WirelessDevices(Path.Combine(Pilot, "wireless-devices.dat"));
        var (_, token) = before.Create("previous app", WirelessPerm.All)!.Value;
        Assert.NotNull(before.Authenticate("Bearer " + token));
        Put(Pilot, "wireless-devices.dat.restricting", "");
        Assert.Equal(LegacyMigration.Outcome.Migrated, Run().Outcome);
        var after = new WirelessDevices(Path.Combine(Target, "wireless-devices.dat"));
        Assert.Null(after.Authenticate("Bearer " + token));
        Assert.Empty(after.List());
        Assert.False(File.Exists(Path.Combine(Target, "wireless-devices.dat.restricting")));
    }

    [Fact]
    public void PushedValuesWrittenBeforeTheMigrationAreSetAside()
    {
        PilotInstall();
        Put(Target, "data.json", "early");
        Assert.Equal(LegacyMigration.Outcome.Migrated, Run().Outcome);
        Assert.Equal("early", File.ReadAllText(Path.Combine(Target + ".before-migration", "data.json")));
        Assert.Equal("pushed", File.ReadAllText(Path.Combine(Target, "data.json")));
    }

    [Fact]
    public void PushedValuesSurviveAMigrationThatCannotSetThemAside()
    {
        PilotInstall();
        Put(Target, "data.json", "early");
        if (!OperatingSystem.IsWindows()) return; // an open file holds its folder in place only on Windows
        using (new FileStream(Path.Combine(Target, "data.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Equal(LegacyMigration.Outcome.Blocked, Run().Outcome);
        Assert.Equal("early", File.ReadAllText(Path.Combine(Target, "data.json")));
        Assert.False(Directory.Exists(Target + ".migrating"));
    }

    [Fact]
    public void AFolderSetAsideByAnEarlierAttemptBlocksNothingAndIsKept()
    {
        PilotInstall();
        Put(Target, "data.json", "early");
        Put(Target + ".before-migration", "data.json", "from before");
        Assert.Equal(LegacyMigration.Outcome.Migrated, Run().Outcome);
        Assert.Equal("from before", File.ReadAllText(Path.Combine(Target + ".before-migration", "data.json")));
        Assert.Equal("early", File.ReadAllText(Path.Combine(Target + ".before-migration-2", "data.json")));
    }

    [Fact]
    public void AMarkerThatCannotBeWrittenStopsNothing()
    {
        PilotInstall();
        Directory.CreateDirectory(Marker); // a folder where the file goes
        Assert.Equal(LegacyMigration.Outcome.Migrated, Run().Outcome);
        Assert.Equal(LegacyMigration.Outcome.NothingToDo, Run().Outcome);
    }

    [Fact]
    public void AHeldLockBlocksUnlessItIsOurOwnOrdinaryInstanceAndThisIsASecondPort()
    {
        var ordinary = "orvex-test-" + Guid.NewGuid().ToString("N");
        Assert.False(LegacyMigration.Blocks(true, 8765, ordinary));
        Assert.True(LegacyMigration.Blocks(false, 8765, ordinary));
        Assert.True(LegacyMigration.Blocks(false, 18765, ordinary)); // the previous agent: no ORVEX is running
        using var running = new Mutex(false, ordinary);
        Assert.False(LegacyMigration.Blocks(false, 18765, ordinary));
        Assert.True(LegacyMigration.Blocks(false, 8765, ordinary));
    }

    [Fact]
    public void ARefusalNamesNoFolderOfTheUser()
    {
        PilotInstall();
        Put(Target, "usb-port.txt", "someone's");
        Assert.DoesNotContain(_root, Run().Message);
    }

    [Fact]
    public void AnExistingConfigurationIsNeverOverwritten()
    {
        PilotInstall();
        Put(Target, "config.json", "new");
        Assert.Equal(LegacyMigration.Outcome.NothingToDo, Run().Outcome);
        Assert.Equal("new", File.ReadAllText(Path.Combine(Target, "config.json")));
        Assert.False(File.Exists(Path.Combine(Target, "wireless-devices.dat")));
    }

    [Fact]
    public void ARunningOldAgentStopsItWithoutCreatingAnything()
    {
        PilotInstall();
        Assert.Equal(LegacyMigration.Outcome.Blocked, Run(running: true).Outcome);
        Assert.False(Directory.Exists(Target));
    }

    [Fact]
    public void AFolderWithOtherFilesIsNotMergedInto()
    {
        PilotInstall();
        Put(Target, "usb-port.txt", "someone's");
        Assert.Equal(LegacyMigration.Outcome.Blocked, Run().Outcome);
        Assert.Equal(["usb-port.txt"], Snapshot(Target).Keys);
    }

    [Fact]
    public void AFileThatCannotBeReadStopsItAndLeavesNoHalfConfiguration()
    {
        PilotInstall();
        using (new FileStream(Path.Combine(Pilot, "wireless-cert.pfx"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            if (!OperatingSystem.IsWindows()) return; // exclusive sharing is a Windows rule
            Assert.Equal(LegacyMigration.Outcome.Blocked, Run().Outcome);
        }
        Assert.False(Directory.Exists(Target));
        Assert.False(Directory.Exists(Target + ".migrating"));
        Assert.Equal(LegacyMigration.Outcome.Migrated, Run().Outcome);
    }

    [Fact]
    public void TheOlderSettingsFolderIsUsedWhenThereIsNoPilotAndAFreshPcHasNothingToDo()
    {
        Assert.Equal(LegacyMigration.Outcome.NothingToDo, Run(running: true).Outcome);
        Assert.False(Directory.Exists(Target));
        Put(Settings, "config.json", "older");
        Assert.Equal(LegacyMigration.Outcome.Migrated, Run().Outcome);
        Assert.Equal("older", File.ReadAllText(Path.Combine(Target, "config.json")));
    }
}
