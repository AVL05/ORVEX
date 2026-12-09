namespace PhoneBox.Agent;

/// <summary>A verified physical USB device: how every later adb call selects it (see <see cref="PilotUsbTransport"/>).</summary>
/// <param name="Serial">The adb serial.</param>
/// <param name="TransportId">adb's transport id on the server instance <paramref name="Generation"/>. Always present: the
/// pilot never writes to a device that adb did not number, and never addresses one by serial alone.</param>
/// <param name="ByFallback">Accepted through the Windows fallback (no <c>usb:</c> field in <c>adb devices -l</c>).</param>
/// <param name="Generation">The <see cref="AdbServerLink"/> it was verified on. A transport id means nothing on another
/// server (ids restart at 1), so a binding of another generation never equals a fresh one.</param>
internal sealed record PilotUsbBinding(string Serial, string TransportId, bool ByFallback, long Generation);

/// <summary>A present Windows USB device that exposes an ADB interface: <c>USB\VID_xxxx&amp;PID_xxxx\serial</c>.</summary>
internal sealed record UsbAdbDevice(string Vid, string Pid, string Serial);

/// <summary>
/// Which adb devices the pilot profile may use: physical USB ones, and no others (docs/custom/SECURITY.md, F02-05).
/// <list type="number">
/// <item>Primary: adb's own <c>usb:</c> field in <c>adb devices -l</c> (state <c>device</c>, no network-shaped serial).</item>
/// <item>Windows fallback, only when that field is missing (adb with the libusb backend prints none): ALL of
/// (a) the row is authorized, has a <c>transport_id</c>, and its serial appears in exactly one row;
/// (b) <c>adb -d get-serialno</c> names that serial: <c>-d</c> is adb's own "USB transport" selector (emulators, TCP and
///     mDNS devices are never USB transports) and fails when more than one USB device is attached;
/// (c) <c>adb -t &lt;id&gt; get-serialno</c> and <c>get-state</c> agree with the row;
/// (d) Windows lists exactly one present USB device with an ADB interface whose instance serial is that serial.
/// Nothing is accepted by serial format, model, manufacturer or Windows presence alone, and nothing is hardcoded to a
/// vendor or model. Any failed or ambiguous step rejects the device.</item>
/// </list>
/// Later calls use <c>-t id</c> and are preceded by a fresh identification (<see cref="IdentifyAsync"/> again), so a
/// disconnect, an adb server restart, a new transport id, a lost authorization or lost USB evidence invalidates it.
/// </summary>
internal static class PilotUsbTransport
{
    /// <summary>Runs adb with these arguments and returns its output; throws <see cref="IOException"/> on a failing exit code.</summary>
    internal delegate Task<string> AdbRun(IReadOnlyList<string> args, CancellationToken ct);

    /// <summary>A network-shaped serial (address:port, mDNS) or an emulator's: never a physical device, whatever adb says of it.</summary>
    private static bool NotPhysicalName(string serial) => AgentConfig.IsNetworkSerial(serial) || serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase);

    internal sealed record Row(string Serial, string State, string? TransportId, bool UsbField);

    internal static List<Row> ParseRows(string devicesLong)
    {
        var rows = new List<Row>();
        // the host protocol answers with the rows only; the command line prints a header first
        foreach (var line in devicesLong.Split((char)10).Where(l => !l.StartsWith("List of devices", StringComparison.Ordinal)))
        {
            var p = line.Split((char[])[' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 2) continue;
            var id = p.Skip(2).FirstOrDefault(x => x.StartsWith("transport_id:", StringComparison.Ordinal))?["transport_id:".Length..];
            if (id is not null && !(id.Length is > 0 and <= 9 && id.All(char.IsAsciiDigit))) id = null;
            rows.Add(new Row(p[0], p[1], id, p.Skip(2).Any(x => x.StartsWith("usb:", StringComparison.Ordinal))));
        }
        return rows;
    }

    /// <param name="windowsFallback">Windows, and an adb server on this computer (a remote server's USB is not ours to correlate).</param>
    /// <param name="windowsUsb">Present USB devices with an ADB interface, or null when Windows could not be asked.</param>
    internal static async Task<Dictionary<string, PilotUsbBinding>> IdentifyAsync(
        AdbRun adb, long generation, bool windowsFallback, Func<IReadOnlyList<UsbAdbDevice>?> windowsUsb, CancellationToken ct)
    {
        var bound = new Dictionary<string, PilotUsbBinding>(StringComparer.Ordinal);
        var rows = ParseRows(await adb(["devices", "-l"], ct));
        var perSerial = rows.GroupBy(r => r.Serial, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        // primary: adb's own field (as before, a serial that is listed twice is ambiguous and not used)
        foreach (var r in rows)
            if (r.State == "device" && r.UsbField && r.TransportId is not null && !NotPhysicalName(r.Serial) && perSerial[r.Serial] == 1)
                bound[r.Serial] = new PilotUsbBinding(r.Serial, r.TransportId, false, generation);
        if (!windowsFallback) return bound;

        var candidates = rows.Where(r => r.State == "device" && !r.UsbField && r.TransportId is not null
            && !NotPhysicalName(r.Serial) && perSerial[r.Serial] == 1).ToList();
        if (candidates.Count == 0) return bound;
        try
        {
            // adb's own USB transport classification: one answer, or an error (none or several USB transports)
            var usbSerial = (await adb(["-d", "get-serialno"], ct)).Trim();
            var row = candidates.SingleOrDefault(c => c.Serial == usbSerial);
            if (row is null) return bound;
            var id = row.TransportId!;
            if ((await adb(["-t", id, "get-serialno"], ct)).Trim() != row.Serial) return bound;
            if ((await adb(["-t", id, "get-state"], ct)).Trim() != "device") return bound;
            if (windowsUsb() is not { } present) return bound; // Windows could not be asked: fail closed
            var same = present.Where(d => string.Equals(d.Serial, row.Serial, StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
            if (same.Count != 1) return bound; // no interface, or two devices claiming the serial
            bound[row.Serial] = new PilotUsbBinding(row.Serial, id, true, generation);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException) { }
        return bound;
    }

    /// <summary>True when the device is still exactly what <paramref name="binding"/> says, judged from scratch.</summary>
    internal static async Task<bool> StillValidAsync(PilotUsbBinding binding, AdbRun adb, bool windowsFallback,
        Func<IReadOnlyList<UsbAdbDevice>?> windowsUsb, CancellationToken ct)
    {
        try
        {
            var now = await IdentifyAsync(adb, binding.Generation, windowsFallback, windowsUsb, ct);
            return now.TryGetValue(binding.Serial, out var current) && current == binding;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException) { return false; }
    }

    /// <summary>
    /// Whether an adb command only reads. Everything else (a reverse rule, a setting, a content insert, a start, a
    /// keystroke, a push) is preceded by <see cref="StillValidAsync"/>. <paramref name="args"/> are the arguments after the selector.
    /// </summary>
    internal static bool ReadOnly(IReadOnlyList<string> args) => args switch
    {
        ["reverse", "--list", ..] => true,
        ["shell", "getprop", ..] => true,
        ["shell", "pm", "path", ..] => true,
        ["shell", "dumpsys", ..] => true,
        ["shell", "content", "query", ..] => true,
        ["shell", "settings", "get", ..] => true,
        _ => false,
    };

    /// <summary>
    /// <c>USB\VID_04E8&amp;PID_6860\5200401AF4D2B465</c> to its parts; null for anything else (a composite function's
    /// <c>&amp;MI_nn</c> child, another bus, a generated instance id instead of a serial).
    /// </summary>
    internal static UsbAdbDevice? ParseUsbInstanceId(string? instanceId)
    {
        var parts = instanceId?.Split('\\');
        if (parts is not { Length: 3 } || !parts[0].Equals("USB", StringComparison.OrdinalIgnoreCase) || parts[2].Length == 0 || parts[2].Contains('&')) return null;
        var ids = parts[1].Split('&');
        if (ids.Length != 2 || !ids[0].StartsWith("VID_", StringComparison.OrdinalIgnoreCase) || !ids[1].StartsWith("PID_", StringComparison.OrdinalIgnoreCase)) return null;
        var vid = ids[0][4..]; var pid = ids[1][4..];
        return IsHex4(vid) && IsHex4(pid) ? new UsbAdbDevice(vid.ToUpperInvariant(), pid.ToUpperInvariant(), parts[2]) : null;
    }

    private static bool IsHex4(string s) => s.Length == 4 && s.All(char.IsAsciiHexDigit);
}
