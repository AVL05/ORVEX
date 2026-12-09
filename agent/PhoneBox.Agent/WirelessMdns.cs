using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace PhoneBox.Agent;

/// <summary>
/// A minimal mDNS / DNS-SD responder for the wireless listener (Phase 11). It advertises one service, <c>_orvex._tcp</c>, only
/// while wireless is enabled and only on the adapters the owner permitted. It sends an announcement when it starts, answers
/// questions for the service, and says goodbye when it stops: it never browses, scans or repeats itself in the background.
/// The advertisement carries no trust and no secret: a generic instance name derived from the certificate fingerprint, the
/// port, the host's addresses and two TXT keys (<c>v=1</c>, <c>fp=</c> the first 16 hex digits of the fingerprint, so a paired
/// tablet can tell "its" computer from another one). No computer name, user, project or hardware. The tablet must still
/// complete a TLS handshake with the pinned certificate and present its device token before anything is shared.
/// </summary>
internal sealed class WirelessMdns : IDisposable
{
    internal const string ServiceType = "_orvex._tcp.local";
    private static readonly IPAddress Group = IPAddress.Parse("224.0.0.251");
    private const int MdnsPort = 5353;

    private readonly string _instance;
    private readonly string _host;
    private readonly int _port;
    private readonly string _fp16;
    private readonly Func<IReadOnlyCollection<string>> _allowed;
    private readonly Func<IReadOnlyList<WirelessAdapter>> _adapters;
    private Socket? _rx;
    private CancellationTokenSource? _cts;
    private readonly Dictionary<string, long> _lastSent = new();

    public WirelessMdns(string fingerprint, int port, Func<IReadOnlyCollection<string>> allowedAdapters, Func<IReadOnlyList<WirelessAdapter>>? adapters = null)
    {
        _fp16 = fingerprint[..16];
        _instance = "ORVEX-" + fingerprint[..6];
        _host = "orvex-" + fingerprint[..6] + ".local";
        _port = port;
        _allowed = allowedAdapters;
        _adapters = adapters ?? WirelessNet.AdaptersCached;
    }

    // ---- packets (pure, testable) ----

    internal static void WriteName(List<byte> b, string name)
    {
        foreach (var label in name.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            var l = Encoding.UTF8.GetBytes(label);
            b.Add((byte)l.Length);
            b.AddRange(l);
        }
        b.Add(0);
    }

    private static void U16(List<byte> b, int v) { b.Add((byte)(v >> 8)); b.Add((byte)v); }
    private static void U32(List<byte> b, uint v) { U16(b, (int)(v >> 16)); U16(b, (int)(v & 0xFFFF)); }

    private static void Record(List<byte> b, string name, int type, uint ttl, Action<List<byte>> data, bool flush)
    {
        WriteName(b, name);
        U16(b, type);
        U16(b, flush ? 0x8001 : 1);
        U32(b, ttl);
        var body = new List<byte>();
        data(body);
        U16(b, body.Count);
        b.AddRange(body);
    }

    /// <summary>The announcement / answer: PTR for the service type, SRV and TXT for the instance, A for the host.</summary>
    internal byte[] BuildResponse(IReadOnlyList<IPAddress> addresses, bool goodbye = false)
    {
        var ttl = goodbye ? 0u : 120u;
        var answers = new List<byte>();
        var instanceFull = _instance + "." + ServiceType;
        Record(answers, ServiceType, 12, ttl, d => WriteName(d, instanceFull), false);
        Record(answers, instanceFull, 33, ttl, d => { U16(d, 0); U16(d, 0); U16(d, _port); WriteName(d, _host); }, true);
        Record(answers, instanceFull, 16, ttl, d =>
        {
            foreach (var kv in new[] { "v=1", "fp=" + _fp16 }) { var t = Encoding.ASCII.GetBytes(kv); d.Add((byte)t.Length); d.AddRange(t); }
        }, true);
        foreach (var a in addresses) Record(answers, _host, 1, ttl, d => d.AddRange(a.GetAddressBytes()), true);
        var packet = new List<byte>();
        U16(packet, 0); U16(packet, 0x8400); U16(packet, 0); U16(packet, 3 + addresses.Count); U16(packet, 0); U16(packet, 0);
        packet.AddRange(answers);
        return [.. packet];
    }

    private static string ReadName(byte[] p, ref int pos, int depth = 0)
    {
        var sb = new StringBuilder();
        var i = pos;
        while (true)
        {
            if (i >= p.Length || depth > 8) throw new FormatException();
            int len = p[i];
            if (len == 0) { i++; break; }
            if ((len & 0xC0) == 0xC0)
            {
                if (i + 1 >= p.Length) throw new FormatException();
                var target = ((len & 0x3F) << 8) | p[i + 1];
                var tmp = target;
                sb.Append(ReadName(p, ref tmp, depth + 1));
                i += 2;
                break;
            }
            if (i + 1 + len > p.Length) throw new FormatException();
            sb.Append(Encoding.UTF8.GetString(p, i + 1, len)).Append('.');
            i += 1 + len;
        }
        pos = i;
        return sb.ToString().TrimEnd('.');
    }

    /// <summary>The (name, type, unicast-requested) of every question in a query packet; empty for responses and malformed packets.</summary>
    internal static List<(string Name, int Type, bool Unicast)> ParseQuestions(byte[] p)
    {
        var result = new List<(string, int, bool)>();
        try
        {
            if (p.Length < 12 || (p[2] & 0x80) != 0) return result; // a response, not a query
            var qd = (p[4] << 8) | p[5];
            var pos = 12;
            for (var i = 0; i < Math.Min(qd, 16); i++)
            {
                var name = ReadName(p, ref pos);
                if (pos + 4 > p.Length) return result;
                var type = (p[pos] << 8) | p[pos + 1];
                var unicast = (p[pos + 2] & 0x80) != 0;
                pos += 4;
                result.Add((name, type, unicast));
            }
        }
        catch (FormatException) { result.Clear(); }
        return result;
    }

    /// <summary>True when a query asks for the service, the instance or the host this responder advertises.</summary>
    internal bool Wants(List<(string Name, int Type, bool Unicast)> questions) =>
        questions.Any(q => q.Type is 12 or 255 or 33 or 16 or 1 && (
            q.Name.Equals(ServiceType, StringComparison.OrdinalIgnoreCase)
            || q.Name.Equals(_instance + "." + ServiceType, StringComparison.OrdinalIgnoreCase)
            || q.Name.Equals(_host, StringComparison.OrdinalIgnoreCase)));

    // ---- sockets ----

    private List<(IPAddress Address, int Index)> PermittedV4()
    {
        var allowed = _allowed();
        var list = new List<(IPAddress, int)>();
        var ids = _adapters().Where(a => allowed.Contains(a.Id)).ToDictionary(a => a.Id);
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (!ids.TryGetValue(ni.Id, out var ad) || !ni.SupportsMulticast) continue;
            var index = ni.GetIPProperties().GetIPv4Properties()?.Index ?? -1;
            foreach (var (address, _) in ad.Addresses)
                if (address.AddressFamily == AddressFamily.InterNetwork && index >= 0) list.Add((address, index));
        }
        return list;
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        var permitted = PermittedV4();
        if (permitted.Count == 0) return;
        try
        {
            _rx = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            _rx.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _rx.Bind(new IPEndPoint(IPAddress.Any, MdnsPort));
            _rx.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.PacketInformation, true);
            foreach (var (address, _) in permitted)
                _rx.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(Group, address));
        }
        catch (SocketException) { _rx?.Dispose(); _rx = null; return; } // discovery is optional: manual addresses still work
        var token = _cts.Token;
        _ = Task.Run(() => AnnounceAsync(token));
        _ = Task.Run(() => ListenAsync(token));
    }

    private void Send(IPAddress local, byte[] packet, IPEndPoint to)
    {
        try
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, local.GetAddressBytes());
            s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
            s.SendTo(packet, to);
        }
        catch (SocketException) { }
    }

    private async Task AnnounceAsync(CancellationToken ct)
    {
        try
        {
            for (var i = 0; i < 2; i++) // once at start, once a second later; nothing after that unless asked
            {
                foreach (var (address, _) in PermittedV4()) Send(address, BuildResponse([address]), new IPEndPoint(Group, MdnsPort));
                await Task.Delay(1000, ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task ListenAsync(CancellationToken ct)
    {
        var buffer = new byte[1500];
        var any = new IPEndPoint(IPAddress.Any, 0);
        try
        {
            while (!ct.IsCancellationRequested && _rx is { } rx)
            {
                var r = await rx.ReceiveMessageFromAsync(buffer, SocketFlags.None, any, ct);
                var packet = buffer.AsSpan(0, r.ReceivedBytes).ToArray();
                var questions = ParseQuestions(packet);
                if (questions.Count == 0 || !Wants(questions)) continue;
                // answer on the adapter the question arrived on, and only if the owner permitted it and the asker is on its subnet
                var arrival = r.PacketInformation.Interface;
                var from = r.RemoteEndPoint as IPEndPoint;
                foreach (var (address, index) in PermittedV4())
                {
                    if (index != arrival || from is null || !WirelessNet.IsHomeRange(from.Address)) continue;
                    var key = address.ToString();
                    var now = Environment.TickCount64;
                    if (_lastSent.TryGetValue(key, out var last) && now - last < 1000) continue; // at most one answer a second per adapter
                    _lastSent[key] = now;
                    Send(address, BuildResponse([address]), new IPEndPoint(Group, MdnsPort));
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        try
        {
            foreach (var (address, _) in PermittedV4()) Send(address, BuildResponse([address], goodbye: true), new IPEndPoint(Group, MdnsPort));
        }
        catch (Exception) { }
        _rx?.Dispose();
        _cts?.Dispose();
    }
}
