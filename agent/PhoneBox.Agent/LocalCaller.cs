using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.AspNetCore.Connections.Features;

namespace PhoneBox.Agent;

/// <summary>
/// The authentication boundary of the local port (127.0.0.1): the process at the other end of the connection must run as the same
/// Windows user as the agent. Loopback, Host and Origin say nothing about who is calling; the operating system does (the owner PID of
/// the client's side of the connection, then the user SID of that process's token). Anything unknown is refused.
/// <para>Limit: it does not separate processes of the same user. A hostile program running as the owner can already read and change
/// everything the agent reads and changes.</para>
/// </summary>
internal static class LocalCaller
{
    private const uint QueryLimitedInformation = 0x1000, TokenQuery = 0x0008;
    private static readonly object CacheKey = new();

    /// <summary>The check for one request, remembered for the life of its connection.</summary>
    internal static bool IsCurrentUser(HttpContext ctx)
    {
        if (!OperatingSystem.IsWindows()) return true; // the pilot is a Windows product; elsewhere the previous rules apply
        var items = ctx.Features.Get<IConnectionItemsFeature>()?.Items;
        if (items is not null && items.TryGetValue(CacheKey, out var known)) return (bool)known!;
        var allowed = Check(ctx.Connection.RemotePort, ctx.Connection.LocalPort);
        if (items is not null) items[CacheKey] = allowed;
        return allowed;
    }

    /// <summary>True when the client of the loopback connection <paramref name="clientPort"/> → <paramref name="serverPort"/> is this user.</summary>
    internal static bool Check(int clientPort, int serverPort) =>
        // the row whose local end is the client's port is the client's side of the connection
        LoopbackTcpOwner.ServerPid(clientPort, serverPort) is { } pid && SameUser(pid);

    internal static bool SameUser(int pid)
    {
        if (!OperatingSystem.IsWindows()) return false;
        var process = OpenProcess(QueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero) return false;
        try
        {
            if (!OpenProcessToken(process, TokenQuery, out var token)) return false;
            try
            {
                using var theirs = new WindowsIdentity(token);
                using var mine = WindowsIdentity.GetCurrent();
                return theirs.User is { } user && mine.User is { } own && user.Equals(own);
            }
            finally { CloseHandle(token); }
        }
        catch (Exception e) when (e is ArgumentException or System.Security.SecurityException) { return false; }
        finally { CloseHandle(process); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
}
