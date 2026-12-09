using System.Runtime.InteropServices;

namespace PhoneBox.Agent;

/// <summary>
/// Which process owns the SERVER end of an established loopback TCP connection, from the operating system's own TCP table
/// (documented <c>GetExtendedTcpTable</c>, owner-pid class; no administrator needed). The adb server's side of a
/// connection that the pilot opened from client port C is the row "local 127.0.0.1:serverPort, remote 127.0.0.1:C".
/// Windows only; elsewhere, or on any failure, the answer is null and the pilot refuses to use the server.
/// </summary>
internal static class LoopbackTcpOwner
{
    private const int AfInet = 2;
    private const int TcpTableOwnerPidAll = 5;
    private const uint Loopback = 0x0100007F; // 127.0.0.1 in network byte order, as the table stores it

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int tableClass, uint reserved);

    internal static int? ServerPid(int serverPort, int clientPort)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            var size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, false, AfInet, TcpTableOwnerPidAll, 0);
            for (var attempt = 0; attempt < 4; attempt++)
            {
                var buffer = Marshal.AllocHGlobal(size);
                try
                {
                    var result = GetExtendedTcpTable(buffer, ref size, false, AfInet, TcpTableOwnerPidAll, 0);
                    if (result == 122) continue; // ERROR_INSUFFICIENT_BUFFER: the table grew; size was updated
                    if (result != 0) return null;
                    var rows = Marshal.ReadInt32(buffer);
                    int? found = null;
                    for (var i = 0; i < rows; i++)
                    {
                        var row = buffer + 4 + i * 24; // state, local addr, local port, remote addr, remote port, pid
                        if ((uint)Marshal.ReadInt32(row, 4) != Loopback || (uint)Marshal.ReadInt32(row, 12) != Loopback) continue;
                        if (Port(Marshal.ReadInt32(row, 8)) != serverPort || Port(Marshal.ReadInt32(row, 16)) != clientPort) continue;
                        var pid = Marshal.ReadInt32(row, 20);
                        if (found is not null && found != pid) return null; // ambiguous
                        found = pid;
                    }
                    return found;
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException or OutOfMemoryException) { }
        return null;
    }

    private static int Port(int raw) => ((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF); // network byte order in the low 16 bits
}
