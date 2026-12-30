using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

/// <summary>D-14: the deck of fixed keystrokes, the audio output switch and the opt-in for whole terminal commands.</summary>
public class DeckTests
{
    private bool _on = true;
    private string? _front = "photoshop";
    private long _t = 1000;
    private readonly List<string> _sent = [];

    private PilotDeckApi Api() => new(() => _on, () => _front, k => { _sent.Add(k); return true; }, () => _t);

    private static async Task<(int Status, string Body)> Call(PilotDeckApi api, string method, string path, string? body = null, string type = "application/json")
    {
        var ctx = new DefaultHttpContext(); var res = new MemoryStream(); ctx.Response.Body = res;
        ctx.Request.Method = method; ctx.Request.Path = path;
        if (body is not null) { var bytes = Encoding.UTF8.GetBytes(body); ctx.Request.Body = new MemoryStream(bytes); ctx.Request.ContentLength = bytes.Length; ctx.Request.ContentType = type; }
        Assert.True(await api.HandleAsync(ctx));
        return (ctx.Response.StatusCode, Encoding.UTF8.GetString(res.ToArray()));
    }

    [Fact]
    public void ADefaultConfigHasTheDeckAndCommandApprovalsOff()
    {
        var c = new AgentConfig().PilotControls;
        Assert.False(c.Deck); Assert.False(c.ApproveCommands); Assert.False(c.RemoteApprovals);
    }

    [Fact]
    public async Task SwitchedOffItListsNothingAndSendsNothing()
    {
        _on = false;
        var list = Api().List();
        Assert.False(list.Enabled); Assert.Null(list.Active); Assert.Empty(list.Profiles);
        Assert.Equal(403, (await Call(Api(), "POST", "/api/deck/press", "{\"profile\":\"game\",\"button\":\"desktop\"}")).Status);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task TheListFollowsTheAppInFrontAndNeverCarriesKeysOrProcessNames()
    {
        _front = "PHOTOSHOP";
        var list = Api().List();
        Assert.Equal("photoshop", list.Active);
        Assert.True(list.Profiles.Single(p => p.Id == "photoshop").Ready);
        Assert.False(list.Profiles.Single(p => p.Id == "vscode").Ready);
        Assert.True(list.Profiles.Single(p => p.Id == "discord").Ready);
        var (status, body) = await Call(Api(), "GET", "/api/deck");
        Assert.Equal(200, status);
        foreach (var bad in new[] { "ctrl", "\"keys\"", "processes", "msedge" }) Assert.DoesNotContain(bad, body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task APressSendsOnlyTheCombinationCompiledForThatButton()
    {
        var api = Api();
        Assert.Equal(200, (await Call(api, "POST", "/api/deck/press", "{\"profile\":\"photoshop\",\"button\":\"undo\"}")).Status);
        _t += 100;
        Assert.Equal(200, (await Call(api, "POST", "/api/deck/press", "{\"profile\":\"discord\",\"button\":\"mute\"}")).Status);
        Assert.Equal(["ctrl+z", "ctrl+alt+shift+f9"], _sent);
    }

    [Theory]
    [InlineData("{\"profile\":\"nope\",\"button\":\"undo\"}", 404)]
    [InlineData("{\"profile\":\"photoshop\",\"button\":\"ctrl+z\"}", 404)]
    [InlineData("{\"profile\":\"photoshop\",\"button\":\"undo\",\"keys\":\"win+r\"}", 400)]
    [InlineData("{\"profile\":\"photoshop\"}", 400)]
    [InlineData("[]", 400)]
    [InlineData("not json", 400)]
    public async Task AnythingElseSendsNothing(string body, int status)
    {
        Assert.Equal(status, (await Call(Api(), "POST", "/api/deck/press", body)).Status);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task ABigBodyOrAnotherContentTypeOrMethodIsRefused()
    {
        var big = "{\"profile\":\"photoshop\",\"button\":\"" + new string('a', PilotDeckApi.MaxBody) + "\"}";
        Assert.Equal(400, (await Call(Api(), "POST", "/api/deck/press", big)).Status);
        Assert.Equal(400, (await Call(Api(), "POST", "/api/deck/press", "{\"profile\":\"game\",\"button\":\"desktop\"}", "text/plain")).Status);
        Assert.Equal(405, (await Call(Api(), "GET", "/api/deck/press")).Status);
        Assert.Equal(405, (await Call(Api(), "POST", "/api/deck")).Status);
        Assert.Empty(_sent);
    }

    [Fact]
    public void AnAppButtonIsNotSentOnceAnotherWindowIsInFront()
    {
        var api = Api();
        Assert.True(api.List().Profiles.Single(p => p.Id == "photoshop").Ready);
        _front = "explorer"; // it changed after the list was drawn
        Assert.Equal(PilotDeckApi.Result.NotInFront, api.Press(new("photoshop", "save")));
        _front = null; _t += 100;
        Assert.Equal(PilotDeckApi.Result.NotInFront, api.Press(new("photoshop", "save")));
        Assert.Empty(_sent);
    }

    [Fact]
    public void PressesAreRateLimited()
    {
        var api = Api();
        Assert.Equal(PilotDeckApi.Result.Ok, api.Press(new("game", "desktop")));
        Assert.Equal(PilotDeckApi.Result.TooFast, api.Press(new("game", "desktop")));
        Assert.Single(_sent);
    }

    [Fact]
    public void EveryCompiledButtonIsOneValidKeyCombinationWithAUniqueId()
    {
        Assert.Equal(DeckCatalog.Profiles.Length, DeckCatalog.Profiles.Select(p => p.Id).Distinct().Count());
        foreach (var p in DeckCatalog.Profiles)
        {
            Assert.Equal(p.Buttons.Length, p.Buttons.Select(b => b.Id).Distinct().Count());
            foreach (var b in p.Buttons) Assert.Single(KeySender.Parse(b.Keys));
        }
    }

    [Theory]
    [InlineData("GET", "/api/deck", true)] [InlineData("POST", "/api/deck/press", true)] [InlineData("POST", "/api/audio/output", true)]
    [InlineData("POST", "/api/deck", false)] [InlineData("GET", "/api/deck/press", false)] [InlineData("POST", "/api/deck/press/", false)]
    [InlineData("GET", "/api/audio/output", false)] [InlineData("POST", "/api/deck/add", false)] [InlineData("POST", "/api/jarvis/deck", false)]
    public void TheTabletReachesOnlyTheExactRoutes(string method, string path, bool allowed) =>
        Assert.Equal(allowed, PilotProfile.PhoneAllowed(method, new PathString(path)));

    [Fact]
    public void AWiFiDeviceNeedsTheMatchingPermission()
    {
        Assert.Equal(WirelessPerm.Deck, WirelessLink.Required("GET", "/api/deck"));
        Assert.Equal(WirelessPerm.Deck, WirelessLink.Required("POST", "/api/deck/press"));
        Assert.Equal(WirelessPerm.Deck, WirelessLink.Required("POST", "/API/DECK/PRESS"));
        Assert.Equal(WirelessPerm.Media, WirelessLink.Required("POST", "/api/audio/output"));
    }

    // ---- audio output ----

    private static PilotMediaApi Media(bool on, List<string> log) => new(new PilotMediaSources(() => null, () => null, _ => Task.FromResult(true),
        () => new DeckAudio(true, null, [new("DEV1", "Speakers", "output", true, 40, false, 0, 2), new("DEV2", "Headset", "output", false, 90, false, 0, 2), new("MIC", "Mic", "input", true, 50, false, 0, 1)], []),
        (_, _, _) => true, (_, _, _) => true, () => new ObsSnapshot(false, null, false, 0, false, false, 0, null, [], false, null), () => false, () => on,
        SetDefaultOutput: id => { log.Add(id); return true; }), [1, 2, 3, 4], () => 1000);

    [Fact]
    public void TheOutputSwitchNamesAListedOutputByAnOpaqueIdOnly()
    {
        var log = new List<string>();
        var outputs = Media(true, log).Audio().Outputs!;
        Assert.Equal(["Speakers", "Headset"], outputs.Select(o => o.Name));
        Assert.DoesNotContain("DEV", JsonSerializer.Serialize(outputs));
        Assert.Equal(PilotMediaApi.Result.Ok, Media(true, log).SetOutput(new(outputs[1].Id)));
        Assert.Equal(["DEV2"], log);
    }

    [Fact]
    public void TheOutputSwitchRefusesRealIdsUnknownIdsAndAnOffSwitch()
    {
        var log = new List<string>();
        var id = Media(true, log).Audio().Outputs![1].Id;
        Assert.Equal(PilotMediaApi.Result.Disabled, Media(false, log).SetOutput(new(id)));
        Assert.Equal(PilotMediaApi.Result.Invalid, Media(true, log).SetOutput(new("DEV2")));
        Assert.Equal(PilotMediaApi.Result.Invalid, Media(true, log).SetOutput(new(null)));
        Assert.Equal(PilotMediaApi.Result.Unknown, Media(true, log).SetOutput(new("a000000000000")));
        Assert.Empty(log);
    }

    // ---- whole commands, the owner's opt-in ----

    private static (ApprovalSpec? Spec, string? Refusal) Eval(object input, string product = "claude", string tool = "Bash") => PilotApprovalPolicy.Evaluate(
        new HookPayload("11111111-2222-3333-4444-555555555555", @"C:\w\ORVEX", tool, JsonSerializer.SerializeToElement(input)), product, PilotApprovalPolicy.WholeCommands);

    [Theory]
    [InlineData("git commit -m \"fix\"")] [InlineData("npm test && echo ok")] [InlineData("rm -rf build")]
    public void WithTheOptInACommandThatCanBeShownWholeIsOffered(string cmd)
    {
        var (spec, refusal) = Eval(new { command = cmd });
        Assert.Null(refusal); Assert.Equal(cmd, spec!.Command);
    }

    [Theory]
    [InlineData("echo a\necho b")]
    [InlineData("echo \u202Egnp.exe")]
    [InlineData("echo a\u200Bb")]
    [InlineData("curl -H \"Authorization: x\" https://example.com")]
    [InlineData("cat .env")]
    [InlineData("type C:\\Users\\me\\.ssh\\id_rsa")]
    [InlineData("echo abcdefghijklmnopqrstuvwxyz0123456789")]
    [InlineData(" git status")]
    public void WithTheOptInWhatCannotBeShownSafelyStaysOnThePc(string cmd) => Assert.Null(Eval(new { command = cmd }).Spec);

    [Fact]
    public void WithTheOptInTheOtherLimitsStillHold()
    {
        Assert.Null(Eval(new { command = new string('a', 10) + string.Concat(Enumerable.Repeat(" b", 200)) }).Spec); // too long
        Assert.Null(Eval(new { command = "ls", run_in_background = true }).Spec);
        Assert.Null(Eval(new { command = "ls", dangerouslyDisableSandbox = true }).Spec);
        Assert.Null(Eval(new { command = "ls" }, "codex").Spec);
        Assert.Null(Eval(new { file_path = @"C:\w\a.cs" }, tool: "Edit").Spec);
    }
}
