using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ORVEX.Agent;

/// <summary>Phase 13B.1: the real named pipe, the real hook client and the real store, with a fake process table. Synthetic data only.</summary>
public sealed class PilotHookChannelTests : IAsyncLifetime
{
    private const string Sid = PilotApprovalCoreTests.Sid;
    private const string Cwd = @"C:\w\ORVEX";
    private readonly string _pipe = "orvex-test-" + Guid.NewGuid().ToString("N");
    private readonly CancellationTokenSource _stop = new();
    private readonly PilotApprovals _store = new() { RemoteReady = () => true };
    private readonly Dictionary<int, (int Parent, long Start, string Image)> _t = [];
    private Task _run = Task.CompletedTask;
    private string _image = Environment.ProcessPath!;
    private AgentSession[] _sessions = [new("claude:" + Sid, "claude", "n", "ORVEX", "waiting", null, 1, 1, Pid: 500)];

    private sealed class Os(Dictionary<int, (int Parent, long Start, string Image)> t) : IProcessInfo
    {
        public string? ImagePath(int pid) => t.TryGetValue(pid, out var p) ? p.Image : null;
        public long? StartTime(int pid) => t.TryGetValue(pid, out var p) ? p.Start : null;
        public int? Parent(int pid) => t.TryGetValue(pid, out var p) ? p.Parent : null;
    }

    public Task InitializeAsync()
    {
        // this test process plays the hook client: it is the "agent executable", started by a shell started by Claude Code's session process
        _t[Environment.ProcessId] = (600, 3000, Environment.ProcessPath!);
        _t[600] = (500, 2000, @"C:\Windows\System32\cmd.exe");
        _t[500] = (4, 1000, @"C:\Users\a\.local\bin\claude.exe");
        return Task.CompletedTask;
    }

    private void Start(string? serverImage = null, Func<bool>? approveCommands = null)
    {
        var channel = new PilotHookChannel(_store, () => _sessions, () => 60, new Os(_t), _pipe, serverImage ?? _image, NullLogger.Instance, decidable: approveCommands is null ? PilotApprovalCoreTests.TestOps : null, approveCommands: approveCommands);
        _run = channel.RunAsync(_stop.Token);
    }

    public async Task DisposeAsync() { _stop.Cancel(); try { await _run; } catch (OperationCanceledException) { } }

    private static string Event(string tool, object input, string session = Sid, string cwd = Cwd) =>
        JsonSerializer.Serialize(new { hook_event_name = "PermissionRequest", session_id = session, cwd, tool_name = tool, tool_input = input, transcript_path = @"C:\secret\transcript.jsonl", permission_mode = "default" });

    private async Task<string> Hook(string json)
    {
        using var stdin = new MemoryStream(Encoding.UTF8.GetBytes(json)); using var stdout = new MemoryStream();
        await OrvexHookClient.RunAsync("permission", stdin, stdout, _pipe, Environment.ProcessPath, 30);
        return Encoding.UTF8.GetString(stdout.ToArray());
    }

    private static async Task Until(Func<bool> c) { for (var i = 0; i < 300 && !c(); i++) await Task.Delay(10); Assert.True(c()); }

    private PilotDecideResult Decide(PilotRequest r, string d) => _store.Decide(r.Id, PilotApprovals.Digest(r), d, () => true);

    [Fact]
    public async Task AnApprovalGoesThroughTheHookClientAndIsOnlySentNeverConfirmed()
    {
        Start();
        var hook = Hook(Event("Bash", new { command = "git status", description = "tree" }));
        await Until(() => _store.Pending().Count == 1);
        var r = _store.Pending()[0];
        Assert.Equal(("claude", "claude:" + Sid), (r.Product, r.SessionKey));
        Assert.Equal(Cwd, r.Spec.Cwd); Assert.Equal("git status", r.Spec.Command);
        Assert.Equal(PilotDecideResult.Accepted, Decide(r, "allow"));
        var output = await hook;
        Assert.Contains("\"behavior\":\"allow\"", output);
        await Until(() => _store.Recent().Count == 1);
        var o = _store.Recent()[0];
        Assert.Equal(("sent", "allow", false), (o.Outcome, o.Decision, o.Confirmed));
        Assert.Equal(PilotDecideResult.Gone, Decide(r, "allow")); // replay
    }

    [Fact]
    public async Task WholeCommandsAreOfferedOnlyWhileTheOwnersSwitchIsOnAndItIsReadPerRequest()
    {
        var on = false;
        _store.CommandsAllowed = () => on;
        Start(approveCommands: () => on);
        Assert.Equal("", await Hook(Event("Bash", new { command = "git commit -m x && git status" })));
        Assert.Empty(_store.Pending());
        on = true;
        var hook = Hook(Event("Bash", new { command = "git commit -m x && git status" }));
        await Until(() => _store.Pending().Count == 1);
        Decide(_store.Pending()[0], "deny");
        Assert.Contains("\"behavior\":\"deny\"", await hook);
    }

    [Fact]
    public async Task SwitchingCommandApprovalsOffCancelsTheCommandAlreadyWaiting()
    {
        var on = true;
        _store.CommandsAllowed = () => on;
        Start(approveCommands: () => on);
        var hook = Hook(Event("Bash", new { command = "git commit -m x && git status" }));
        await Until(() => _store.Pending().Count == 1);
        var r = _store.Pending()[0];
        on = false;
        Assert.Equal(PilotDecideResult.Gone, Decide(r, "allow"));
        Assert.Equal("", await hook); // the product asks in its own prompt
        Assert.Equal("cancelled", Assert.Single(_store.Recent()).Outcome);
    }

    [Fact]
    public async Task ACommandIsNotAcceptedWhenTheSwitchGoesOffWhileItsAnswerIsBeingAuthorized()
    {
        var on = true;
        _store.CommandsAllowed = () => on;
        Start(approveCommands: () => on);
        var hook = Hook(Event("Bash", new { command = "git commit -m x && git status" }));
        await Until(() => _store.Pending().Count == 1);
        var r = _store.Pending()[0];
        Assert.Equal(PilotDecideResult.Gone, _store.Decide(r.Id, PilotApprovals.Digest(r), "allow", () => { on = false; return true; }));
        Assert.Equal("", await hook);
    }

    [Fact]
    public async Task ADenialReachesTheProductAsADenial()
    {
        Start();
        var hook = Hook(Event("Bash", new { command = "git status" }));
        await Until(() => _store.Pending().Count == 1);
        Decide(_store.Pending()[0], "deny");
        Assert.Contains("\"behavior\":\"deny\"", await hook);
    }

    [Theory]
    [InlineData("Read")] [InlineData("Edit")] [InlineData("WebFetch")] [InlineData("mcp__srv__tool")] [InlineData("AskUserQuestion")] [InlineData("Whatever")]
    public async Task UnsupportedToolsAreDelegatedAndTheClientForwardsNoInput(string tool)
    {
        Start();
        var output = await Hook(Event(tool, new { file_path = @"C:\w\ORVEX\a.cs", old_string = "SECRET_OLD", new_string = "SECRET_NEW", url = "https://x" }));
        Assert.Equal("", output);
        Assert.Empty(_store.Pending());
        var o = Assert.Single(_store.Recent());
        Assert.Equal("delegated", o.Outcome);
        Assert.DoesNotContain("SECRET", JsonSerializer.Serialize(o));
    }

    [Fact]
    public void TheClientDropsEverythingThatIsNotNeeded()
    {
        var m = OrvexHookClient.Reduce(Event("Bash", new { command = "dir" }));
        Assert.DoesNotContain("transcript", m); Assert.DoesNotContain("secret", m); Assert.DoesNotContain("permission_mode", m);
        var extra = OrvexHookClient.Reduce(Event("Bash", new { command = "dir", dangerouslyDisableSandbox = true }))!;
        Assert.Contains("\"unrecognized\":true", extra); Assert.DoesNotContain("dangerously", extra); Assert.DoesNotContain("\"dir\"", extra);
        var edit = OrvexHookClient.Reduce(Event("Edit", new { new_string = "SECRET_NEW" }))!;
        Assert.DoesNotContain("SECRET", edit); Assert.DoesNotContain("tool_input", edit);
        Assert.Null(OrvexHookClient.Reduce("""{"hook_event_name":"Stop","session_id":"x"}"""));
        Assert.Null(OrvexHookClient.Reduce("""{"hook_event_name":"PermissionRequest"}"""));
    }

    [Fact]
    public async Task AParameterTheCardCannotShowIsDelegated()
    {
        Start();
        Assert.Equal("", await Hook(Event("Bash", new { command = "dir", dangerouslyDisableSandbox = true })));
        Assert.Empty(_store.Pending());
        Assert.Equal("delegated", Assert.Single(_store.Recent()).Outcome);
    }

    [Fact]
    public async Task ASessionThatIsFakeInactiveOrNotThisProcessesAncestorGetsNoCard()
    {
        Start();
        Assert.Equal("", await Hook(Event("Bash", new { command = "dir" }, session: "00000000-dead-4eef-8000-000000000000"))); // fake session
        _sessions = [_sessions[0] with { Status = "idle" }];
        Assert.Equal("", await Hook(Event("Bash", new { command = "dir" })));                                                  // inactive
        _sessions = [_sessions[0] with { Status = "waiting", Pid = 999 }];
        Assert.Equal("", await Hook(Event("Bash", new { command = "dir" })));                                                  // another process's session
        Assert.Empty(_store.Pending()); Assert.Empty(_store.Recent());
    }

    [Fact]
    public async Task AClientThatIsNotTheAgentExecutableGetsNothing()
    {
        Start(serverImage: @"C:\Program Files\ORVEX\ORVEX.exe"); // this process is not that file
        Assert.Equal("", await Hook(Event("Bash", new { command = "dir" })));
        Assert.Empty(_store.Pending());
        // and the client refuses a pipe served by another file: a squatter would get no request
        var squat = new Squatter(_pipe + "-s");
        await using (squat)
        {
            using var stdin = new MemoryStream(Encoding.UTF8.GetBytes(Event("Bash", new { command = "dir" }))); using var stdout = new MemoryStream();
            await OrvexHookClient.RunAsync("permission", stdin, stdout, _pipe + "-s", @"C:\Program Files\ORVEX\ORVEX.exe", 5);
            Assert.Equal(0, stdout.Length); Assert.False(squat.ReceivedAnything);
        }
    }

    private sealed class Squatter : IAsyncDisposable
    {
        private readonly NamedPipeServerStream _s; private readonly Task _t; public bool ReceivedAnything;
        public Squatter(string name)
        {
            _s = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            _t = Task.Run(async () => { try { await _s.WaitForConnectionAsync(); var b = new byte[16]; ReceivedAnything = await _s.ReadAsync(b) > 0; } catch { } });
        }
        public async ValueTask DisposeAsync() { _s.Dispose(); try { await _t; } catch { } }
    }

    [Fact]
    public async Task AHookProcessThatGoesAwayCancelsOnlyItsOwnRequest()
    {
        Start();
        // two identical, independent invocations (same session, same command)
        var msg = OrvexHookClient.Reduce(Event("Bash", new { command = "dir" }))!;
        var a = await RawSend(msg);
        await Until(() => _store.Pending().Count == 1); var ra = _store.Pending()[0];
        var b = await RawSend(msg);
        await Until(() => _store.Pending().Count == 2); var rb = _store.Pending().Single(r => r.Id != ra.Id);
        Assert.NotEqual(ra.Invocation, rb.Invocation);
        a.Dispose(); // the product killed that hook process
        await Until(() => _store.Pending().Count == 1);
        Assert.Equal(rb.Id, _store.Pending()[0].Id);
        Assert.Equal(("cancelled", ra.Id), (Assert.Single(_store.Recent()).Outcome, _store.Recent()[0].Id));
        Assert.Equal(PilotDecideResult.Accepted, Decide(rb, "allow"));
        Assert.Contains("allow", await ReadLine(b));
        b.Dispose();
    }

    [Fact]
    public async Task ADecisionNobodyAcknowledgedIsUnconfirmedNotSent()
    {
        Start();
        var c = await RawSend(OrvexHookClient.Reduce(Event("Bash", new { command = "dir" }))!);
        await Until(() => _store.Pending().Count == 1);
        Decide(_store.Pending()[0], "allow");
        Assert.Contains("allow", await ReadLine(c));
        c.Dispose(); // the hook process died before it handed the decision on and acknowledged it
        await Until(() => _store.Recent().Count == 1);
        Assert.Equal(("unconfirmed", "allow", false), (_store.Recent()[0].Outcome, _store.Recent()[0].Decision, _store.Recent()[0].Confirmed));
    }

    [Fact]
    public async Task MalformedOrOversizedInputGetsNoCard()
    {
        Start();
        foreach (var line in new[] { "not json", "{\"v\":2,\"ev\":\"permission\"}", "{\"v\":1,\"ev\":\"stop\",\"session_id\":\"x\",\"cwd\":\"C:\\\\\",\"tool_name\":\"Bash\"}", new string('x', 20000) })
        {
            try
            {
                using var c = await RawSend(line, newline: line.Length < 20000);
                Assert.True(await ReadLine(c) is null or "{\"decision\":\"none\"}");
            }
            // past the line limit the channel may close while the client is still writing: that is the refusal too
            catch (IOException) when (line.Length >= 20000) { }
        }
        Assert.Empty(_store.Pending());
    }

    private async Task<NamedPipeClientStream> RawSend(string line, bool newline = true)
    {
        var c = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        await c.ConnectAsync(3000);
        await c.WriteAsync(Encoding.UTF8.GetBytes(line + (newline ? "\n" : ""))); await c.FlushAsync();
        // the channel expects the client message first; this raw client is the agent executable too (same process), as far as the fake table goes
        return c;
    }

    private static async Task<string?> ReadLine(Stream s)
    {
        using var cts = new CancellationTokenSource(5000); var bytes = new List<byte>(); var one = new byte[1];
        try { while (await s.ReadAsync(one, cts.Token) == 1) { if (one[0] == '\n') return Encoding.UTF8.GetString(bytes.ToArray()); bytes.Add(one[0]); } } catch (OperationCanceledException) { }
        return null;
    }
}
