using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Xunit;
using PhoneBox.Agent;

namespace PhoneBox.Agent.Tests;

public class QuickControlsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pb-quick-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _started = [];
    private long _t = 10_000;
    private PilotControlsConfig _cfg = new();
    public QuickControlsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private string Exe(string name = "app.exe") { var p = Path.Combine(_dir, name); File.WriteAllText(p, "MZ"); return p; }
    private readonly HashSet<string> _open = [];
    private PilotQuickApi Api() => new(() => _cfg, (p, a) => { _started.Add(p + "|" + a); return true; }, () => _t, p => _open.Contains(p));
    private QuickShortcutConfig Shortcut(string path, bool enabled = true, int order = 0, string? args = null) =>
        new() { Id = QuickShortcutConfig.NewId(), Name = "App", Path = path, Enabled = enabled, Order = order, Arguments = args };

    // ---- the USB routes: exactly these, nothing else ----

    [Theory]
    [InlineData("POST", "/api/obs/scene", true)] [InlineData("POST", "/api/obs/mic", true)] [InlineData("POST", "/api/quick/launch", true)]
    [InlineData("GET", "/api/quick", true)] [InlineData("GET", "/api/quick/icon", true)]
    [InlineData("GET", "/api/obs/scene", false)] [InlineData("GET", "/api/quick/launch", false)] [InlineData("POST", "/api/quick", false)]
    [InlineData("POST", "/api/obs", false)] [InlineData("POST", "/api/obs/stream", false)] [InlineData("POST", "/api/obs/record", false)]
    [InlineData("POST", "/api/quick/launch/", false)] [InlineData("POST", "/api/quick/add", false)] [InlineData("POST", "/api/apps/open", false)]
    [InlineData("POST", "/api/run", false)] [InlineData("POST", "/api/jarvis/shortcuts", false)] [InlineData("GET", "/api/jarvis/status", false)]
    [InlineData("PUT", "/api/quick/launch", false)]
    public void TheTabletReachesOnlyTheNewReadAndWriteRoutesItIsGiven(string method, string path, bool allowed) =>
        Assert.Equal(allowed, PilotProfile.PhoneAllowed(method, new PathString(path)));

    // ---- configuration: caps, generated ids, nothing from the tablet ----

    [Fact]
    public void ConfigurationIsNormalizedAndOffByDefault()
    {
        var fresh = new PilotControlsConfig();
        Assert.False(fresh.ObsControls); Assert.False(fresh.QuickLaunch); Assert.Empty(fresh.Shortcuts); Assert.Empty(fresh.ObsMics);

        var c = new PilotControlsConfig
        {
            ObsMics = [" Mic ", "Mic", "", new string('x', 101), .. Enumerable.Range(0, 20).Select(i => "m" + i)],
            Shortcuts = [.. Enumerable.Range(0, 20).Select(i => new QuickShortcutConfig { Id = "same", Name = "", Path = @" ""C:\a\b\tool" + i + @".exe"" ", Arguments = "a\nb" })],
        };
        PilotControlsConfig.Normalized(c);
        Assert.Equal(PilotControlsConfig.MaxMics, c.ObsMics.Count); Assert.Equal("Mic", c.ObsMics[0]);
        Assert.Equal(PilotControlsConfig.MaxShortcuts, c.Shortcuts.Count);
        Assert.All(c.Shortcuts, s => { Assert.True(QuickShortcutConfig.ValidId(s.Id)); Assert.Null(s.Arguments); Assert.DoesNotContain('"', s.Path); Assert.NotEmpty(s.Name); });
        Assert.Equal(c.Shortcuts.Count, c.Shortcuts.Select(s => s.Id).Distinct().Count());
    }

    // ---- what may be started ----

    [Fact]
    public void OnlyAnExistingLocalExeThatIsNotAShellCanBeAShortcut()
    {
        Assert.Null(QuickLaunch.Usable(Exe()));
        Assert.Equal("missing", QuickLaunch.Usable(Path.Combine(_dir, "nope.exe")));
        Assert.Equal("not-exe", QuickLaunch.Usable(Exe("script.bat")));
        Assert.Equal("not-exe", QuickLaunch.Usable(Exe("doc.lnk")));
        Assert.Equal("denied", QuickLaunch.Usable(Exe("cmd.exe")));
        Assert.Equal("denied", QuickLaunch.Usable(Exe("PowerShell.EXE")));
        Assert.Equal("denied", QuickLaunch.Usable(Exe("wscript.exe")));
        Assert.Null(QuickLaunch.Usable(Exe("explorer.exe")));                  // File Explorer started with no arguments is allowed
        Assert.NotNull(QuickLaunch.Usable(@"app.exe"));                       // relative: would search the PATH
        Assert.NotNull(QuickLaunch.Usable("https://example.com/a.exe"));
        Assert.NotNull(QuickLaunch.Usable("//server/share/a.exe"));
        Assert.NotNull(QuickLaunch.Usable("\\\\server\\share\\a.exe"));
        Assert.NotNull(QuickLaunch.Usable(Path.Combine(_dir, "..", "x.exe")));
        Assert.NotNull(QuickLaunch.Usable(Exe() + "\" /c calc"));
        Assert.NotNull(QuickLaunch.Usable(""));
        Assert.NotNull(QuickLaunch.Usable(null));
        Assert.NotNull(QuickLaunch.Usable(new string('a', 300) + ".exe"));
    }

    // ---- launching ----

    [Fact]
    public void NothingStartsUntilLaunchingIsTurnedOnLocally()
    {
        var s = Shortcut(Exe()); _cfg.Shortcuts = [s];
        var api = Api();
        Assert.Equal(PilotQuickApi.Result.Disabled, api.Launch(new(s.Id)));
        Assert.Empty(_started);
        var list = api.List(); Assert.False(list.Enabled); Assert.Empty(list.Items);
    }

    [Fact]
    public void OnlyAnApprovedEnabledIdStartsTheConfiguredProgram()
    {
        var s = Shortcut(Exe(), args: "--new-window"); var off = Shortcut(Exe("off.exe"), enabled: false);
        _cfg.QuickLaunch = true; _cfg.Shortcuts = [s, off];
        var api = Api();
        Assert.Equal(PilotQuickApi.Result.Invalid, api.Launch(new(null)));
        Assert.Equal(PilotQuickApi.Result.Invalid, api.Launch(new(@"C:\Windows\System32\cmd.exe")));
        Assert.Equal(PilotQuickApi.Result.Invalid, api.Launch(new("q0123456789AB")));       // wrong shape (upper case)
        Assert.Equal(PilotQuickApi.Result.Unknown, api.Launch(new("q0123456789ab")));       // right shape, not approved
        Assert.Equal(PilotQuickApi.Result.Unknown, api.Launch(new(off.Id)));                // approved but disabled
        Assert.Empty(_started);
        Assert.Equal(PilotQuickApi.Result.Ok, api.Launch(new(s.Id)));
        Assert.Equal([s.Path + "|--new-window"], _started);                                  // the PC's own path and arguments
    }

    [Fact]
    public void RepeatedRequestsAreRefusedBrieflyThenAllowed()
    {
        var a = Shortcut(Exe()); var b = Shortcut(Exe("b.exe"));
        _cfg.QuickLaunch = true; _cfg.Shortcuts = [a, b];
        var api = Api();
        Assert.Equal(PilotQuickApi.Result.Ok, api.Launch(new(a.Id)));
        _t += 100; Assert.Equal(PilotQuickApi.Result.TooFast, api.Launch(new(b.Id)));       // another shortcut straight away
        _t += 500; Assert.Equal(PilotQuickApi.Result.Ok, api.Launch(new(b.Id)));
        _t += 1000; Assert.Equal(PilotQuickApi.Result.TooFast, api.Launch(new(a.Id)));      // the same one again
        _t += PilotQuickApi.ShortcutGapMs; Assert.Equal(PilotQuickApi.Result.Ok, api.Launch(new(a.Id)));
        Assert.Equal(3, _started.Count);
    }

    [Fact]
    public void AProgramThatIsAlreadyOpenIsNotStartedAgain()
    {
        var s = Shortcut(Exe()); _cfg.QuickLaunch = true; _cfg.Shortcuts = [s];
        var api = Api();
        _open.Add(s.Path);
        Assert.Equal(PilotQuickApi.Result.AlreadyRunning, api.Launch(new(s.Id)));
        Assert.Empty(_started);
        _open.Clear(); _t += 10_000;
        Assert.Equal(PilotQuickApi.Result.Ok, api.Launch(new(s.Id)));
    }

    [Fact]
    public void ExplorerIsNeverConsideredAlreadyOpen() => Assert.False(QuickLaunch.IsRunning(@"C:\Windows\explorer.exe"));

    [Fact]
    public void AMissingOrReplacedTargetIsReportedNotStarted()
    {
        var path = Exe("gone.exe");
        var s = Shortcut(path); _cfg.QuickLaunch = true; _cfg.Shortcuts = [s];
        var api = Api();
        File.Delete(path);
        Assert.False(api.List().Items.Single().Available);
        Assert.Equal(PilotQuickApi.Result.Unavailable, api.Launch(new(s.Id)));
        Assert.Empty(_started);
        // a shortcut edited on the PC into a shell is refused at launch too
        s.Path = Exe("cmd.exe"); _t += 10_000;
        Assert.Equal(PilotQuickApi.Result.Unavailable, api.Launch(new(s.Id)));
    }

    [Fact]
    public void TheListCarriesNoPathArgumentOrCommand()
    {
        var s = Shortcut(Exe("secret-tool.exe"), args: "--token=abc"); s.Name = "Tool";
        _cfg.QuickLaunch = true; _cfg.Shortcuts = [s, Shortcut(Exe("b.exe"), order: 5), Shortcut(Exe("hidden.exe"), enabled: false)];
        var json = JsonSerializer.Serialize(Api().List(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.DoesNotContain(_dir, json); Assert.DoesNotContain("secret-tool", json); Assert.DoesNotContain("token", json);
        Assert.DoesNotContain("hidden", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"name\":\"Tool\"", json);
        Assert.Equal(2, Api().List().Items.Count);
    }

    [Fact]
    public void ShortcutsFollowTheConfiguredOrder()
    {
        var a = Shortcut(Exe("a.exe"), order: 2); a.Name = "A"; var b = Shortcut(Exe("b.exe"), order: 1); b.Name = "B";
        _cfg.QuickLaunch = true; _cfg.Shortcuts = [a, b];
        Assert.Equal(["B", "A"], Api().List().Items.Select(i => i.Name));
    }

    // ---- OBS writes through the tablet API ----

    private bool _obsOn;
    private readonly List<string> _obsLog = [];
    private PilotMediaApi ObsApi() => new(new PilotMediaSources(() => null, () => null, _ => Task.FromResult(false),
        () => new DeckAudio(false, null, [], []), (_, _, _) => false, (_, _, _) => false,
        () => new ObsSnapshot(true, null, false, 0, false, false, 0, "A", ["A", "B"], null, null, false, [new ObsMic("Mic", false)]), () => true, () => false,
        (scene, _) => { _obsLog.Add("scene:" + scene); return Task.FromResult(ObsWrite.Ok); },
        (name, muted, _) => { _obsLog.Add($"mic:{name}:{muted}"); return Task.FromResult(ObsWrite.Ok); }, () => _obsOn), [1, 2, 3], () => _t);

    [Fact]
    public async Task TheTabletsObsWritesNeedTheirOwnSwitchAndStrictBodies()
    {
        var api = ObsApi();
        Assert.Equal(PilotMediaApi.Result.Disabled, await api.ObsScene(new("B"), default));
        Assert.Equal(PilotMediaApi.Result.Disabled, await api.ObsMic(new("Mic", true), default));
        Assert.Empty(_obsLog);
        _obsOn = true;
        Assert.Equal(PilotMediaApi.Result.Invalid, await api.ObsScene(new(""), default));
        Assert.Equal(PilotMediaApi.Result.Invalid, await api.ObsMic(new("Mic", null), default));   // explicit mute or unmute, never a toggle
        _t += 1000;
        Assert.Equal(PilotMediaApi.Result.Ok, await api.ObsScene(new("B"), default));
        Assert.Equal(PilotMediaApi.Result.TooFast, await api.ObsScene(new("A"), default));
        _t += 1000;
        Assert.Equal(PilotMediaApi.Result.Ok, await api.ObsMic(new("Mic", true), default));
        Assert.Equal(["scene:B", "mic:Mic:True"], _obsLog);
        var json = JsonSerializer.Serialize(api.Obs(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"controlsEnabled\":true", json); Assert.Contains("\"mics\":[{\"name\":\"Mic\",\"muted\":false}]", json);
        Assert.DoesNotContain("password", json, StringComparison.OrdinalIgnoreCase);
    }
}
