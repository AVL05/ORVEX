using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// The only way a permission request reaches the tablet (Phase 13B.1): a named pipe, reachable by the current Windows user only, served
/// by the agent and spoken by the agent's own executable started as a product's hook (<see cref="OrvexHookClient"/>). There is no
/// HTTP endpoint, no proxy, no curl and no file in the path. Each end checks the other: the client verifies that the pipe is served by
/// this same executable file, and the server verifies, from the operating system, that the client is that file and that it descends from
/// the product's own session process (<see cref="PilotHookIdentity"/>). One connection is one hook invocation: it is the identity that
/// cancellation and delivery are bound to.
/// </summary>
internal sealed class PilotHookChannel(PilotApprovals store, Func<IReadOnlyList<AgentSession>> sessions, Func<int> timeoutSec, IProcessInfo os,
    string pipeName, string imagePath, ILogger log, TimeProvider? clock = null,
    IReadOnlyList<System.Text.RegularExpressions.Regex>? decidable = null, Func<bool>? approveCommands = null)
{
    internal const string Prefix = "orvex-hook-v1-";
    private const int MaxLine = 16 * 1024, MaxConcurrent = 8;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly SemaphoreSlim _slots = new(MaxConcurrent);

    /// <summary>The pipe name for this Windows user and this executable: another user's agent, or another copy, uses another name.</summary>
    internal static string NameFor(string imagePath)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("The hook channel is Windows only");
        var who = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
        return Prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(who + "|" + Path.GetFullPath(imagePath).ToLowerInvariant()))).ToLowerInvariant()[..24];
    }

    public async Task RunAsync(CancellationToken stop)
    {
        var first = true;
        while (!stop.IsCancellationRequested)
        {
            NamedPipeServerStream server;
            try
            {
                // the first instance claims the name; a name another process already holds is not ours to share: no channel at all
                var opts = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | (first ? PipeOptions.FirstPipeInstance : PipeOptions.None);
                server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, opts, 4096, 4096);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.LogWarning("hook channel not started: its name is taken ({Reason})", ex.GetType().Name);
                return;
            }
            first = false;
            try { await server.WaitForConnectionAsync(stop); }
            catch (OperationCanceledException) { server.Dispose(); return; }
            catch (IOException) { server.Dispose(); continue; }
            _ = Task.Run(() => HandleAsync(server, stop), CancellationToken.None);
        }
    }

    private async Task HandleAsync(NamedPipeServerStream pipe, CancellationToken stop)
    {
        if (!await _slots.WaitAsync(0)) { pipe.Dispose(); return; }
        try
        {
            using (pipe) await ServeAsync(pipe, stop);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or JsonException or InvalidOperationException) { }
        catch (Exception ex) { log.LogWarning("hook channel: {Type}", ex.GetType().Name); }
        finally { _slots.Release(); }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken stop)
    {
        // 1. who is calling: this very executable, as the operating system names it
        if (!OperatingSystem.IsWindows() || !GetNamedPipeClientProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out var pid)) return;
        if (!PilotHookIdentity.SameImage(os.ImagePath((int)pid), imagePath)) { log.LogInformation("hook channel: a client that is not the agent executable was refused"); return; }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var line = await ReadLineAsync(pipe, timeout.Token);
        if (line is null) return;
        var parsed = Parse(line);
        if (parsed is null) { await WriteAsync(pipe, "{\"decision\":\"none\"}", stop); return; }
        var (payload, ev) = parsed.Value;

        // 2. which product session: from the process tree and the live sessions, never from what the payload says
        var attributed = PilotHookIdentity.Attribute(os, sessions(), (int)pid, payload.SessionId);
        if (attributed is null)
        {
            log.LogInformation("hook channel: a request that cannot be bound to a live product session was left to the product");
            await WriteAsync(pipe, "{\"decision\":\"none\"}", stop);
            return;
        }
        var (product, session) = attributed.Value;

        // 3. what may be shown: the closed schemas of the policy, or the product asks as usual
        var (spec, refusal) = PilotApprovalPolicy.Evaluate(payload, product, decidable ?? (approveCommands?.Invoke() == true ? PilotApprovalPolicy.WholeCommands : null));
        if (spec is null)
        {
            store.Delegate(product, session.Id, PilotApprovalPolicy.DelegatedTitle(payload.Tool), refusal ?? "left to the product");
            await WriteAsync(pipe, "{\"decision\":\"none\"}", stop);
            return;
        }

        var now = _clock.GetUtcNow().ToUnixTimeMilliseconds();
        var request = new PilotRequest(PilotApprovals.NewId(), PilotApprovals.NewInvocation(), product, session.Id, spec, now, now + Math.Clamp(timeoutSec(), 10, 300) * 1000L);

        // 4. this connection is this invocation: it going away cancels this request and no other
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var buf = new byte[1];
        var watch = pipe.ReadAsync(buf, gone.Token).AsTask();
        var cancelWhenGone = watch.ContinueWith(t => { try { gone.Cancel(); } catch (ObjectDisposedException) { } }, TaskScheduler.Default);
        var answer = await store.RequestAsync(request, gone.Token);
        if (answer.Decision is null) { try { await WriteAsync(pipe, "{\"decision\":\"none\"}", stop); } catch (IOException) { } return; }

        // 5. the decision goes to the product's hook process; only its acknowledgement makes it "sent"
        var acked = false;
        try
        {
            await WriteAsync(pipe, "{\"decision\":\"" + answer.Decision + "\"}", stop);
            // the watcher read the acknowledgement byte (or saw the pipe close)
            var done = await Task.WhenAny(watch, Task.Delay(TimeSpan.FromSeconds(5), stop));
            acked = done == watch && watch.IsCompletedSuccessfully && watch.Result == 1 && buf[0] == (byte)'A';
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException) { }
        store.Delivered(answer.Id, acked);
        _ = cancelWhenGone;
        _ = ev;
    }

    // one JSON object per line, never more than MaxLine bytes: a longer or unterminated line is refused
    private static async Task<string?> ReadLineAsync(Stream s, CancellationToken ct)
    {
        var bytes = new List<byte>(512); var one = new byte[1];
        while (bytes.Count <= MaxLine)
        {
            if (await s.ReadAsync(one, ct) != 1) return null;
            if (one[0] == (byte)'\n') return Encoding.UTF8.GetString(bytes.ToArray());
            bytes.Add(one[0]);
        }
        return null;
    }

    private static async Task WriteAsync(Stream s, string json, CancellationToken ct)
    {
        var b = Encoding.UTF8.GetBytes(json + "\n");
        await s.WriteAsync(b, ct);
        await s.FlushAsync(ct);
    }

    /// <summary>The client's message: version 1, "permission", the session id, the directory, the tool and, for the two known tools, their known fields.</summary>
    internal static (HookPayload Payload, string Event)? Parse(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 8 });
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("v", out var v) || !v.TryGetInt32(out var ver) || ver != 1) return null;
            if (Str(r, "ev") != "permission") return null;
            if (Str(r, "session_id") is not { Length: > 0 and <= 64 } sid || Str(r, "cwd") is not { Length: <= 1000 } cwd || Str(r, "tool_name") is not { Length: > 0 and <= 120 } tool) return null;
            var input = r.TryGetProperty("tool_input", out var ti) && ti.ValueKind == JsonValueKind.Object ? ti.Clone() : default;
            var unrecognized = r.TryGetProperty("unrecognized", out var u) && u.ValueKind == JsonValueKind.True;
            return (new HookPayload(sid, cwd, tool, input, unrecognized), "permission");
        }
        catch (JsonException) { return null; }
    }

    private static string? Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool GetNamedPipeClientProcessId(IntPtr pipe, out uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint pid);
}

/// <summary>
/// The hook process: <c>PhoneBoxAgent.exe --orvex-hook permission</c>. It reads one hook event on stdin, reduces it to the fields the
/// two known tools need (the rest is dropped, never forwarded or stored), asks the agent through the pipe and prints the answer the
/// product expects. With no agent, no answer or anything unexpected it prints nothing and exits 0, so the product's own prompt stays.
/// It writes no log, no temporary file and opens no network connection.
/// </summary>
internal static class OrvexHookClient
{
    internal const string Arg = "--orvex-hook";
    private static readonly string[] BashKeys = ["command", "description", "timeout", "run_in_background"];
    private static readonly string[] ReadKeys = ["file_path", "offset", "limit"];

    public static async Task<int> RunAsync(string eventName, Stream stdin, Stream stdout, string? pipeName = null, string? imagePath = null, int maxWaitSec = 320)
    {
        try
        {
            if (eventName != "permission" || !OperatingSystem.IsWindows()) return 0;
            var image = imagePath ?? Environment.ProcessPath;
            if (image is null) return 0;
            var message = Reduce(await ReadAllAsync(stdin, 64 * 1024));
            if (message is null) return 0;
            using var pipe = new NamedPipeClientStream(".", pipeName ?? PilotHookChannel.NameFor(image), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var connect = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await pipe.ConnectAsync(connect.Token);
            // the other end must be this same executable: a squatter on the name gets nothing
            if (!PilotHookChannel.GetNamedPipeServerProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out var spid)
                || !PilotHookIdentity.SameImage(new WindowsProcessInfo().ImagePath((int)spid), image)) return 0;
            var bytes = Encoding.UTF8.GetBytes(message + "\n");
            await pipe.WriteAsync(bytes);
            await pipe.FlushAsync();
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(maxWaitSec));
            var reply = await ReadLineAsync(pipe, wait.Token);
            if (reply is null) return 0;
            string? decision;
            try { using var d = JsonDocument.Parse(reply); decision = d.RootElement.TryGetProperty("decision", out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null; }
            catch (JsonException) { return 0; }
            if (decision is not ("allow" or "deny")) return 0;
            var output = decision == "allow"
                ? "{\"hookSpecificOutput\":{\"hookEventName\":\"PermissionRequest\",\"decision\":{\"behavior\":\"allow\"}}}"
                : "{\"hookSpecificOutput\":{\"hookEventName\":\"PermissionRequest\",\"decision\":{\"behavior\":\"deny\",\"message\":\"Denied from the ORVEX tablet.\"}}}";
            await stdout.WriteAsync(Encoding.UTF8.GetBytes(output + "\n"));
            await stdout.FlushAsync();
            await pipe.WriteAsync(new byte[] { (byte)'A' }); // delivered
            await pipe.FlushAsync();
            return 0;
        }
        catch { return 0; }
    }

    /// <summary>The event reduced to what the agent needs, or null when it is not a permission request of a session.</summary>
    internal static string? Reduce(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object || Str(r, "hook_event_name") != "PermissionRequest") return null;
        if (Str(r, "session_id") is not { } sid || Str(r, "cwd") is not { } cwd || Str(r, "tool_name") is not { } tool) return null;
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteNumber("v", 1); w.WriteString("ev", "permission"); w.WriteString("session_id", sid); w.WriteString("cwd", cwd); w.WriteString("tool_name", tool);
            var keys = tool == "Bash" ? BashKeys : tool == "Read" ? ReadKeys : null;
            if (keys is not null && r.TryGetProperty("tool_input", out var ti) && ti.ValueKind == JsonValueKind.Object)
            {
                var extra = ti.EnumerateObject().Any(p => !keys.Contains(p.Name));
                if (extra) w.WriteBoolean("unrecognized", true);
                else { w.WritePropertyName("tool_input"); ti.WriteTo(w); }
            }
            else if (keys is not null) w.WriteBoolean("unrecognized", true);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static string? Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static async Task<string> ReadAllAsync(Stream s, int max)
    {
        using var ms = new MemoryStream(); var buf = new byte[4096];
        int n;
        while ((n = await s.ReadAsync(buf)) > 0) { ms.Write(buf, 0, n); if (ms.Length > max) throw new InvalidDataException(); }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static async Task<string?> ReadLineAsync(Stream s, CancellationToken ct)
    {
        var bytes = new List<byte>(64); var one = new byte[1];
        while (bytes.Count < 4096)
        {
            if (await s.ReadAsync(one, ct) != 1) return null;
            if (one[0] == (byte)'\n') return Encoding.UTF8.GetString(bytes.ToArray());
            bytes.Add(one[0]);
        }
        return null;
    }
}

/// <summary>Runs the hook channel and, once a second, closes whatever can no longer be answered (pilot profile only).</summary>
internal sealed class PilotApprovalsService(PilotApprovals store, SessionMonitor sessions, ConfigStore config, ILogger<PilotApprovalsService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (!OperatingSystem.IsWindows() || Environment.ProcessPath is not { } image) return;
        var channel = new PilotHookChannel(store, () => sessions.PilotSnapshot(), () => config.Get().Claude.TimeoutSec, new WindowsProcessInfo(), PilotHookChannel.NameFor(image), image, log,
            approveCommands: () => config.Get().PilotControls.ApproveCommands);
        var run = channel.RunAsync(stop);
        using var tick = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try { while (await tick.WaitForNextTickAsync(stop)) store.Sweep(); }
        catch (OperationCanceledException) { }
        store.CancelAll("the agent is stopping");
        await run;
    }
}
