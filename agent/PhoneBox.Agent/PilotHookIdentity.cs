using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

/// <summary>What the operating system says about a process; replaced by a fake in tests.</summary>
internal interface IProcessInfo
{
    string? ImagePath(int pid);
    long? StartTime(int pid);
    int? Parent(int pid);
}

/// <summary>Windows: reads the process table with the user's own rights (no elevation, nothing is changed).</summary>
internal sealed class WindowsProcessInfo : IProcessInfo
{
    private const uint QueryLimited = 0x1000;

    public string? ImagePath(int pid)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var h = OpenProcess(QueryLimited, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024); var n = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString(0, n) : null;
        }
        finally { CloseHandle(h); }
    }

    public long? StartTime(int pid)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var h = OpenProcess(QueryLimited, false, pid);
        if (h == IntPtr.Zero) return null;
        try { return GetProcessTimes(h, out var c, out _, out _, out _) ? c : null; }
        finally { CloseHandle(h); }
    }

    public int? Parent(int pid)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var h = OpenProcess(QueryLimited, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var pbi = new PROCESS_BASIC_INFORMATION();
            return NtQueryInformationProcess(h, 0, ref pbi, Marshal.SizeOf<PROCESS_BASIC_INFORMATION>(), out _) == 0 ? (int)pbi.InheritedFromUniqueProcessId : null;
        }
        finally { CloseHandle(h); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_BASIC_INFORMATION
    {
        public IntPtr ExitStatus, PebBaseAddress, AffinityMask, BasePriority, UniqueProcessId, InheritedFromUniqueProcessId;
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(IntPtr h, out long creation, out long exit, out long kernel, out long user);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(IntPtr h, int cls, ref PROCESS_BASIC_INFORMATION info, int size, out int returned);
}

/// <summary>
/// Who a hook invocation really is (Phase 13B.1). The pipe tells the agent the process id of the hook client; from there the agent walks
/// the process tree itself, with the operating system, and decides which product session the request comes from. Nothing the payload
/// says about the product or the session is believed until it matches that tree.
///
/// Limits, stated plainly: a name in a payload, a shared secret and a per-user ACL do not prove which process is speaking (every
/// process of the same Windows user can read what the user can read). What is checked here is the lineage: the hook client is this very
/// agent executable, and it was started, through a chain of real processes whose start times are consistent, by the product's process.
/// </summary>
internal static class PilotHookIdentity
{
    private const int MaxDepth = 16;

    /// <summary>The ancestors of <paramref name="pid"/>, nearest first, each with its image path; the chain stops at the first link that cannot be verified.</summary>
    internal static List<(int Pid, string Image)> Ancestors(IProcessInfo os, int pid)
    {
        var list = new List<(int, string)>();
        var child = pid; var childStart = os.StartTime(pid);
        for (var i = 0; i < MaxDepth && childStart is not null; i++)
        {
            if (os.Parent(child) is not { } parent || parent <= 4 || parent == child) break;
            // a parent that started after its child is a reused process id, not the parent
            if (os.StartTime(parent) is not { } start || start >= childStart) break;
            if (os.ImagePath(parent) is not { Length: > 0 } image) break;
            list.Add((parent, image));
            child = parent; childStart = start;
        }
        return list;
    }

    private static readonly Regex Uuid = new(@"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex RolloutUuid = new(@"-([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\.jsonl$", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    internal static bool ActiveStatus(string status) => status is "busy" or "waiting";

    /// <summary>
    /// The live session this hook invocation belongs to, with the product, or null when it cannot be verified.
    /// Claude Code: the session's own process (its pid, which Claude Code writes and the monitor checks against the process start time)
    /// must be an ancestor of the hook client, and the payload's session id must be that session's id.
    /// Codex: an ancestor must be the signed-package <c>codex.exe</c> (the Store package folder is writable only by the system), and the
    /// payload's session id must equal, exactly and in full, the thread id of a live Codex session. Codex gives the monitor no process id
    /// per thread, so for Codex the session is bound by the exact id, not by the process.
    /// </summary>
    internal static (string Product, AgentSession Session)? Attribute(IProcessInfo os, IReadOnlyList<AgentSession> sessions, int clientPid, string sessionId, string? programFiles = null)
    {
        if (!Uuid.IsMatch(sessionId.ToLowerInvariant())) return null;
        var chain = Ancestors(os, clientPid);
        if (chain.Count == 0) return null;
        var claude = sessions.FirstOrDefault(s => s.Tool == "claude" && s.Id == "claude:" + sessionId.ToLowerInvariant() && ActiveStatus(s.Status)
            && s.Pid is int p && chain.Any(a => a.Pid == p));
        if (claude is not null) return ("claude", claude);
        var store = Path.Combine(programFiles ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps") + Path.DirectorySeparatorChar + "OpenAI.Codex_";
        if (chain.Any(a => a.Image.StartsWith(store, StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetFileName(a.Image), "codex.exe", StringComparison.OrdinalIgnoreCase)))
        {
            var codex = sessions.Where(s => s.Tool == "codex" && ActiveStatus(s.Status)
                && RolloutUuid.Match(s.Id) is { Success: true } m && string.Equals(m.Groups[1].Value, sessionId, StringComparison.OrdinalIgnoreCase)).ToList();
            if (codex.Count == 1) return ("codex", codex[0]);
        }
        return null;
    }

    /// <summary>The same file as another path, ignoring case and the form of the path.</summary>
    internal static bool SameImage(string? a, string? b) =>
        a is { Length: > 0 } && b is { Length: > 0 } && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
}
