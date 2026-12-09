using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Xunit;
using PhoneBox.Agent;

namespace PhoneBox.Agent.Tests;

public class PilotMediaTests
{
    private bool _on;
    private long _t = 1000;
    private readonly List<string> _log = [];
    private DeckAudio _audio = new(true, null,
        [new("DEV1", "Speakers (Realtek)", "output", true, 40, false, 0, 2), new("DEV2", "Headset", "output", false, 90, false, 0, 2), new("MIC", "Mic", "input", true, 50, false, 0, 1)],
        [new(@"{0.0.0}.{a}|\Device\HarddiskVolume3\Users\me\AppData\Spotify\Spotify.exe%b1", "Spotify", 4242, "DEV1", 55, false, 0.3, "Spotify", true),
         new(@"{0.0.0}.{b}|\Device\HarddiskVolume3\Windows\chrome.exe%b2", "Google Chrome", 100, "DEV1", 80, true, 0, "chrome", false),
         new("other-device-session", "Game", 7, "DEV2", 70, false, 0, "game", true)]);
    private MediaSnapshot? _media = new("Spotify", "Song", "Artist", "Album", true, 30_000, 200_000, 3, false) { CanPlayPause = true, CanNext = true, CanPrev = false };
    private AlbumArt? _art = new([1, 2, 3], "image/jpeg");
    private ObsSnapshot _obs = new(true, null, false, 0, true, false, 61_000, "Game", ["Game", "Chat"], true, "Mic");
    private bool _obsOn = true, _mediaOk = true;

    private PilotMediaApi Api() => new(new PilotMediaSources(() => _media, () => _art, a => { _log.Add("media:" + a); return Task.FromResult(_mediaOk); },
        () => _audio, (id, v, m) => { _log.Add($"dev:{id}:{v}:{m}"); return true; }, (id, v, m) => { _log.Add($"ses:{id}:{v}:{m}"); return true; },
        () => _obs, () => _obsOn, () => _on), [9, 9, 9, 9], () => _t);

    // ---- reads: explicit DTOs, nothing sensitive ----

    [Fact]
    public void TheMediaDtoCarriesWhatTheNowPlayingCardNeedsAndNothingElse()
    {
        var json = JsonSerializer.Serialize(Api().Media(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"app\":\"Spotify\"", json); Assert.Contains("\"state\":\"playing\"", json); Assert.Contains("\"artId\":3", json);
        Assert.Contains("\"canNext\":true", json); Assert.Contains("\"canPrev\":false", json);
        foreach (var bad in new[] { "sourceId", "path", "exe" }) Assert.DoesNotContain(bad, json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NoPlayerIsReportedAsNoneNotInvented()
    {
        _media = null;
        var m = Api().Media();
        Assert.False(m.Available); Assert.Equal("none", m.State); Assert.Null(m.Title); Assert.False(m.CanNext);
    }

    [Fact]
    public void ArtworkIsServedOnlyForTheCurrentTrackSmallAndAsAnImage()
    {
        var api = Api();
        Assert.NotNull(api.Art(3));
        Assert.Null(api.Art(2));                                   // another track's id
        Assert.Null(api.Art(0));
        _art = new(new byte[PilotMediaApi.MaxArtBytes + 1], "image/png"); Assert.Null(api.Art(3)); Assert.Equal(0, api.Media().ArtId); // too big
        _art = new([1], "text/html"); Assert.Null(api.Art(3));      // not an image type
    }

    [Fact]
    public void TheMixerShowsTheDefaultOutputWithOpaqueSessionIdsAndNoPaths()
    {
        var a = Api().Audio();
        Assert.Equal("Speakers (Realtek)", a.Output!.Name); Assert.Equal(40, a.Output.Volume);
        Assert.Equal(2, a.Sessions.Count);                         // the other device's session is not listed
        Assert.Equal("Spotify", a.Sessions[0].Name);               // active first
        Assert.All(a.Sessions, s => Assert.Matches("^a[0-9a-f]{12}$", s.Id));
        var json = JsonSerializer.Serialize(a, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        foreach (var bad in new[] { "Harddisk", "chrome.exe", "Spotify.exe", "DEV1", "4242", "pid" }) Assert.DoesNotContain(bad, json, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(a.Sessions[0].Id, Api().Audio().Sessions[0].Id); // stable for one agent run
        Assert.NotEqual(a.Sessions[0].Id, new PilotMediaApi(Api2Sources(), [1, 2, 3, 4], () => _t).Audio().Sessions[0].Id); // a different salt, different ids
    }

    private PilotMediaSources Api2Sources() => new(() => _media, () => _art, _ => Task.FromResult(true), () => _audio, (_, _, _) => true, (_, _, _) => true, () => _obs, () => _obsOn, () => _on);

    [Fact]
    public void ObsIsReadOnlyAndSaysWhyItIsNotThere()
    {
        var api = Api();
        var o = api.Obs();
        Assert.Equal("connected", o.State); Assert.True(o.Recording); Assert.Equal(61_000, o.RecordMs); Assert.Equal("Game", o.Scene); Assert.Equal(2, o.Scenes.Count);
        var json = JsonSerializer.Serialize(o, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        foreach (var bad in new[] { "password", "url", "micName", "micMuted" }) Assert.DoesNotContain(bad, json, StringComparison.OrdinalIgnoreCase);
        _obs = new(false, "OBS asks for a password (Settings)", false, 0, false, false, 0, null, [], null, null); Assert.Equal("auth", api.Obs().State);
        _obs = new(false, "OBS is not running or its WebSocket server is off", false, 0, false, false, 0, null, [], null, null); Assert.Equal("disconnected", api.Obs().State);
        _obsOn = false; Assert.Equal("disabled", api.Obs().State);
    }

    // ---- writes: off by default, bounded, validated ----

    [Fact]
    public async Task EverythingIsRefusedWhileTheControlsAreOff()
    {
        var api = Api();
        Assert.Equal(PilotMediaApi.Result.Disabled, await api.ControlMedia(new("pause")));
        Assert.Equal(PilotMediaApi.Result.Disabled, api.SetMaster(new(10, null)));
        Assert.Equal(PilotMediaApi.Result.Disabled, api.SetSession(new("a0123456789ab", 10, null)));
        Assert.Empty(_log);
        Assert.False(api.Media().ControlsEnabled);
    }

    [Theory]
    [InlineData("play")] [InlineData("pause")] [InlineData("next")] [InlineData("previous")]
    public async Task OnlyTheFourPlaybackOperationsAreAccepted(string action)
    {
        _on = true;
        Assert.Equal(PilotMediaApi.Result.Ok, await Api().ControlMedia(new(action)));
        Assert.Equal(["media:" + action], _log);
    }

    [Theory]
    [InlineData("seek")] [InlineData("playpause")] [InlineData("stop")] [InlineData("")] [InlineData(null)] [InlineData("PLAY")] [InlineData("play ")] [InlineData("keys:VK_MEDIA_NEXT")]
    public async Task AnythingElseIsInvalid(string? action)
    {
        _on = true;
        Assert.Equal(PilotMediaApi.Result.Invalid, await Api().ControlMedia(new(action)));
        Assert.Empty(_log);
    }

    [Fact]
    public async Task APlayerThatCannotDoItReportsUnsupportedNotSuccess()
    {
        _on = true; _mediaOk = false;
        Assert.Equal(PilotMediaApi.Result.Unsupported, await Api().ControlMedia(new("next")));
    }

    [Fact]
    public void MasterVolumeAndMuteAreBoundedAndGoToTheDefaultOutputOnly()
    {
        _on = true;
        var api = Api();
        Assert.Equal(PilotMediaApi.Result.Ok, api.SetMaster(new(35, null)));
        _t += 100; Assert.Equal(PilotMediaApi.Result.Ok, api.SetMaster(new(null, true)));
        _t += 100; Assert.Equal(PilotMediaApi.Result.Invalid, api.SetMaster(new(101, null)));
        _t += 100; Assert.Equal(PilotMediaApi.Result.Invalid, api.SetMaster(new(-1, null)));
        _t += 100; Assert.Equal(PilotMediaApi.Result.Invalid, api.SetMaster(new(null, null)));
        Assert.Equal(["dev:DEV1:35:", "dev:DEV1::True"], _log);
    }

    [Fact]
    public void SessionWritesNeedAnIdTheAgentIssuedAndSurviveAVanishedSession()
    {
        _on = true;
        var api = Api();
        var id = api.Audio().Sessions[0].Id;
        Assert.Equal(PilotMediaApi.Result.Ok, api.SetSession(new(id, 20, null)));
        Assert.Equal(@"ses:{0.0.0}.{a}|\Device\HarddiskVolume3\Users\me\AppData\Spotify\Spotify.exe%b1:20:", _log[0]); // the real id stays inside
        _t += 100; Assert.Equal(PilotMediaApi.Result.Unknown, api.SetSession(new("a0123456789ab", 20, null))); // well-formed but never issued
        _t += 100; Assert.Equal(PilotMediaApi.Result.Invalid, api.SetSession(new(@"{0.0.0}.{a}|Spotify.exe", 20, null)));
        _t += 100; Assert.Equal(PilotMediaApi.Result.Invalid, api.SetSession(new(id, 300, null)));
        _t += 100; Assert.Equal(PilotMediaApi.Result.Invalid, api.SetSession(new(null, 20, null)));
        _t += 100; Assert.Equal(PilotMediaApi.Result.Invalid, api.SetSession(new(id, null, null)));
        _audio = _audio with { Sessions = [] };                    // the application closes
        _t += 100; Assert.Equal(PilotMediaApi.Result.Unknown, api.SetSession(new(id, 20, null)));
    }

    [Fact]
    public void VolumeWritesAreThrottledPerTarget()
    {
        _on = true;
        var api = Api();
        var id = api.Audio().Sessions[0].Id;
        Assert.Equal(PilotMediaApi.Result.Ok, api.SetMaster(new(10, null)));
        Assert.Equal(PilotMediaApi.Result.TooFast, api.SetMaster(new(11, null)));       // same target, too soon
        Assert.Equal(PilotMediaApi.Result.Ok, api.SetSession(new(id, 10, null)));        // another target: its own clock
        _t += PilotMediaApi.MinWriteGapMs;
        Assert.Equal(PilotMediaApi.Result.Ok, api.SetMaster(new(12, null)));
    }

    // ---- HTTP: content type, size, unknown members, status codes ----

    private static async Task<(int Status, string Body)> Post(PilotMediaApi api, string path, string body, string contentType = "application/json")
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "POST"; ctx.Request.Path = path; ctx.Request.ContentType = contentType;
        var bytes = Encoding.UTF8.GetBytes(body);
        ctx.Request.Body = new MemoryStream(bytes); ctx.Request.ContentLength = bytes.Length;
        var resp = new MemoryStream(); ctx.Response.Body = resp;
        Assert.True(await api.HandleAsync(ctx));
        return (ctx.Response.StatusCode, Encoding.UTF8.GetString(resp.ToArray()));
    }

    [Fact]
    public async Task TheRoutesAnswerWithTheRightStatusCodes()
    {
        var api = Api();
        Assert.Equal(403, (await Post(api, "/api/media/control", "{\"action\":\"pause\"}")).Status);        // off by default
        _on = true;
        Assert.Equal(200, (await Post(api, "/api/media/control", "{\"action\":\"pause\"}")).Status);
        Assert.Equal(400, (await Post(api, "/api/media/control", "{\"action\":\"pause\",\"extra\":1}")).Status); // unknown member
        Assert.Equal(400, (await Post(api, "/api/media/control", "{\"action\":\"pause\"}", "text/plain")).Status);
        Assert.Equal(400, (await Post(api, "/api/media/control", "not json")).Status);
        Assert.Equal(400, (await Post(api, "/api/media/control", "{\"action\":\"" + new string('x', 600) + "\"}")).Status); // oversized
        _t += 100; Assert.Equal(200, (await Post(api, "/api/audio/master", "{\"volume\":30}")).Status);
        _t += 100; Assert.Equal(400, (await Post(api, "/api/audio/master", "{\"volume\":\"loud\"}")).Status);
        _t += 100; Assert.Equal(400, (await Post(api, "/api/audio/master", "{\"deviceId\":\"DEV2\",\"volume\":30}")).Status); // cannot pick another device
        _t += 100; Assert.Equal(404, (await Post(api, "/api/audio/session", "{\"id\":\"a0123456789ab\",\"volume\":30}")).Status);
        Assert.Equal(429, (await Post(api, "/api/audio/session", "{\"id\":\"a0123456789ab\",\"volume\":31}")).Status);
        Assert.Equal(["media:pause", "dev:DEV1:30:"], _log);
    }

    [Theory]
    [InlineData("GET", "/api/media/control")] [InlineData("GET", "/api/audio/master")] [InlineData("POST", "/api/media")] [InlineData("POST", "/api/obs")] [InlineData("PUT", "/api/audio")]
    public async Task WrongMethodsAreRefused(string method, string path)
    {
        var ctx = new DefaultHttpContext(); ctx.Request.Method = method; ctx.Request.Path = path;
        Assert.True(await Api().HandleAsync(ctx));
        Assert.Equal(405, ctx.Response.StatusCode);
    }

    [Theory]
    [InlineData("/api/obs/start")] [InlineData("/api/obs/request")] [InlineData("/api/media/seek")] [InlineData("/api/audio/device")] [InlineData("/api/volume")]
    public async Task NoOtherRouteIsServed(string path)
    {
        var ctx = new DefaultHttpContext(); ctx.Request.Method = "POST"; ctx.Request.Path = path;
        Assert.False(await Api().HandleAsync(ctx));
    }

    // ---- the gate: exactly these paths and methods ----

    [Theory]
    [InlineData("GET", "/api/media", true)] [InlineData("GET", "/api/media/art", true)] [InlineData("GET", "/api/audio", true)] [InlineData("GET", "/api/obs", true)]
    [InlineData("POST", "/api/media/control", true)] [InlineData("POST", "/api/audio/master", true)] [InlineData("POST", "/api/audio/session", true)]
    [InlineData("POST", "/api/media", false)] [InlineData("POST", "/api/media/play", false)] [InlineData("POST", "/api/volume", false)] [InlineData("POST", "/api/obs/start", false)]
    [InlineData("GET", "/api/media/control", false)] [InlineData("GET", "/api/audio/master", false)] [InlineData("GET", "/api/media/art/", false)] [InlineData("POST", "/api/audio/session/", false)]
    [InlineData("PUT", "/api/audio/master", false)] [InlineData("DELETE", "/api/media/control", false)] [InlineData("POST", "/api/controls/command/volume", false)]
    public void ThePilotProfileOpensOnlyTheExactMultimediaPaths(string method, string path, bool allowed) =>
        Assert.Equal(allowed, PilotProfile.PhoneAllowed(method, new PathString(path)));

    [Fact]
    public void TheControlsAreOffInADefaultConfig() => Assert.False(new AgentConfig().PilotControls.MediaControls);
}
