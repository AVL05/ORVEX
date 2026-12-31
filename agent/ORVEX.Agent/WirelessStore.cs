using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ORVEX.Agent;

/// <summary>What a paired wireless tablet may do beyond reading telemetry. Granted per device by the owner on this computer; never inherited from USB.</summary>
[Flags]
internal enum WirelessPerm
{
    None = 0,
    Media = 1,
    Obs = 2,
    Quick = 4,
    /// <summary>See and answer (allow once / deny) Claude Code and Codex permission requests; also needs pilotControls.remoteApprovals on the PC.</summary>
    Approvals = 8,
    /// <summary>The per-application deck: fixed key presses on this computer; also needs pilotControls.deck.</summary>
    Deck = 16,
    All = Media | Obs | Quick | Approvals | Deck,
}

/// <summary>The owner's wireless switches, in <c>wireless.json</c> next to the config. Off by default; holds no secret.</summary>
internal sealed class WirelessSettings
{
    public bool Enabled { get; set; }
    public int Port { get; set; } = 8767;
    /// <summary>Adapter ids the owner permitted. Empty means the listener is not opened even when Enabled.</summary>
    public List<string> Interfaces { get; set; } = [];
    /// <summary>"auto", "wifi" or "usb": the computer's advice to the tablet (the tablet's own setting wins).</summary>
    public string PreferredTransport { get; set; } = "auto";

    internal WirelessSettings Copy() => new() { Enabled = Enabled, Port = Port, Interfaces = [.. Interfaces], PreferredTransport = PreferredTransport };
}

internal sealed class WirelessSettingsStore(string path)
{
    private static readonly JsonSerializerOptions Opts = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly Lock _lock = new();
    private WirelessSettings? _cached;

    public WirelessSettings Get()
    {
        lock (_lock) return (_cached ??= Load()).Copy();
    }

    private WirelessSettings Load()
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<WirelessSettings>(File.ReadAllText(path), Opts) is { } s && Valid(s) is null) return s;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new WirelessSettings(); // a missing, unreadable or invalid file means: wireless off
    }

    internal static string? Valid(WirelessSettings s)
    {
        if (s.Port is < 1024 or > 65535) return "port";
        if (s.PreferredTransport is not ("auto" or "wifi" or "usb")) return "transport";
        if (s.Interfaces.Count > 16 || s.Interfaces.Any(i => i.Length is 0 or > 80)) return "interfaces";
        return null;
    }

    /// <summary>Applies <paramref name="change"/> to a copy, validates it and saves it atomically. Returns the problem, or null.</summary>
    public string? Update(Action<WirelessSettings> change, params int[] reservedPorts)
    {
        lock (_lock)
        {
            var copy = (_cached ??= Load()).Copy();
            change(copy);
            copy.Interfaces = copy.Interfaces.Distinct().ToList();
            if (Valid(copy) is { } problem) return problem;
            if (reservedPorts.Contains(copy.Port)) return "port";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try
            {
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(copy, Opts));
                File.Move(tmp, path, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // turning something off must not come back after a restart: a missing file means "wireless off"
                var narrows = !copy.Enabled || copy.Interfaces.Count < Load().Interfaces.Count;
                if (narrows) { _cached = copy; try { File.Delete(path); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { } }
                return "the settings could not be saved";
            }
            _cached = copy;
            return null;
        }
    }
}

/// <summary>A trusted tablet. Only a hash of its secret is kept; the secret itself exists on the tablet and in the one response that created it.</summary>
internal sealed class WirelessDevice
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string SecretHash { get; set; } = "";
    public WirelessPerm Perms { get; set; }
    public long CreatedAt { get; set; }
    public long LastSeen { get; set; }
}

/// <summary>
/// The trusted devices. Stored per Windows user (DPAPI) in <c>wireless-devices.dat</c>; the secrets are 256-bit random values
/// kept only as SHA-256 hashes (they are not passwords, so a slow hash adds nothing). Authenticating compares in constant time.
/// Revoking deletes the record and raises <see cref="Revoked"/>, which closes that device's open streams.
/// </summary>
internal sealed class WirelessDevices
{
    public const int MaxDevices = 8;
    private readonly string _path;
    private readonly Func<long> _clock;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, WirelessDevice> _devices = new(StringComparer.Ordinal);
    private long _persistedSeen;
    private bool _unsaved; // a restriction in force here that the disk may not have: tried again until it is written

    public event Action<string>? Revoked;

    public WirelessDevices(string path, Func<long>? clock = null)
    {
        _path = path;
        _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        Load();
    }

    /// <summary>Present while a restriction (revocation, fewer permissions) is being written. If it survives, the file on disk may still
    /// grant what was taken away, so nothing in it is trusted.</summary>
    private string Pending => _path + ".restricting";

    private void Load()
    {
        try
        {
            if (File.Exists(Pending))
            {
                File.Delete(_path); // the tablets pair again; the alternative is a revoked one coming back
                File.Delete(Pending);
                return;
            }
            if (!File.Exists(_path)) return;
            var raw = File.ReadAllBytes(_path);
            var json = Dpapi.Unprotect(raw);
            if (json is null) return;
            foreach (var d in JsonSerializer.Deserialize<List<WirelessDevice>>(json, JsonSerializerOptions.Web) ?? [])
                if (d.Id.Length > 0 && d.SecretHash.Length > 0) _devices[d.Id] = d;
        }
        catch (Exception e) when (e is IOException or JsonException or CryptographicException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Writes a change that takes rights away. It is applied in memory first and stays applied; on disk it is announced before it is
    /// written, so a failure or a crash in between can never bring the old rights back. False when it could not be saved.
    /// </summary>
    private bool SaveRestriction()
    {
        _unsaved = true;
        var announced = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllBytes(Pending, []);
            announced = true;
            Save();
            File.Delete(Pending);
            _unsaved = false;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            // without the announcement, the only safe state on disk is no file at all
            if (!announced) try { File.Delete(_path); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }

    private void Save()
    {
        var bytes = Dpapi.Protect(JsonSerializer.SerializeToUtf8Bytes(_devices.Values.ToList(), JsonSerializerOptions.Web));
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        using (var dst = AppPaths.CreatePrivate(tmp)) dst.Write(bytes);
        File.Move(tmp, _path, true);
    }

    internal static string Hash(string secret) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    /// <summary>Printable ASCII only, at most 40 characters: it is shown in the management page and written to logs.</summary>
    internal static string CleanName(string? name)
    {
        var s = new string((name ?? "").Where(c => c is >= ' ' and <= '~' && c != '<' && c != '>' && c != '&' && c != '"').Take(40).ToArray()).Trim();
        return s.Length == 0 ? "Android tablet" : s;
    }

    /// <summary>Creates a device; returns the one-time token <c>id.secret</c> (the caller sends it to the tablet), or null when the list is full.</summary>
    public (WirelessDevice Device, string Token)? Create(string? name, WirelessPerm perms = WirelessPerm.None)
    {
        lock (_lock)
        {
            if (_devices.Count >= MaxDevices) return null;
            string id;
            do { id = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant(); } while (_devices.ContainsKey(id));
            var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var now = _clock();
            var device = new WirelessDevice { Id = id, Name = CleanName(name), SecretHash = Hash(secret), Perms = perms, CreatedAt = now, LastSeen = now };
            _devices[id] = device;
            try { Save(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { _devices.Remove(id); return null; }
            return (device, id + "." + secret);
        }
    }

    /// <summary>The device a <c>Bearer id.secret</c> header names, or null (unknown id, wrong secret, malformed). Constant-time on the secret.</summary>
    public WirelessDevice? Authenticate(string? authorization)
    {
        if (authorization is null || authorization.Length is < 20 or > 120 || !authorization.StartsWith("Bearer ", StringComparison.Ordinal)) return null;
        var token = authorization.AsSpan(7);
        var dot = token.IndexOf('.');
        if (dot is < 1 or > 24) return null;
        var id = token[..dot].ToString();
        var given = Encoding.UTF8.GetBytes(Hash(token[(dot + 1)..].ToString()));
        lock (_lock)
        {
            // compare even for an unknown id, so the time does not tell whether an id exists
            _devices.TryGetValue(id, out var d);
            var expected = Encoding.UTF8.GetBytes(d?.SecretHash ?? new string('A', given.Length));
            var ok = CryptographicOperations.FixedTimeEquals(given, expected) && d is not null;
            if (!ok) return null;
            var now = _clock();
            d!.LastSeen = now;
            if (now - _persistedSeen > 5 * 60_000) { _persistedSeen = now; try { Save(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { } }
            return Copy(d);
        }
    }

    private static WirelessDevice Copy(WirelessDevice d) => new()
    {
        Id = d.Id, Name = d.Name, SecretHash = "", Perms = d.Perms, CreatedAt = d.CreatedAt, LastSeen = d.LastSeen,
    };

    public IReadOnlyList<WirelessDevice> List()
    {
        lock (_lock)
        {
            if (_unsaved) SaveRestriction(); // the management page reads this: a revoked tablet is gone from it and could not be retried by hand
            return _devices.Values.Select(Copy).OrderBy(d => d.CreatedAt).ToList();
        }
    }

    /// <summary>Changes on every change of a device's permissions: what was offered under one version is not answered under another.</summary>
    public int Version(string id) { lock (_lock) return _versions.GetValueOrDefault(id); }
    private readonly Dictionary<string, int> _versions = new(StringComparer.Ordinal);

    /// <summary>False when the device is unknown or the change could not be saved (a grant is then not applied; a removal is).</summary>
    public bool SetPerms(string id, WirelessPerm perms)
    {
        lock (_lock)
        {
            if (!_devices.TryGetValue(id, out var d)) return false;
            var before = d.Perms;
            d.Perms = perms & WirelessPerm.All;
            if (d.Perms == before) return !_unsaved || SaveRestriction();
            _versions[id] = _versions.GetValueOrDefault(id) + 1;
            if ((before & ~d.Perms) == 0)
            {
                // only new grants: not on disk, not granted
                try { Save(); return true; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { d.Perms = before; return false; }
            }
            var saved = SaveRestriction();
            if (!saved) d.Perms &= before; // never keep a new grant that is not on disk
            return saved;
        }
    }

    /// <summary>Revokes at once, whatever the disk says. False when the device is unknown or the revocation could not be saved.</summary>
    public bool Revoke(string id)
    {
        bool saved;
        lock (_lock)
        {
            if (!_devices.Remove(id)) return _unsaved && SaveRestriction(); // the second try of one that could not be saved
            _versions.Remove(id);
            saved = SaveRestriction();
        }
        Revoked?.Invoke(id);
        return saved;
    }
}

/// <summary>Per-user protection of a small file with Windows DPAPI; elsewhere the file is plain and relies on its owner-only permissions.</summary>
internal static class Dpapi
{
    private static readonly byte[] Entropy = "ORVEX wireless devices v1"u8.ToArray();

    public static byte[] Protect(byte[] data) => OperatingSystem.IsWindows() ? Run(data, protect: true) : data;

    public static byte[]? Unprotect(byte[] data)
    {
        if (!OperatingSystem.IsWindows()) return data;
        try { return Run(data, protect: false); } catch (CryptographicException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Size; public IntPtr Data; }

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptProtectData(ref Blob input, IntPtr description, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr handle);

    private static byte[] Run(byte[] data, bool protect)
    {
        var (inHandle, entHandle) = (GCHandle.Alloc(data, GCHandleType.Pinned), GCHandle.Alloc(Entropy, GCHandleType.Pinned));
        try
        {
            var input = new Blob { Size = data.Length, Data = inHandle.AddrOfPinnedObject() };
            var entropy = new Blob { Size = Entropy.Length, Data = entHandle.AddrOfPinnedObject() };
            const int uiForbidden = 0x1; // CRYPTPROTECT_UI_FORBIDDEN; no LOCAL_MACHINE flag: the current user only
            var ok = protect
                ? CryptProtectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, uiForbidden, out var o1)
                : CryptUnprotectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, uiForbidden, out o1);
            if (!ok) throw new CryptographicException(Marshal.GetLastWin32Error());
            try
            {
                var result = new byte[o1.Size];
                Marshal.Copy(o1.Data, result, 0, o1.Size);
                return result;
            }
            finally { LocalFree(o1.Data); }
        }
        finally { inHandle.Free(); entHandle.Free(); }
    }
}
