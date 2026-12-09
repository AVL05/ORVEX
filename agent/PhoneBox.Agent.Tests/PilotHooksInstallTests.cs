using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using PhoneBox.Agent;

/// <summary>Phase 13B.1: installing and removing ORVEX's one hook in settings files that hold other people's hooks. Isolated temp folders only.</summary>
public sealed class PilotHooksInstallTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pb-hooks-" + Guid.NewGuid().ToString("N"));
    private const string Exe = @"C:\Program Files\ORVEX\PhoneBoxAgent.exe";
    private string F => Path.Combine(_dir, "settings.json");
    public PilotHooksInstallTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private const string Foreign = """
    {
      "model": "opus",
      "env": { "A": "1" },
      "hooks": {
        "PermissionRequest": [ { "matcher": "Bash", "hooks": [ { "type": "command", "command": "curl -s http://127.0.0.1:1234/other-permission" }, { "type": "command", "command": "\"C:\\x\\PhoneBoxAgent.exe\" --orvex-hook permission-audit" } ] } ],
        "PreToolUse": [ { "hooks": [ { "type": "command", "command": "echo pre" } ] } ],
        "Stop": [ { "hooks": [ { "type": "command", "command": "echo stop" } ] } ]
      }
    }
    """;

    private JsonObject Read() => (JsonObject)JsonNode.Parse(File.ReadAllText(F))!;
    private static IEnumerable<string> Commands(JsonObject root, string ev) =>
        ((JsonArray)root["hooks"]![ev]!).SelectMany(g => (JsonArray)g!["hooks"]!).Select(h => (string)h!["command"]!);
    private string[] Backups() => Directory.GetFiles(_dir, "settings.json.orvex-*.bak");

    [Fact]
    public void InstallAddsOneEntryKeepsEverythingElseAndTouchesNoOtherEvent()
    {
        File.WriteAllText(F, Foreign);
        Assert.Null(PilotHooks.Configure(true, F, Exe));
        var root = Read();
        Assert.Equal("opus", (string)root["model"]!); Assert.Equal("1", (string)root["env"]!["A"]!);
        Assert.Equal(["echo pre"], Commands(root, "PreToolUse")); Assert.Equal(["echo stop"], Commands(root, "Stop"));
        var perm = Commands(root, "PermissionRequest").ToList();
        Assert.Equal(3, perm.Count);
        Assert.Contains("curl -s http://127.0.0.1:1234/other-permission", perm);
        Assert.Contains(@"""C:\x\PhoneBoxAgent.exe"" --orvex-hook permission-audit", perm); // looks similar, is not ours
        Assert.Single(perm, c => c == PilotHooks.Command(Exe));
        Assert.DoesNotContain(root["hooks"]!.AsObject(), kv => kv.Key is "PostToolUse" or "UserPromptSubmit");
        Assert.All(perm.Where(c => c == PilotHooks.Command(Exe)), c => Assert.DoesNotContain("curl", c));
        Assert.Single(Backups());
        Assert.Equal(Foreign, File.ReadAllText(Backups()[0])); // the backup is the file as it was
    }

    [Fact]
    public void InstallingTwiceChangesNothingTheSecondTime()
    {
        File.WriteAllText(F, Foreign);
        Assert.Null(PilotHooks.Configure(true, F, Exe));
        var first = File.ReadAllText(F); var backups = Backups().Length;
        Assert.Null(PilotHooks.Configure(true, F, Exe));
        Assert.Equal(first, File.ReadAllText(F)); Assert.Equal(backups, Backups().Length);
        Assert.Equal(1, Commands(Read(), "PermissionRequest").Count(c => c == PilotHooks.Command(Exe)));
    }

    [Fact]
    public void RemovalTakesOnlyOurEntryAndLeavesTheRestExactly()
    {
        File.WriteAllText(F, Foreign);
        PilotHooks.Configure(true, F, Exe);
        Assert.Null(PilotHooks.Configure(false, F, @"C:\moved\PhoneBoxAgent.exe")); // found by its shape, wherever the agent used to be
        var root = Read();
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Foreign), root));
        Assert.False(PilotHooks.Installed(F));
    }

    [Fact]
    public void RemovalFromAFileWithNothingOfOursDoesNotTouchItOrMakeABackup()
    {
        File.WriteAllText(F, Foreign); var before = File.GetLastWriteTimeUtc(F);
        Assert.Null(PilotHooks.Configure(false, F, Exe));
        Assert.Equal(Foreign, File.ReadAllText(F)); Assert.Equal(before, File.GetLastWriteTimeUtc(F)); Assert.Empty(Backups());
        Assert.Null(PilotHooks.Configure(false, Path.Combine(_dir, "missing.json"), Exe)); // nothing to remove: no file is made
        Assert.False(File.Exists(Path.Combine(_dir, "missing.json")));
    }

    [Fact]
    public void RemovingTheOnlyEntryLeavesNoEmptyHooksSection()
    {
        Assert.Null(PilotHooks.Configure(true, F, Exe)); // no file before: it is created
        Assert.True(PilotHooks.Installed(F));
        Assert.Null(PilotHooks.Configure(false, F, Exe));
        Assert.Null(Read()["hooks"]);
    }

    [Fact]
    public void AChangeMadeByAnotherProgramWhileInstallingIsNeverOverwritten()
    {
        File.WriteAllText(F, Foreign);
        const string Theirs = "{ \"model\": \"changed-by-someone-else\" }";
        var err = PilotHooks.Configure(true, F, Exe, beforeReplace: () => File.WriteAllText(F, Theirs));
        Assert.NotNull(err); Assert.Contains("changed while", err);
        Assert.Equal(Theirs, File.ReadAllText(F));
        Assert.False(File.Exists(F + ".orvex-tmp"));
        // and trying again on the new content works
        Assert.Null(PilotHooks.Configure(true, F, Exe)); Assert.Equal("changed-by-someone-else", (string)Read()["model"]!); Assert.True(PilotHooks.Installed(F));
    }

    [Fact]
    public void AFileOfTheWrongShapeIsLeftAlone()
    {
        const string Bad = "{ \"hooks\": [1,2] }";
        File.WriteAllText(F, Bad);
        Assert.NotNull(PilotHooks.Configure(true, F, Exe)); Assert.Equal(Bad, File.ReadAllText(F));
        File.WriteAllText(F, "{ \"hooks\": { \"PermissionRequest\": 7 } }");
        Assert.NotNull(PilotHooks.Configure(true, F, Exe));
        File.WriteAllText(F, "not json at all");
        Assert.NotNull(PilotHooks.Configure(true, F, Exe)); Assert.Equal("not json at all", File.ReadAllText(F));
    }

    [Fact]
    public void BackupsArePrunedAndOurEntryIsRecognisedOnlyByItsExactShape()
    {
        File.WriteAllText(F, Foreign);
        for (var i = 0; i < 8; i++) { PilotHooks.Configure(true, F, i % 2 == 0 ? Exe : @"C:\b\PhoneBoxAgent.exe"); Thread.Sleep(5); }
        Assert.True(Backups().Length <= 5);
        foreach (var notOurs in new[] { "PhoneBoxAgent.exe --orvex-hook permission", "\"C:\\a\\x.txt\" --orvex-hook permission", "\"C:\\a\\PhoneBoxAgent.exe\" --orvex-hook permission && del x",
                                        "curl http://127.0.0.1:8765/api/hooks/claude/permission", "\"C:\\a\\PhoneBoxAgent.exe\" --orvex-hook stop" })
            Assert.False(PilotHooks.IsOurs(new JsonObject { ["command"] = notOurs }), notOurs);
        Assert.True(PilotHooks.IsOurs(new JsonObject { ["command"] = PilotHooks.Command(Exe) }));
    }
}
