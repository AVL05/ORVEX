using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ORVEX.Agent;

// Multimedia for the pilot tablet (Phase 07). Reads are always available over the USB tunnel; the six writes below exist only
// while PilotControls.MediaControls is turned on in the PC's own config. Every DTO is explicit: nothing is copied from the
// monitors by reflection, no path / command line / process name / device id / OBS setting leaves the PC.

internal sealed record PilotMediaDto(bool Available, string? App, string? Title, string? Artist, string? Album, string State, long PosMs, long DurMs,
    long AgeMs, int ArtId, bool CanPlayPause, bool CanNext, bool CanPrev, bool ControlsEnabled);

internal sealed record PilotOutputDto(string Name, int Volume, bool Muted);
internal sealed record PilotAudioSessionDto(string Id, string Name, int Volume, bool Muted, bool Active);
/// <summary>An output device the owner can switch to: a per-run opaque id and its name, never the Windows device id.</summary>
internal sealed record PilotOutputChoiceDto(string Id, string Name, bool Current);
internal sealed record PilotAudioDto(bool Available, PilotOutputDto? Output, IReadOnlyList<PilotAudioSessionDto> Sessions, bool ControlsEnabled,
    IReadOnlyList<PilotOutputChoiceDto>? Outputs = null);

internal sealed record PilotObsMicDto(string Name, bool? Muted);
/// <summary>The OBS card: state, scenes, streaming and recording, Studio Mode, the approved microphones, and whether the PC allows the two writes.</summary>
internal sealed record PilotObsDto(string State, bool Streaming, long StreamMs, bool Recording, bool RecordPaused, long RecordMs, string? Scene, IReadOnlyList<string> Scenes,
    bool ControlsEnabled = false, bool? StudioMode = null, IReadOnlyList<PilotObsMicDto>? Mics = null);

/// <summary>Request bodies. Unknown members are refused, so a field that is not listed here can never be smuggled in.</summary>
internal sealed record PilotMediaControlRequest(string? Action);
internal sealed record PilotMasterRequest(int? Volume, bool? Muted);
internal sealed record PilotSessionRequest(string? Id, int? Volume, bool? Muted);
internal sealed record PilotOutputRequest(string? Id);
internal sealed record PilotObsSceneRequest(string? Scene);
internal sealed record PilotObsMicRequest(string? Name, bool? Muted);

internal sealed record PilotMediaSources(Func<MediaSnapshot?> Media, Func<AlbumArt?> Art, Func<string, Task<bool>> Control,
    Func<DeckAudio> Audio, Func<string, int?, bool?, bool> SetDevice, Func<string, int?, bool?, bool> SetSession,
    Func<ObsSnapshot> Obs, Func<bool> ObsEnabled, Func<bool> ControlsEnabled,
    Func<string?, CancellationToken, Task<ObsWrite>>? ObsScene = null, Func<string?, bool?, CancellationToken, Task<ObsWrite>>? ObsMic = null,
    Func<bool>? ObsControlsEnabled = null, Func<string, bool>? SetDefaultOutput = null);

internal sealed class PilotMediaApi(PilotMediaSources src, byte[] salt, Func<long>? clock = null)
{
    internal const int MaxBody = 1024, MaxArtBytes = 512 * 1024, MinWriteGapMs = 60, MaxSessions = 12, MaxOutputs = 6;
    internal static readonly string[] Actions = ["play", "pause", "next", "previous"];
    private static readonly string[] ArtTypes = ["image/png", "image/jpeg", "image/webp", "image/bmp"];
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private static readonly JsonSerializerOptions Out = new(JsonSerializerDefaults.Web);
    private readonly Func<long> _now = clock ?? (() => Environment.TickCount64);
    private readonly object _gate = new();
    private readonly Dictionary<string, long> _lastWrite = [];

    private static string Clip(string? s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s[..n];
    private string Opaque(string real) => "a" + Convert.ToHexString(SHA256.HashData([.. salt, .. Encoding.UTF8.GetBytes(real)]))[..12].ToLowerInvariant();

    // ---- reads ----

    internal PilotMediaDto Media()
    {
        var on = src.ControlsEnabled();
        var m = src.Media();
        if (m is null) return new(false, null, null, null, null, "none", 0, 0, 0, 0, false, false, false, on);
        var art = m.ArtId > 0 && src.Art() is { Bytes.Length: > 0 and <= MaxArtBytes } a && ArtTypes.Contains(a.Mime) ? m.ArtId : 0;
        return new(true, Clip(m.App, 40), Clip(m.Title, 200), Clip(m.Artist, 120), Clip(m.Album, 120), m.Playing ? "playing" : "paused",
            Math.Max(0, m.PosMs), Math.Max(0, m.DurMs), m.AgeMs, art, m.CanPlayPause ?? true, m.CanNext ?? false, m.CanPrev ?? false, on);
    }

    /// <summary>The artwork of the track being shown, only while its id is the one asked for, small and of an image type.</summary>
    internal AlbumArt? Art(int id)
    {
        var m = src.Media();
        if (m is null || id <= 0 || m.ArtId != id) return null;
        return src.Art() is { Bytes.Length: > 0 and <= MaxArtBytes } a && ArtTypes.Contains(a.Mime) ? a : null;
    }

    private (DeckAudio Audio, DeckDevice? Out) Listed()
    {
        var a = src.Audio();
        return (a, a.Devices.FirstOrDefault(d => d.Direction == "output" && d.Default));
    }

    internal PilotAudioDto Audio()
    {
        var on = src.ControlsEnabled();
        var (a, o) = Listed();
        if (!a.Available || o is null) return new(false, null, [], on);
        var sessions = a.Sessions.Where(s => s.DeviceId == o.Id)
            .OrderByDescending(s => s.Active).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Take(MaxSessions)
            .Select(s => new PilotAudioSessionDto(Opaque(s.Id), Clip(s.Name, 40), Math.Clamp(s.Volume, 0, 100), s.Muted, s.Active)).ToList();
        var outputs = a.Devices.Where(d => d.Direction == "output").Take(MaxOutputs).Select(d => new PilotOutputChoiceDto(Opaque(d.Id), Clip(d.Name, 60), d.Id == o.Id)).ToList();
        return new(true, new(Clip(o.Name, 60), Math.Clamp(o.Volume, 0, 100), o.Muted), sessions, on, outputs);
    }

    internal PilotObsDto Obs()
    {
        if (!src.ObsEnabled()) return new("disabled", false, 0, false, false, 0, null, []);
        var o = src.Obs();
        if (!o.Connected) return new(o.Error is { } e && e.Contains("password", StringComparison.OrdinalIgnoreCase) ? "auth" : "disconnected", false, 0, false, false, 0, null, []);
        return new("connected", o.Streaming, Math.Max(0, o.StreamMs), o.Recording, o.RecordPaused, Math.Max(0, o.RecordMs), o.Scene is null ? null : Clip(o.Scene, 60),
            o.Scenes.Take(30).Select(x => Clip(x, 60)).ToList(), src.ObsControlsEnabled?.Invoke() ?? false, o.StudioMode,
            (o.Mics ?? []).Where(m => m.Muted is not null).Take(8).Select(m => new PilotObsMicDto(Clip(m.Name, 60), m.Muted)).ToList());
    }

    // ---- the six writes ----

    internal enum Result { Ok, Disabled, Invalid, Unknown, Unsupported, TooFast, Unavailable, Failed }

    private bool TooFast(string key)
    {
        lock (_gate)
        {
            var now = _now();
            if (_lastWrite.TryGetValue(key, out var last) && now - last < MinWriteGapMs) return true;
            if (_lastWrite.Count > 64) _lastWrite.Clear();
            _lastWrite[key] = now;
            return false;
        }
    }

    internal async Task<Result> ControlMedia(PilotMediaControlRequest r)
    {
        if (!src.ControlsEnabled()) return Result.Disabled;
        if (r.Action is not { } a || !Actions.Contains(a)) return Result.Invalid;
        if (TooFast("media")) return Result.TooFast;
        return await src.Control(a) ? Result.Ok : Result.Unsupported;
    }

    internal Result SetMaster(PilotMasterRequest r)
    {
        if (!src.ControlsEnabled()) return Result.Disabled;
        if ((r.Volume is null && r.Muted is null) || r.Volume is < 0 or > 100) return Result.Invalid;
        if (TooFast("master")) return Result.TooFast;
        var (a, o) = Listed();
        if (!a.Available || o is null) return Result.Unknown;
        return src.SetDevice(o.Id, r.Volume, r.Muted) ? Result.Ok : Result.Unsupported;
    }

    internal Result SetSession(PilotSessionRequest r)
    {
        if (!src.ControlsEnabled()) return Result.Disabled;
        if (r.Id is not { Length: 13 } id || id[0] != 'a' || !id.Skip(1).All(Uri.IsHexDigit)) return Result.Invalid;
        if ((r.Volume is null && r.Muted is null) || r.Volume is < 0 or > 100) return Result.Invalid;
        if (TooFast("s:" + id)) return Result.TooFast;
        var (a, o) = Listed();
        if (!a.Available || o is null) return Result.Unknown;
        var real = a.Sessions.FirstOrDefault(s => s.DeviceId == o.Id && Opaque(s.Id) == id);
        if (real is null) return Result.Unknown; // the session ended meanwhile: not an error worth more than this
        return src.SetSession(real.Id, r.Volume, r.Muted) ? Result.Ok : Result.Unsupported;
    }

    /// <summary>Makes one of the listed outputs the default one; the tablet names it by the opaque id it was given.</summary>
    internal Result SetOutput(PilotOutputRequest r)
    {
        if (!src.ControlsEnabled() || src.SetDefaultOutput is null) return Result.Disabled;
        if (r.Id is not { Length: 13 } id || id[0] != 'a' || !id.Skip(1).All(Uri.IsHexDigit)) return Result.Invalid;
        if (TooFast("output")) return Result.TooFast;
        var real = src.Audio().Devices.FirstOrDefault(d => d.Direction == "output" && Opaque(d.Id) == id);
        if (real is null) return Result.Unknown; // unplugged since it was listed
        return src.SetDefaultOutput(real.Id) ? Result.Ok : Result.Unsupported;
    }

    private static Result From(ObsWrite w) => w switch
    {
        ObsWrite.Ok => Result.Ok, ObsWrite.Disabled => Result.Disabled, ObsWrite.Invalid => Result.Invalid, ObsWrite.Unknown => Result.Unknown,
        ObsWrite.NotConnected => Result.Unavailable, _ => Result.Failed,
    };

    /// <summary>Changes the OBS program scene (a name OBS listed); only while PilotControls.ObsControls is on.</summary>
    internal async Task<Result> ObsScene(PilotObsSceneRequest r, CancellationToken ct)
    {
        if (src.ObsScene is null || src.ObsControlsEnabled?.Invoke() != true) return Result.Disabled;
        if (string.IsNullOrEmpty(r.Scene) || r.Scene.Length > 100) return Result.Invalid;
        if (TooFast("obs-scene")) return Result.TooFast;
        return From(await src.ObsScene(r.Scene, ct));
    }

    /// <summary>Mutes or unmutes an approved OBS microphone, explicitly (never a toggle).</summary>
    internal async Task<Result> ObsMic(PilotObsMicRequest r, CancellationToken ct)
    {
        if (src.ObsMic is null || src.ObsControlsEnabled?.Invoke() != true) return Result.Disabled;
        if (string.IsNullOrEmpty(r.Name) || r.Name.Length > 100 || r.Muted is null) return Result.Invalid;
        if (TooFast("obs-mic")) return Result.TooFast;
        return From(await src.ObsMic(r.Name, r.Muted, ct));
    }

    // ---- HTTP ----

    private static int Status(Result r) => r switch
    {
        Result.Ok => 200, Result.Disabled => 403, Result.Invalid => 400, Result.Unknown => 404, Result.Unsupported => 409, Result.Unavailable => 409, Result.Failed => 502, _ => 429,
    };

    private static string Code(Result r) => r switch
    {
        Result.Ok => "ok", Result.Disabled => "controls-disabled", Result.Invalid => "invalid", Result.Unknown => "unknown-target", Result.Unsupported => "unsupported", Result.Unavailable => "unavailable", Result.Failed => "failed", _ => "too-fast",
    };

    private static async Task<T?> ReadBody<T>(HttpContext ctx) where T : class
    {
        var req = ctx.Request;
        if (req.ContentType is null || !req.ContentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase)) return null;
        if (req.ContentLength is null or > MaxBody) return null;
        var buf = new byte[MaxBody + 1]; var n = 0;
        while (n < buf.Length) { var k = await req.Body.ReadAsync(buf.AsMemory(n), ctx.RequestAborted); if (k == 0) break; n += k; }
        if (n == 0 || n > MaxBody) return null;
        try { return JsonSerializer.Deserialize<T>(buf.AsSpan(0, n), Strict); } catch (JsonException) { return null; }
    }

    private static async Task Json(HttpContext ctx, int status, object dto)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        await ctx.Response.WriteAsync(JsonSerializer.Serialize(dto, dto.GetType(), Out), ctx.RequestAborted);
    }

    /// <summary>Serves one of the multimedia routes (the gate has authenticated the key and the exact path); false when the path is not one of them.</summary>
    public async Task<bool> HandleAsync(HttpContext ctx)
    {
        var path = ctx.Request.Path.Value?.ToLowerInvariant();
        var get = HttpMethods.IsGet(ctx.Request.Method); var post = HttpMethods.IsPost(ctx.Request.Method);
        switch (path)
        {
            case "/api/media" when get: { var dto = Media(); await Json(ctx, 200, dto with { ControlsEnabled = dto.ControlsEnabled && WirelessLink.Offers(ctx, WirelessPerm.Media) }); return true; }
            case "/api/audio" when get: { var dto = Audio(); await Json(ctx, 200, dto with { ControlsEnabled = dto.ControlsEnabled && WirelessLink.Offers(ctx, WirelessPerm.Media) }); return true; }
            case "/api/obs" when get: { var dto = Obs(); await Json(ctx, 200, dto with { ControlsEnabled = dto.ControlsEnabled && WirelessLink.Offers(ctx, WirelessPerm.Obs) }); return true; }
            case "/api/media/art" when get:
                if (!int.TryParse(ctx.Request.Query["id"], out var id) || Art(id) is not { } art) { ctx.Response.StatusCode = 404; return true; }
                ctx.Response.ContentType = art.Mime;
                ctx.Response.Headers.CacheControl = "private, max-age=86400, immutable";
                ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
                await ctx.Response.Body.WriteAsync(art.Bytes, ctx.RequestAborted);
                return true;
            case "/api/media/control" when post:
            {
                var b = await ReadBody<PilotMediaControlRequest>(ctx);
                var r = b is null ? Result.Invalid : await ControlMedia(b);
                await Json(ctx, Status(r), new { ok = r == Result.Ok, error = r == Result.Ok ? null : Code(r) }); return true;
            }
            case "/api/audio/master" when post:
            {
                var b = await ReadBody<PilotMasterRequest>(ctx);
                var r = b is null ? Result.Invalid : SetMaster(b);
                await Json(ctx, Status(r), new { ok = r == Result.Ok, error = r == Result.Ok ? null : Code(r) }); return true;
            }
            case "/api/audio/session" when post:
            {
                var b = await ReadBody<PilotSessionRequest>(ctx);
                var r = b is null ? Result.Invalid : SetSession(b);
                await Json(ctx, Status(r), new { ok = r == Result.Ok, error = r == Result.Ok ? null : Code(r) }); return true;
            }
            case "/api/audio/output" when post:
            {
                var b = await ReadBody<PilotOutputRequest>(ctx);
                var r = b is null ? Result.Invalid : SetOutput(b);
                await Json(ctx, Status(r), new { ok = r == Result.Ok, error = r == Result.Ok ? null : Code(r) }); return true;
            }
            case "/api/obs/scene" when post:
            {
                var b = await ReadBody<PilotObsSceneRequest>(ctx);
                var r = b is null ? Result.Invalid : await ObsScene(b, ctx.RequestAborted);
                await Json(ctx, Status(r), new { ok = r == Result.Ok, error = r == Result.Ok ? null : Code(r) }); return true;
            }
            case "/api/obs/mic" when post:
            {
                var b = await ReadBody<PilotObsMicRequest>(ctx);
                var r = b is null ? Result.Invalid : await ObsMic(b, ctx.RequestAborted);
                await Json(ctx, Status(r), new { ok = r == Result.Ok, error = r == Result.Ok ? null : Code(r) }); return true;
            }
            case "/api/media" or "/api/audio" or "/api/obs" or "/api/media/art" or "/api/media/control" or "/api/audio/master" or "/api/audio/session" or "/api/obs/scene" or "/api/obs/mic" or "/api/audio/output":
                ctx.Response.StatusCode = 405; return true;
            default: return false;
        }
    }
}
