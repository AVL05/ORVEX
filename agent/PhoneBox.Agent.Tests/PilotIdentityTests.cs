using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace PhoneBox.Agent.Tests;

/// <summary>Phase 13A: real project names, chat titles and the shortened working directory reach the pilot tablet only on the owner's switches.</summary>
public sealed class PilotIdentityTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "orvex-identity-" + Guid.NewGuid().ToString("N"));
    public PilotIdentityTests() => Directory.CreateDirectory(Path.Combine(_dir, "sessions"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private const string Home = @"C:\Users\SENTINEL_USER\Documents\Work\ORVEX";
    private static AgentSession Claude(string id, long started, string title = "Fix the pairing flow", string cwd = Home) =>
        new("claude:" + id, "claude", "n", "ORVEX", "busy", null, 1, started, Title: title, Cwd: cwd);

    private static PilotApi Api(PilotControlsConfig controls, params AgentSession[] sessions) =>
        new(new PilotSources(() => null, () => sessions, () => [], () => new AgentConfig { PilotControls = controls }, () => "v", () => (0, 0)),
            new RequestGate(1, [], null!, null, null!, _ => false, NullLogger.Instance, pilot: true), 1);

    private static string Json(PilotWorkDto w) => JsonSerializer.Serialize(w, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    [Fact]
    public void EverythingIsOffByDefaultAndTheTabletGetsAliases()
    {
        var w = Api(new PilotControlsConfig(), Claude("a", 1)).Work();
        var s = Assert.Single(w.Sessions);
        Assert.Equal("Project 1", s.Project);
        Assert.Null(s.Title); Assert.Null(s.Dir);
        var json = Json(w);
        Assert.DoesNotContain("ORVEX", json); Assert.DoesNotContain("pairing", json); Assert.DoesNotContain("SENTINEL_USER", json);
    }

    [Fact]
    public void EachSwitchOpensOnlyItsOwnDetail()
    {
        var projects = Assert.Single(Api(new PilotControlsConfig { ShowProjectNames = true }, Claude("a", 1)).Work().Sessions);
        Assert.Equal("ORVEX", projects.Project); Assert.Null(projects.Title); Assert.Null(projects.Dir);
        var titles = Assert.Single(Api(new PilotControlsConfig { ShowSessionTitles = true }, Claude("a", 1)).Work().Sessions);
        Assert.Equal("Project 1", titles.Project); Assert.Equal("Fix the pairing flow", titles.Title); Assert.Null(titles.Dir);
        var dirs = Assert.Single(Api(new PilotControlsConfig { ShowWorkingDirectory = true }, Claude("a", 1)).Work().Sessions);
        Assert.Equal("Project 1", dirs.Project); Assert.Null(dirs.Title); Assert.Equal(@"Work\ORVEX", dirs.Dir);
    }

    [Fact]
    public void TheWorkingDirectoryIsNeverAnAbsolutePath()
    {
        var json = Json(Api(new PilotControlsConfig { ShowWorkingDirectory = true, ShowProjectNames = true }, Claude("a", 1)).Work());
        Assert.DoesNotContain("SENTINEL_USER", json); Assert.DoesNotContain(@"C:", json); Assert.DoesNotContain("Documents", json);
        Assert.Equal(@"home\me", PilotApi.ShortDir("/home/me"));
        Assert.Equal("x", PilotApi.ShortDir(@"C:\x"));
        Assert.Null(PilotApi.ShortDir(@"C:\")); Assert.Null(PilotApi.ShortDir(null));
    }

    [Fact]
    public void TwoSessionsOfOneProjectGetTheirOwnIdAndAStableSlot()
    {
        var api = Api(new PilotControlsConfig { ShowProjectNames = true }, Claude("late", 20), Claude("early", 10));
        var rows = api.Work().Sessions;
        Assert.Equal(2, rows.Select(r => r.Id).Distinct().Count());
        Assert.All(rows, r => Assert.Equal(2, r.Siblings));
        Assert.Equal(2, rows[0].Slot); Assert.Equal(1, rows[1].Slot); // "late" started second
        Assert.Equal(rows.Select(r => r.Slot), api.Work().Sessions.Select(r => r.Slot));
    }

    [Fact]
    public void TitlesLoseControlCharactersAndStayShort()
    {
        var s = Assert.Single(Api(new PilotControlsConfig { ShowSessionTitles = true }, Claude("a", 1, "line1\nline2\u0007" + new string('x', 500))).Work().Sessions);
        Assert.DoesNotContain(s.Title!, c => char.IsControl(c));
        Assert.True(s.Title!.Length <= SessionMonitor.MaxTitleChars);
    }

    [Fact]
    public void TheWorkFrameTellsTheTabletWhichDetailsAreOn()
    {
        var w = Api(new PilotControlsConfig { ShowSessionTitles = true }, Claude("a", 1)).Work();
        Assert.Equal(new PilotIdentityDto(false, true, false), w.Identity);
    }

    [Fact]
    public void CodexTitlesComeFromTheThreadIndexOnlyWhenAsked()
    {
        const string id = "01a25b9e-c026-7000-8000-0123456789ab";
        var file = Path.Combine(_dir, "sessions", $"rollout-2026-12-09T17-24-20-{id}.jsonl");
        File.WriteAllText(file, JsonSerializer.Serialize(new { type = "session_meta", payload = new { cwd = @"C:\w\ORVEX", id } }) + "\n"
            + JsonSerializer.Serialize(new { type = "event_msg", payload = new { type = "user_message", message = "PRIVATE PROMPT" } }) + "\n");
        File.WriteAllText(Path.Combine(_dir, "session_index.jsonl"),
            JsonSerializer.Serialize(new { id, thread_name = "Old name", updated_at = "2026-12-09T10:00:00Z" }) + "\n"
            + JsonSerializer.Serialize(new { id = "other", thread_name = "Not mine", updated_at = "x" }) + "\n"
            + JsonSerializer.Serialize(new { id, thread_name = "Wire up the tablet", updated_at = "2026-12-09T11:00:00Z" }) + "\n");
        var monitor = new SessionMonitor(NullLogger<SessionMonitor>.Instance);
        var with = Assert.Single(monitor.ReadCodex(Path.Combine(_dir, "sessions"), titles: true));
        Assert.Equal("Wire up the tablet", with.Title); // the last entry of the id wins
        Assert.Equal(@"C:\w\ORVEX", with.Cwd);
        Assert.DoesNotContain("PRIVATE", JsonSerializer.Serialize(with));
        Assert.Null(Assert.Single(monitor.ReadCodex(Path.Combine(_dir, "sessions"), titles: false)).Title);
    }

    [Fact]
    public void OtherConsumersNeverGetTheWorkingDirectoryOrACodexTitle()
    {
        var monitor = new SessionMonitor(NullLogger<SessionMonitor>.Instance)
        {
            Sessions = [Claude("a", 1), new("codex:x", "codex", "n", "P", "idle", null, 1, 1, Title: "T", Cwd: Home)],
        };
        Assert.All(monitor.Snapshot(), s => { Assert.Null(s.Cwd); if (s.Tool == "codex") Assert.Null(s.Title); });
        Assert.All(monitor.PilotSnapshot(), s => Assert.NotNull(s.Cwd));
    }
}
