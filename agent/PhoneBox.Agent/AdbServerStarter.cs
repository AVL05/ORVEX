using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace PhoneBox.Agent;

/// <summary>
/// Starts an adb server for the pilot only when there is none (nothing listens on the server's loopback port), with a known
/// local adb.exe (the configured one or the Android SDK's platform-tools of this user), and only ever with
/// <c>start-server</c>. An existing server is never stopped, restarted or replaced (no <c>kill-server</c>), and the pilot's
/// ownership and identity checks then run on whatever server answers, as before.
/// </summary>
internal static class AdbServerStarter
{
    /// <summary>The adb.exe to use: the configured path, else the SDK's platform-tools of this user; null when there is none.</summary>
    internal static string? TrustedAdb(string? configured, string? localAppData = null, string? androidHome = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(configured)) candidates.Add(configured.Trim());
        else
        {
            if (!string.IsNullOrWhiteSpace(androidHome)) candidates.Add(Path.Combine(androidHome, "platform-tools", "adb.exe"));
            var local = localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(local)) candidates.Add(Path.Combine(local, "Android", "Sdk", "platform-tools", "adb.exe"));
        }
        foreach (var c in candidates)
        {
            if (!Path.IsPathFullyQualified(c) || c.StartsWith(@"\\", StringComparison.Ordinal)) continue; // a network path is not "local"
            if (!string.Equals(Path.GetFileName(c), "adb.exe", StringComparison.OrdinalIgnoreCase)) continue;
            if (File.Exists(c)) return c;
        }
        return null;
    }

    /// <summary>Whether something accepts connections on the server's loopback port (a server, or whatever else holds the port).</summary>
    internal static bool Listening(int port)
    {
        try
        {
            using var c = new TcpClient();
            return c.ConnectAsync(IPAddress.Loopback, port).Wait(1500) && c.Connected;
        }
        catch { return false; }
    }

    /// <summary>One bounded attempt. True when a server answers afterwards (started now or found already there).</summary>
    internal static async Task<bool> StartAsync(string adbExe, int port, ILogger log, CancellationToken ct)
    {
        if (Listening(port)) return true; // never touch an existing server
        var info = new ProcessStartInfo(adbExe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        info.ArgumentList.Add("-P"); info.ArgumentList.Add(port.ToString());
        info.ArgumentList.Add("start-server");
        try
        {
            using var p = Process.Start(info);
            if (p is null) return false;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(20));
            try { await p.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException) { try { if (!p.HasExited) p.Kill(); } catch { } return Listening(port); }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            log.LogInformation("pilot: could not start the adb server: {Msg}", ex.Message);
            return false;
        }
        return Listening(port);
    }
}
