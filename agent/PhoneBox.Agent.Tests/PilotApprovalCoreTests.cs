using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;
using PhoneBox.Agent;

/// <summary>Phase 13B.1: the approval store, the closed schemas and who a hook invocation really is. Synthetic data only.</summary>
public sealed class PilotApprovalCoreTests
{
    internal const string Sid = "0a1b2c3d-1111-4222-8333-444455556666";
    private const string Cwd = @"C:\w\ORVEX";

    internal static PilotRequest Req(string id = "aaaaaaaaaaaa", string inv = "1111111111111111", string cmd = "git status", long ttlMs = 60_000, string product = "claude")
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return new PilotRequest(id, inv, product, "claude:" + Sid, new ApprovalSpec("bash", Cwd, Command: cmd), now, now + ttlMs);
    }

    private static PilotApprovals Store(bool ready = true) => new() { RemoteReady = () => ready };

    /// <summary>A stand-in list: production approves nothing (audit H1), but the schema, binding and delivery rules must keep holding
    /// for whatever is ever added.</summary>
    internal static readonly Regex[] TestOps = new[]
    {
        @"git status( (-s|--short|-b|--branch|-sb|--porcelain))*", @"git log( (--oneline|--graph|--decorate|--stat|-n [1-9][0-9]?|-[1-9][0-9]?))*",
        @"git branch --show-current", @"git rev-parse (HEAD|--abbrev-ref HEAD|--show-toplevel)", @"(git|node|dotnet|python|npm) --version", @"(pwd|whoami|hostname|ls|dir)",
    }.Select(x => new Regex(@"\A" + x + @"\z", RegexOptions.CultureInvariant)).ToArray();

    private static (ApprovalSpec? Spec, string? Refusal) Eval(HookPayload p, string product = "claude") => PilotApprovalPolicy.Evaluate(p, product, TestOps);

    [Theory]
    [InlineData("git status")] [InlineData("git log --oneline")] [InlineData("git --version")] [InlineData("ls")] [InlineData("whoami")]
    public void ProductionOffersNoOperationAtAll(string command)
    {
        var p = new HookPayload(Sid, Cwd, "Bash", JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["command"] = command }));
        Assert.Empty(PilotApprovalPolicy.Decidable);
        Assert.Null(PilotApprovalPolicy.Evaluate(p).Spec);
        Assert.NotNull(PilotApprovalPolicy.Evaluate(p).Refusal);
    }

    [Fact]
    public async Task ADecisionIsOnDiskBeforeItIsTakenAndWithoutTheTrailThereIsNone()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pb-audit-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(dir, "audit.jsonl");
            var s = new PilotApprovals(audit: new ApprovalAudit(path)) { RemoteReady = () => true };
            var r = Req(); var ask = s.RequestAsync(r, CancellationToken.None);
            Assert.Equal(PilotDecideResult.Accepted, s.Decide(r.Id, PilotApprovals.Digest(r), "deny", () => true, "wifi:d@0"));
            var line = Assert.Single(File.ReadAllLines(path));
            Assert.Contains("\"decided\"", line); Assert.Contains(r.Id, line); Assert.Contains("wifi:d@0", line);
            Assert.DoesNotContain("git status", line); Assert.DoesNotContain(PilotApprovals.Digest(r), line);
            await ask;

            // the trail cannot be written (a directory is in its place): the answer is refused and the request stays the product's
            var blocked = Path.Combine(dir, "blocked"); Directory.CreateDirectory(blocked);
            var broken = new PilotApprovals(audit: new ApprovalAudit(blocked)) { RemoteReady = () => true };
            var r2 = Req("bbbbbbbbbbbb"); var ask2 = broken.RequestAsync(r2, CancellationToken.None);
            Assert.Equal(PilotDecideResult.Unrecorded, broken.Decide(r2.Id, PilotApprovals.Digest(r2), "allow", () => true, "wifi:d@0"));
            broken.CancelAll("test");
            Assert.Null((await ask2).Decision);
        }
        finally { Directory.Delete(dir, true); }
    }

    private static async Task Until(Func<bool> c) { for (var i = 0; i < 200 && !c(); i++) await Task.Delay(10); Assert.True(c()); }

    // ---------------- policy: what is shown is what there is ----------------

    [Theory]
    [InlineData("\u202E")] // right-to-left override
    [InlineData("\u2028")] // line separator: would forge a second line on the card
    [InlineData("\u2029")]
    [InlineData("\u200B")] // zero width space
    [InlineData("\u2066")] // bidi isolate
    [InlineData("\u00A0")] // a space that is not a space
    [InlineData("\uE000")] // private use: no defined shape
    [InlineData("\uD800")] // unpaired surrogate
    public void TextThatWouldNotBeShownAsItIsStaysOnThePc(string hidden)
    {
        static HookPayload P(string cwd, string json) => new(Sid, cwd, "Bash", JsonDocument.Parse(json).RootElement.Clone());
        Assert.NotNull(Eval(P(Cwd, """{"command":"git status","description":"Show the status"}""")).Spec);
        Assert.Null(Eval(P(Cwd + hidden, """{"command":"git status"}""")).Spec);
        var note = new HookPayload(Sid, Cwd, "Bash", JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["command"] = "git status", ["description"] = "a" + hidden + "b" }));
        Assert.Null(Eval(note).Spec);
    }

    [Fact]
    public void AnOpaqueStringInTheNoteStaysOnThePc()
    {
        var p = new HookPayload(Sid, Cwd, "Bash", JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["command"] = "git status", ["description"] = new string('a', 20) + new string('7', 20) }));
        Assert.Null(Eval(p).Spec);
    }

    // ---------------- audit trail ----------------

    private sealed class Lines : Microsoft.Extensions.Logging.ILogger<PilotApprovals>
    {
        public readonly List<string> All = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel level) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel level, Microsoft.Extensions.Logging.EventId id, TState state, Exception? e, Func<TState, Exception?, string> format) { lock (All) All.Add(format(state, e)); }
    }

    [Fact]
    public async Task EveryAnswerAndOutcomeIsLoggedWithoutWhatItRuns()
    {
        var log = new Lines(); var s = new PilotApprovals(log: log) { RemoteReady = () => true };
        var r = Req(cmd: "git log --oneline");
        var ask = s.RequestAsync(r, CancellationToken.None);
        s.Decide(r.Id, "0000000000000000", "allow", () => true, "wifi:dev1");
        s.Decide("not\nanid", "0000000000000000", "allow", () => true, "usb");
        s.Decide(r.Id, PilotApprovals.Digest(r), "deny", () => true, "usb");
        await ask;
        s.Delivered(r.Id, true);
        var text = string.Join('\n', log.All);
        Assert.Contains(r.Id + ": answer from wifi:dev1 -> Mismatch", text);
        Assert.Contains("(invalid): answer from usb -> Gone", text);
        Assert.Contains(r.Id + ": answer from usb -> Accepted (deny)", text);
        Assert.Contains(r.Id + ": sent deny for claude", text);
        Assert.DoesNotContain("git log", text);
        Assert.DoesNotContain(r.Spec.Cwd, text);
        Assert.DoesNotContain(PilotApprovals.Digest(r), text);
    }

    // ---------------- store: atomic decisions, revocation, disconnection, replay, concurrency ----------------

    [Fact]
    public async Task AnAnswerNeedsTheRightDigestAndAnAuthorizationReadAtThatMoment()
    {
        var s = Store(); var r = Req();
        var ask = s.RequestAsync(r, CancellationToken.None);
        Assert.Equal(PilotDecideResult.Mismatch, s.Decide(r.Id, "0000000000000000", "allow", () => true));
        Assert.Equal(PilotDecideResult.Gone, s.Decide(r.Id, PilotApprovals.Digest(r), "always", () => true));
        Assert.Equal(PilotDecideResult.Gone, s.Decide("ffffffffffff", PilotApprovals.Digest(r), "allow", () => true));
        Assert.Equal(PilotDecideResult.Revoked, s.Decide(r.Id, PilotApprovals.Digest(r), "allow", () => false));
        Assert.False(ask.IsCompleted); // none of those consumed the request
        Assert.Equal(PilotDecideResult.Accepted, s.Decide(r.Id, PilotApprovals.Digest(r), "allow", () => true));
        Assert.Equal("allow", (await ask).Decision);
    }

    [Fact]
    public async Task AuthorizationRevokedWhileTheAnswerIsBeingReceivedCannotCompleteIt()
    {
        var s = Store(); var r = Req(); var allowed = true;
        var ask = s.RequestAsync(r, CancellationToken.None);
        // the owner's switch goes off after the tablet sent its answer and before the store consumes it: the check is inside the lock
        var result = s.Decide(r.Id, PilotApprovals.Digest(r), "allow", () => { var now = allowed; allowed = false; return now && allowed; });
        Assert.Equal(PilotDecideResult.Revoked, result);
        s.RemoteReady = () => false; s.Sweep();
        Assert.Null((await ask).Decision);
        Assert.Equal("cancelled", Assert.Single(s.Recent()).Outcome);
    }

    [Fact]
    public async Task LosingTheAuthorizedTabletCancelsWhatIsPending()
    {
        var ready = true; var s = new PilotApprovals { RemoteReady = () => ready };
        var r = Req(); var ask = s.RequestAsync(r, CancellationToken.None);
        Assert.Single(s.Pending());
        ready = false; s.Sweep();
        Assert.Null((await ask).Decision);
        Assert.Empty(s.Pending());
        Assert.Equal(PilotDecideResult.Gone, s.Decide(r.Id, PilotApprovals.Digest(r), "allow", () => true)); // a late answer finds nothing
        Assert.Equal("cancelled", Assert.Single(s.Recent()).Outcome);
    }

    [Fact]
    public async Task NothingIsOfferedWithoutATabletAndNothingSurvivesARestart()
    {
        var off = Store(ready: false);
        Assert.Null((await off.RequestAsync(Req(), CancellationToken.None)).Decision);
        Assert.Empty(off.Pending());
        var a = Store(); var r = Req(); _ = a.RequestAsync(r, CancellationToken.None);
        var fresh = Store(); // a restarted agent: same ids and digests decide nothing
        Assert.Equal(PilotDecideResult.Gone, fresh.Decide(r.Id, PilotApprovals.Digest(r), "allow", () => true));
        Assert.Empty(fresh.Pending());
    }

    [Fact]
    public async Task AnExpiredRequestIsClosedAndCannotBeAnswered()
    {
        var s = Store(); var r = Req(ttlMs: 150);
        var ask = s.RequestAsync(r, CancellationToken.None);
        Assert.Null((await ask).Decision);
        Assert.Equal(PilotDecideResult.Gone, s.Decide(r.Id, PilotApprovals.Digest(r), "allow", () => true));
        Assert.Equal("expired", Assert.Single(s.Recent()).Outcome);
    }

    [Fact]
    public async Task ConcurrentAnswersAndReplaysConsumeTheRequestExactlyOnce()
    {
        for (var round = 0; round < 40; round++)
        {
            var s = Store(); var r = Req(id: PilotApprovals.NewId());
            var ask = s.RequestAsync(r, CancellationToken.None);
            var d = PilotApprovals.Digest(r);
            var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => s.Decide(r.Id, d, i % 2 == 0 ? "allow" : "deny", () => true))));
            Assert.Equal(1, results.Count(x => x == PilotDecideResult.Accepted));
            Assert.Equal(7, results.Count(x => x == PilotDecideResult.Gone));
            Assert.NotNull((await ask).Decision);
        }
    }

    [Fact]
    public async Task CancellingOneInvocationNeverTouchesAnIdenticalIndependentOne()
    {
        var s = Store(); using var goneA = new CancellationTokenSource(); using var goneB = new CancellationTokenSource();
        var a = Req(id: "aaaaaaaaaaaa", inv: "aaaaaaaaaaaaaaaa"); var b = Req(id: "bbbbbbbbbbbb", inv: "bbbbbbbbbbbbbbbb"); // same session, same command
        var askA = s.RequestAsync(a, goneA.Token); var askB = s.RequestAsync(b, goneB.Token);
        Assert.NotEqual(PilotApprovals.Digest(a), PilotApprovals.Digest(b));
        goneA.Cancel();
        Assert.Null((await askA).Decision);
        Assert.Equal("bbbbbbbbbbbb", Assert.Single(s.Pending()).Id);
        Assert.Equal(PilotDecideResult.Mismatch, s.Decide(b.Id, PilotApprovals.Digest(a), "allow", () => true)); // A's digest does not answer B
        Assert.Equal(PilotDecideResult.Accepted, s.Decide(b.Id, PilotApprovals.Digest(b), "allow", () => true));
        Assert.Equal("allow", (await askB).Decision);
        Assert.Equal(["cancelled"], s.Recent().Where(o => o.Id == "aaaaaaaaaaaa").Select(o => o.Outcome));
    }

    [Fact]
    public async Task ADecisionSentIsNotAResultConfirmedByTheProduct()
    {
        var s = Store(); var r = Req();
        var ask = s.RequestAsync(r, CancellationToken.None);
        Assert.Equal(PilotDecideResult.Accepted, s.Decide(r.Id, PilotApprovals.Digest(r), "deny", () => true));
        await ask;
        Assert.Empty(s.Recent()); // decided, delivery not reported yet: no outcome claimed
        s.Delivered(r.Id, acknowledged: true);
        var o = Assert.Single(s.Recent());
        Assert.Equal(("sent", "deny", false), (o.Outcome, o.Decision, o.Confirmed)); // delivered to the hook, never "confirmed"
        var r2 = Req(id: "cccccccccccc"); var ask2 = s.RequestAsync(r2, CancellationToken.None);
        s.Decide(r2.Id, PilotApprovals.Digest(r2), "allow", () => true); await ask2;
        s.Delivered(r2.Id, acknowledged: false);
        Assert.Equal("unconfirmed", s.Recent().Last().Outcome);
        Assert.All(s.Recent(), x => Assert.False(x.Confirmed));
    }

    [Fact]
    public void WhatWasNotOfferedIsRecordedWithoutItsContentAndOnlyWhenATabletIsThere()
    {
        var s = Store(); s.Delegate("claude", "claude:" + Sid, "Change a file", "this kind of action stays on the PC");
        var o = Assert.Single(s.Recent());
        Assert.Equal("delegated", o.Outcome);
        Store(false).Delegate("claude", "x", "y", "z");
        Assert.Empty(Store(false).Recent());
        Assert.DoesNotContain("git", JsonSerializer.Serialize(o));
    }

    [Fact]
    public async Task ARequestThatExpiresWhileBeingAuthorizedIsNotConsumed()
    {
        var s = Store(); var r = Req(ttlMs: 120);
        var ask = s.RequestAsync(r, CancellationToken.None);
        var result = s.Decide(r.Id, PilotApprovals.Digest(r), "allow", () => { Thread.Sleep(250); return true; }); // authorization is slow, the request runs out meanwhile
        Assert.Equal(PilotDecideResult.Gone, result);
        Assert.Null((await ask).Decision);
        Assert.Equal("expired", Assert.Single(s.Recent()).Outcome);
    }

    [Fact]
    public async Task ACancellationRacingAnAnswerLeavesExactlyOneOutcome()
    {
        for (var round = 0; round < 60; round++)
        {
            var s = Store(); var r = Req(id: PilotApprovals.NewId()); using var gone = new CancellationTokenSource();
            var ask = s.RequestAsync(r, gone.Token);
            using var gate = new ManualResetEventSlim(false);
            var decide = Task.Run(() => { gate.Wait(); return s.Decide(r.Id, PilotApprovals.Digest(r), "allow", () => true); });
            var cancel = Task.Run(() => { gate.Wait(); gone.Cancel(); });
            gate.Set();
            var res = await decide; await cancel; var answer = await ask;
            if (res == PilotDecideResult.Accepted) Assert.Equal("allow", answer.Decision); // the answer won: it is delivered, the late cancel changes nothing
            else { Assert.Equal(PilotDecideResult.Gone, res); Assert.Null(answer.Decision); Assert.Equal("cancelled", Assert.Single(s.Recent()).Outcome); }
        }
    }

    // ---------------- one structure: what is shown is what is bound ----------------

    [Fact]
    public void EveryFieldThatAffectsTheActionIsShownAndChangesTheDigest()
    {
        var baseR = Req();
        string D(PilotRequest r) => PilotApprovals.Digest(r);
        PilotRequest With(Func<ApprovalSpec, ApprovalSpec> f) => baseR with { Spec = f(baseR.Spec) };
        var variants = new[]
        {
            With(s => s with { Cwd = @"C:\other" }), With(s => s with { Command = "git status -s" }), With(s => s with { Background = true }),
            With(s => s with { TimeoutMs = 5000 }), With(s => s with { Description = "x" }), baseR with { Id = "bbbbbbbbbbbb" },
            baseR with { Invocation = "2222222222222222" }, baseR with { SessionKey = "claude:other" }, baseR with { Product = "codex" },
        };
        Assert.Equal(variants.Length + 1, variants.Select(D).Append(D(baseR)).Distinct().Count());
        var shown = With(s => s with { Background = true, TimeoutMs = 5000, Description = "why" }).Spec.Show();
        Assert.Contains(Cwd, shown); Assert.Contains("git status", shown); Assert.Contains("background", shown); Assert.Contains("5000", shown); Assert.Contains("why", shown);
    }

    // ---------------- closed schemas: only terminal commands and file reads ----------------

    private static HookPayload P(string tool, object input, string cwd = Cwd, bool unrecognized = false) =>
        new(Sid, cwd, tool, JsonSerializer.SerializeToElement(input), unrecognized);

    [Fact]
    public void OnlyAHarmlessClosedListCommandIsOffered()
    {
        var (b, why) = Eval(P("Bash", new { command = "git status -s", description = "Check the tree", timeout = 30000, run_in_background = false }));
        Assert.Null(why); Assert.Equal("git status -s", b!.Command); Assert.Equal(30000, b.TimeoutMs);
        foreach (var ok in new[] { "git status", "git log --oneline -n 5", "git branch --show-current", "git rev-parse HEAD", "node --version", "dotnet --version", "pwd", "dir", "ls" })
            Assert.Null(Eval(P("Bash", new { command = ok })).Refusal);
    }

    [Theory]
    [InlineData("git push")] [InlineData("git status --foo")] [InlineData("git status -s extra")] [InlineData("git log -n 999")] [InlineData("git diff")] [InlineData("git config --list")]
    [InlineData("python script.py")] [InlineData("python -c print(1)")] [InlineData("node -e 1")] [InlineData("npm install")] [InlineData("npx x")] [InlineData("powershell -c x")]
    [InlineData("cmd /c dir")] [InlineData("curl https://x")] [InlineData(@"dir C:\")] [InlineData("type a.txt")] [InlineData("rm a")] [InlineData("git  status")] [InlineData("GIT status")]
    [InlineData("whoami /all")] [InlineData("git status -s -x")]
    public void AnythingOutsideTheClosedListStaysWithTheProduct(string cmd) =>
        Assert.NotNull(Eval(P("Bash", new { command = cmd })).Refusal);

    [Fact]
    public void ABackgroundRunIsNotOffered() =>
        Assert.NotNull(Eval(P("Bash", new { command = "git status", run_in_background = true })).Refusal);

    [Fact]
    public void EveryReadIsDelegatedForNow()
    {
        Assert.NotNull(Eval(P("Read", new { file_path = @"C:\w\ORVEX\src\a.cs" })).Refusal);
        Assert.NotNull(Eval(P("Read", new { file_path = @"C:\w\ORVEX\a.cs", offset = 1, limit = 5 })).Refusal);
    }

    [Fact]
    public void CodexIsInformativeBecauseItsInputDoesNotSeparateTerminalFromNetwork()
    {
        Assert.NotNull(Eval(P("Bash", new { command = "git status" }), "codex").Refusal);
        Assert.Null(Eval(P("Bash", new { command = "git status" }), "claude").Refusal);
    }

    [Theory]
    [InlineData("WebFetch")] [InlineData("WebSearch")] [InlineData("mcp__srv__tool")] [InlineData("Edit")] [InlineData("Write")] [InlineData("MultiEdit")]
    [InlineData("NotebookEdit")] [InlineData("AskUserQuestion")] [InlineData("Glob")] [InlineData("Grep")] [InlineData("NetworkAccess")] [InlineData("SomethingNew")] [InlineData("")]
    public void EveryOtherToolAndUnknownSchemaStaysWithTheProduct(string tool) =>
        Assert.NotNull(Eval(P(tool, new { url = "https://x", file_path = @"C:\w\ORVEX\a" })).Refusal);

    [Theory]
    [InlineData("git status && git push")] [InlineData("git status  ")] [InlineData("git status; rm -rf x")] [InlineData("echo $(whoami)")] [InlineData("dir | more")] [InlineData("echo a > b.txt")]
    [InlineData("echo %PATH%")] [InlineData("git log\nrm x")] [InlineData("echo `id`")] [InlineData("curl -H 'Authorization: Bearer abc' https://x")]
    [InlineData("export API_KEY=1")] [InlineData("type .env")] [InlineData("type C:\\Users\\a\\.ssh\\id_rsa")] [InlineData("echo ghp_abcdefghijklmnopqrstuvwxyz0123")]
    [InlineData("echo QUJDREVGR0hJSktMTU5PUFFSU1RVVldYWVowMTIzNDU2Nzg5")]
    public void ACommandThatIsNotOneSimpleVisibleCommandStaysWithTheProduct(string cmd) =>
        Assert.NotNull(Eval(P("Bash", new { command = cmd })).Refusal);

    [Fact]
    public void ARequestWithAMissingOrUnrepresentedParameterStaysWithTheProduct()
    {
        Assert.NotNull(Eval(P("Bash", new { description = "no command" })).Refusal);
        Assert.NotNull(Eval(P("Bash", new { command = "dir", dangerouslyDisableSandbox = true })).Refusal);           // a field the card cannot show
        Assert.NotNull(Eval(P("Bash", new { command = "dir" }, unrecognized: true)).Refusal);                          // the hook client dropped fields
        Assert.NotNull(Eval(P("Bash", new { command = "dir" }, cwd: "relative\\dir")).Refusal);                        // no verifiable working directory
        Assert.NotNull(Eval(P("Bash", new { command = new string('a', 401) })).Refusal);                                // would be cut
        Assert.NotNull(Eval(P("Bash", new { command = "dir", timeout = "soon" })).Refusal);
        Assert.NotNull(Eval(P("Bash", new { command = " dir " })).Refusal);                                            // not shown exactly
        Assert.NotNull(Eval(new HookPayload(Sid, Cwd, "Bash")).Refusal);                                                // no input at all
            }

    // ---------------- who the hook invocation really is ----------------

    private sealed class FakeOs : IProcessInfo
    {
        public readonly Dictionary<int, (int Parent, long Start, string Image)> T = [];
        public string? ImagePath(int pid) => T.TryGetValue(pid, out var p) ? p.Image : null;
        public long? StartTime(int pid) => T.TryGetValue(pid, out var p) ? p.Start : null;
        public int? Parent(int pid) => T.TryGetValue(pid, out var p) ? p.Parent : null;
    }

    private const string Pf = @"C:\Program Files";
    private const string CodexExe = Pf + @"\WindowsApps\OpenAI.Codex_26.1.0_x64__abc\app\resources\codex.exe";
    private const string CodexSid = "0b1b2c3d-1111-4222-8333-444455556666";

    private static FakeOs Tree(string productImage, int productPid = 500)
    {
        var os = new FakeOs();
        os.T[productPid] = (4, 1000, productImage);
        os.T[600] = (productPid, 2000, @"C:\Windows\System32\cmd.exe");
        os.T[700] = (600, 3000, @"C:\agent\PhoneBoxAgent.exe"); // the hook client
        return os;
    }

    private static AgentSession Claude(string status = "waiting", int? pid = 500, string sid = Sid) =>
        new("claude:" + sid, "claude", "n", "ORVEX", status, null, 1, 1, Pid: pid);

    private static AgentSession Codex(string status = "busy", string sid = CodexSid) =>
        new($"codex:rollout-2026-12-09T10-00-00-{sid}.jsonl", "codex", "n", "ORVEX", status, null, 1, 2);

    [Fact]
    public void ClaudeIsBoundToItsOwnLiveSessionProcessThroughTheProcessTree()
    {
        var os = Tree(@"C:\Users\a\.local\bin\claude.exe");
        Assert.Equal("claude", PilotHookIdentity.Attribute(os, [Claude()], 700, Sid)!.Value.Product);
        Assert.Null(PilotHookIdentity.Attribute(os, [Claude()], 700, "00000000-dead-4eef-8000-000000000000"));          // a made-up session
        Assert.Null(PilotHookIdentity.Attribute(os, [Claude(sid: "00000000-dead-4eef-8000-000000000000")], 700, Sid));  // the right id is not live
        Assert.Null(PilotHookIdentity.Attribute(os, [Claude("idle")], 700, Sid));                                       // an inactive session
        Assert.Null(PilotHookIdentity.Attribute(os, [Claude(pid: 999)], 700, Sid));                                     // the session's process is not an ancestor
        Assert.Null(PilotHookIdentity.Attribute(os, [Claude(pid: null)], 700, Sid));                                    // a session with no process to check
        Assert.Null(PilotHookIdentity.Attribute(os, [Claude()], 701, Sid));                                             // a client the system cannot place in a tree
        Assert.Null(PilotHookIdentity.Attribute(os, [Claude()], 700, Sid[..8]));                                        // a partial id
    }

    [Fact]
    public void AReusedProcessIdIsNotAnAncestor()
    {
        var os = Tree(@"C:\claude.exe");
        os.T[500] = (4, 9000, @"C:\claude.exe"); // the process with that id started AFTER its supposed child
        Assert.Null(PilotHookIdentity.Attribute(os, [Claude()], 700, Sid));
    }

    [Fact]
    public void CodexNeedsTheStorePackageProcessAndTheExactThreadId()
    {
        var os = Tree(CodexExe);
        Assert.Equal("codex", PilotHookIdentity.Attribute(os, [Codex()], 700, CodexSid, Pf)!.Value.Product);
        Assert.Null(PilotHookIdentity.Attribute(os, [Codex()], 700, CodexSid[..8], Pf));                                    // no partial match
        Assert.Null(PilotHookIdentity.Attribute(os, [Codex()], 700, CodexSid[..^1] + "7", Pf));                             // not the same thread
        Assert.Null(PilotHookIdentity.Attribute(os, [Codex("idle")], 700, CodexSid, Pf));
        Assert.Null(PilotHookIdentity.Attribute(Tree(@"C:\Users\a\AppData\npm\codex.exe"), [Codex()], 700, CodexSid, Pf)); // a codex.exe anywhere else proves nothing
        Assert.Null(PilotHookIdentity.Attribute(Tree(@"C:\Program Files\WindowsApps\Evil.Pkg_1\codex.exe"), [Codex()], 700, CodexSid, Pf));
        Assert.Null(PilotHookIdentity.Attribute(os, [Codex(), Codex()], 700, CodexSid, Pf));                                // ambiguous
        // Claude's session id is never accepted from a Codex tree and the reverse
        Assert.Null(PilotHookIdentity.Attribute(os, [Claude(pid: 501)], 700, Sid, Pf));
    }
}
