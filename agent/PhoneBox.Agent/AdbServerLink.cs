using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PhoneBox.Agent;

/// <summary>
/// The pilot's connection to ONE running adb server, over adb's host protocol (adb/OVERVIEW.TXT, SERVICES.TXT) on
/// 127.0.0.1. It replaces the <c>adb</c> command line in the pilot, for two reasons: the command line starts a server
/// when none answers (and the old watchdog killed and replaced one), and a separate command per call cannot tell which
/// server instance answered. Here:
/// <list type="bullet">
/// <item>The link never starts, restarts or replaces a server: if nothing listens, <see cref="ConnectAsync"/> fails.</item>
/// <item>It keeps a <c>host:track-devices-l</c> connection open for its whole life. That socket belongs to the server
/// process that accepted it: when the server is killed or replaced it ends, <see cref="Alive"/> turns false for good,
/// and every later call on this link fails. A new server means a new link (new <see cref="Generation"/>), and nothing
/// verified on the old one carries over (transport ids restart from 1 on a new server).</item>
/// <item>Every operation opens its own connection to the same address, selects the transport with
/// <c>host:transport-id:N</c> and runs one service; the link is checked alive immediately before and after it. The
/// link never reconnects by itself during an operation.</item>
/// </list>
/// Not atomic: a server replaced in the milliseconds between the liveness check and the operation's own connection is
/// not detected before the operation; it is detected right after (the operation then reports failure and the selection
/// is dropped). What the pilot sends is limited to a reverse rule that cannot rebind an existing one, the app's key
/// read/pin and read-only queries (see <see cref="AdbReverse"/>).
/// </summary>
internal sealed class AdbServerLink : IDisposable
{
    private static long _generations;
    private readonly int _port;
    private readonly TcpClient _watch;
    private readonly TimeSpan _timeout;
    private readonly Func<int, int, int?> _owner;
    private readonly int _watchPid;
    private volatile bool _alive = true;

    /// <summary>Identifies this server instance for the life of the agent (never reused).</summary>
    public long Generation { get; } = Interlocked.Increment(ref _generations);
    public bool Alive => _alive;

    private AdbServerLink(int port, TcpClient watch, TimeSpan timeout, Func<int, int, int?> owner, int watchPid)
    { _port = port; _watch = watch; _timeout = timeout; _owner = owner; _watchPid = watchPid; }

    /// <summary>Connects to the server that already listens on <paramref name="port"/>. Throws <see cref="IOException"/> when none does.</summary>
    /// <param name="owner">(server port, client port) -> the process that owns the SERVER end of that loopback connection
    /// (<see cref="LoopbackTcpOwner.ServerPid"/>); null when it cannot be told, which fails closed.</param>
    public static async Task<AdbServerLink> ConnectAsync(int port, TimeSpan timeout, Func<int, int, int?> owner, CancellationToken ct)
    {
        TcpClient? client = null;
        try
        {
            client = new TcpClient();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(timeout);
            await client.ConnectAsync(IPAddress.Loopback, port, limit.Token);
            // which process accepted this connection: every later operation socket must be accepted by the same one
            var watchPid = owner(port, ((IPEndPoint)client.Client.LocalEndPoint!).Port)
                ?? throw new IOException("cannot tell which process owns the adb server connection; the pilot does not use it");
            var stream = client.GetStream();
            await SendAsync(stream, "host:track-devices-l", limit.Token);
            await ExpectOkayAsync(stream, limit.Token);
            await ReadFrameAsync(stream, limit.Token); // the first device list
            var link = new AdbServerLink(port, client, timeout, owner, watchPid);
            _ = link.WatchAsync(stream);
            client = null;
            return link;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new IOException($"no adb server answered on 127.0.0.1:{port} ({ex.GetType().Name})", ex);
        }
        finally { client?.Dispose(); }
    }

    // reads the device-list updates until the server goes away
    private async Task WatchAsync(NetworkStream stream)
    {
        try { while (true) await ReadFrameAsync(stream, CancellationToken.None); }
        catch (Exception) { /* closed, reset or garbled: this server instance is gone */ }
        finally { _alive = false; }
    }

    private void EnsureAlive()
    {
        if (!_alive) throw new IOException("the adb server connection was lost; the selection is no longer valid");
    }

    /// <summary>A host service that answers with one length-prefixed text (<c>host:devices-l</c>, <c>host-usb:get-serialno</c>, ...).</summary>
    public async Task<string> HostAsync(string service, CancellationToken ct)
    {
        if (!HostAllowed(service)) throw new IOException("pilot: that adb host service is not allowed");
        EnsureAlive();
        try
        {
            using var op = await OpenAsync(ct);
            await SendAsync(op.Stream, service, op.Token);
            await ExpectOkayAsync(op.Stream, op.Token);
            var text = await ReadFrameAsync(op.Stream, op.Token);
            EnsureAlive();
            return text;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException("the adb server did not answer in time"); }
    }

    internal enum Answer
    {
        /// <summary>Everything the service prints until it closes (<c>shell:</c>).</summary>
        Stream,
        /// <summary>One length-prefixed text (<c>reverse:list-forward</c>).</summary>
        Prefixed,
        /// <summary>An OKAY, or a FAIL with its reason (<c>reverse:forward:norebind</c>).</summary>
        Status,
    }

    /// <summary>One service of the device behind <paramref name="transportId"/>, on this server only.</summary>
    public async Task<string> DeviceAsync(string transportId, string service, Answer answer, CancellationToken ct)
    {
        // The allow-list is enforced here too, at the protocol: whatever a caller asks, no reverse removal
        // (killforward, killforward-all) and nothing else outside the list below ever leaves this process.
        if (!DeviceAllowed(service) || !System.Text.RegularExpressions.Regex.IsMatch(transportId, "^[0-9]{1,9}$"))
            throw new IOException("pilot: that adb service is not allowed");
        EnsureAlive();
        string result;
        try
        {
        using (var op = await OpenAsync(ct))
        {
            await SendAsync(op.Stream, "host:transport-id:" + transportId, op.Token);
            await ExpectOkayAsync(op.Stream, op.Token);
            await SendAsync(op.Stream, service, op.Token);
            await ExpectOkayAsync(op.Stream, op.Token);
            switch (answer)
            {
                case Answer.Prefixed: result = await ReadFrameAsync(op.Stream, op.Token); break;
                case Answer.Status: await ExpectOkayAsync(op.Stream, op.Token); result = ""; break;
                default: result = await ReadToEndAsync(op.Stream, op.Token); break;
            }
        }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException("the adb server did not answer in time"); }
        EnsureAlive();
        return result;
    }

    // ---------------------------------------------------------------- what may be asked

    private static readonly System.Text.RegularExpressions.Regex HostServices = new(
        "^(host:devices-l|host-usb:get-serialno|host-transport-id:[0-9]{1,9}:(get-serialno|get-state))$");
    private static readonly System.Text.RegularExpressions.Regex ForwardNoRebind = new(
        "^reverse:forward:norebind:tcp:[0-9]{1,5};tcp:[0-9]{1,5}$");
    private static readonly System.Text.RegularExpressions.Regex PinInsert = new(
        "^shell:content insert --uri " + System.Text.RegularExpressions.Regex.Escape(UsbLink.PinUri) + " --bind fp:s:[0-9A-Za-z:+/=_-]{1,200}$");

    internal static bool HostAllowed(string service) => HostServices.IsMatch(service);

    /// <summary>
    /// Every device service the pilot may send: list the reverse rules, create one that cannot replace another, read the
    /// Android version, the app's presence and its key, and pin the agent's certificate in the app. There is NO removal of
    /// a reverse rule (the pilot leaves its rule in place; see docs/custom/PILOT-PROCEDURE.md).
    /// </summary>
    internal static bool DeviceAllowed(string service) =>
        service == "reverse:list-forward"
        || ForwardNoRebind.IsMatch(service)
        || service == "shell:getprop ro.build.version.sdk"
        || service == "shell:pm path " + UsbLink.Package
        || service == "shell:dumpsys package " + UsbLink.Package
        || service == "shell:content query --uri " + UsbLink.KeyUri
        || PinInsert.IsMatch(service);

    // ---------------------------------------------------------------- wire format

    private sealed class Op(TcpClient client, CancellationTokenSource limit) : IDisposable
    {
        public NetworkStream Stream { get; } = client.GetStream();
        public CancellationToken Token => limit.Token;
        public void Dispose() { client.Dispose(); limit.Dispose(); }
    }

    private async Task<Op> OpenAsync(CancellationToken ct)
    {
        var client = new TcpClient();
        var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(_timeout);
        try { await client.ConnectAsync(IPAddress.Loopback, _port, limit.Token); }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            client.Dispose(); limit.Dispose();
            throw new IOException($"adb server connection failed ({ex.GetType().Name})", ex);
        }
        // Before anything is sent: the process that accepted THIS connection must be the one that accepted the observer
        // connection. The peer of an established TCP connection cannot change, so what is checked here is what receives
        // the service; a replaced server (even one that reuses the same transport ids) is refused with nothing sent.
        var pid = _owner(_port, ((IPEndPoint)client.Client.LocalEndPoint!).Port);
        if (pid != _watchPid || !_alive)
        {
            client.Dispose(); limit.Dispose();
            _alive = false; // this link no longer describes the server that answers on the port
            throw new IOException("the adb server instance changed; the selection is no longer valid");
        }
        return new Op(client, limit);
    }

    private static async Task SendAsync(NetworkStream stream, string service, CancellationToken ct)
    {
        var body = Encoding.UTF8.GetBytes(service);
        if (body.Length > 0xFFFF) throw new IOException("service too long");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(body.Length.ToString("x4")).Concat(body).ToArray(), ct);
    }

    private static async Task<byte[]> ReadExactlyAsync(NetworkStream stream, int count, CancellationToken ct)
    {
        var buffer = new byte[count];
        try { await stream.ReadExactlyAsync(buffer, ct); }
        catch (EndOfStreamException) { throw new IOException("the adb server closed the connection"); }
        return buffer;
    }

    private static async Task ExpectOkayAsync(NetworkStream stream, CancellationToken ct)
    {
        var status = Encoding.ASCII.GetString(await ReadExactlyAsync(stream, 4, ct));
        if (status == "OKAY") return;
        if (status == "FAIL") throw new AdbRefusedException(await ReadFrameAsync(stream, ct));
        throw new IOException("unexpected answer from the adb server");
    }

    private static async Task<string> ReadFrameAsync(NetworkStream stream, CancellationToken ct)
    {
        var header = Encoding.ASCII.GetString(await ReadExactlyAsync(stream, 4, ct));
        if (!int.TryParse(header, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out var length) || length > 0x10000)
            throw new IOException("unexpected answer from the adb server");
        return length == 0 ? "" : Encoding.UTF8.GetString(await ReadExactlyAsync(stream, length, ct));
    }

    private static async Task<string> ReadToEndAsync(NetworkStream stream, CancellationToken ct)
    {
        using var all = new MemoryStream();
        var chunk = new byte[4096];
        int n;
        while ((n = await stream.ReadAsync(chunk, ct)) > 0)
        {
            all.Write(chunk, 0, n);
            if (all.Length > 1 << 20) throw new IOException("the phone's answer is too long");
        }
        return Encoding.UTF8.GetString(all.ToArray());
    }

    public void Dispose()
    {
        _alive = false;
        _watch.Dispose();
    }
}

/// <summary>adb answered FAIL (for a reverse rule with no-rebind: the rule exists already).</summary>
internal sealed class AdbRefusedException(string reason) : IOException(reason);
