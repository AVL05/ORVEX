using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace PhoneBox.Agent;

/// <summary>
/// Questions about a process that are asked every second or two, answered without exceptions. <c>System.Diagnostics.Process</c>
/// throws for every protected process whose times cannot be read and for every PID that is gone, which on a normal Windows
/// computer is dozens of exceptions a second. Same access right as .NET uses (limited query), so the same processes answer.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class ProcessProbe
{
    private const uint QueryLimitedInformation = 0x1000, StillActive = 259;

    /// <summary>Start time (FILETIME, UTC) and CPU time used so far, or null when the process is gone or not readable.</summary>
    public static (long Started, TimeSpan Cpu)? Times(int pid)
    {
        var handle = OpenProcess(QueryLimitedInformation, false, pid);
        if (handle == 0) return null;
        try
        {
            return GetProcessTimes(handle, out var created, out _, out var kernel, out var user)
                ? (created, new TimeSpan(kernel + user)) : null;
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>True when the process can be opened and has not exited.</summary>
    public static bool Running(int pid)
    {
        var handle = OpenProcess(QueryLimitedInformation, false, pid);
        if (handle == 0) return false;
        try { return GetExitCodeProcess(handle, out var code) && code == StillActive; }
        finally { CloseHandle(handle); }
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr handle, out long creation, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(IntPtr handle, out uint code);
}
