using System.Runtime.InteropServices;

namespace PhoneBox.Agent;

/// <summary>
/// The present Windows USB devices that expose an ADB interface (the pilot's Windows fallback, see
/// <see cref="PilotUsbTransport"/>). Uses the documented Configuration Manager calls
/// (<c>CM_Get_Device_Interface_List</c> for the ADB device interface class, present devices only); nothing is started
/// and nothing is changed. An interface of a composite function (<c>&amp;MI_nn</c>) or of a separate ADB function node (<c>&amp;ADB</c>) is resolved to its parent device.
/// Any failure gives null or leaves the entry out: the caller then rejects the device.
/// </summary>
internal static class WindowsAdbInterfaces
{
    /// <summary>GUID_DEVINTERFACE_ADB, the interface class Android's USB drivers register for the adb function.</summary>
    private static readonly Guid AdbInterface = new("F72FE0D4-CBCB-407D-8814-9ED673D0DD6B");
    private const uint CR_SUCCESS = 0;

    internal static IReadOnlyList<UsbAdbDevice>? Present()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            var guid = AdbInterface;
            for (var attempt = 0; attempt < 3; attempt++) // the list may change between the size and the read
            {
                if (CM_Get_Device_Interface_List_SizeW(out var chars, ref guid, null, 0) != CR_SUCCESS) return null;
                var buffer = new char[Math.Max(chars, 2)];
                var result = CM_Get_Device_Interface_ListW(ref guid, null, buffer, (uint)buffer.Length, 0);
                if (result == 0x1A /* CR_BUFFER_SMALL */) continue;
                if (result != CR_SUCCESS) return null;
                var devices = new List<UsbAdbDevice>();
                foreach (var link in new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries))
                    if (InstanceIdOf(link) is { } id && PilotUsbTransport.ParseUsbInstanceId(IsChild(id) ? ParentOf(id) : id) is { } device)
                        devices.Add(device);
                return devices;
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException or ArgumentException) { }
        return null;
    }

    /// <summary>
    /// An interface that is a child of the USB device: a composite function (<c>USB\VID_04E8&amp;PID_6860&amp;MI_03\...</c>) or the
    /// separate ADB function node some drivers create (<c>USB\VID_04E8&amp;PID_6860&amp;ADB\...</c>, the Samsung driver). Either way the
    /// device that counts is the parent, <c>USB\VID&amp;PID\serial</c>, and it must still parse as exactly that.
    /// </summary>
    internal static bool IsChild(string instanceId)
    {
        if (instanceId.Contains("&MI_", StringComparison.OrdinalIgnoreCase)) return true;
        var parts = instanceId.Split('\\');
        return parts.Length == 3 && parts[0].Equals("USB", StringComparison.OrdinalIgnoreCase) && parts[1].EndsWith("&ADB", StringComparison.OrdinalIgnoreCase);
    }

    private static string? InstanceIdOf(string interfaceLink)
    {
        // DEVPKEY_Device_InstanceId {78c34fc8-104a-4aca-9ea4-524d52996e57}, 256
        var key = new DevPropKey { Fmtid = new Guid("78C34FC8-104A-4ACA-9EA4-524D52996E57"), Pid = 256 };
        uint size = 0;
        CM_Get_Device_Interface_PropertyW(interfaceLink, ref key, out _, null, ref size, 0); // CR_BUFFER_SMALL: sets the size
        if (size is 0 or > 4096) return null;
        var bytes = new byte[size];
        return CM_Get_Device_Interface_PropertyW(interfaceLink, ref key, out _, bytes, ref size, 0) == CR_SUCCESS
            ? System.Text.Encoding.Unicode.GetString(bytes).TrimEnd('\0') : null;
    }

    private static string? ParentOf(string instanceId)
    {
        if (CM_Locate_DevNodeW(out var node, instanceId, 0) != CR_SUCCESS || CM_Get_Parent(out var parent, node, 0) != CR_SUCCESS) return null;
        var text = new char[512];
        return CM_Get_Device_IDW(parent, text, (uint)text.Length, 0) == CR_SUCCESS ? new string(text).TrimEnd('\0') : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevPropKey { public Guid Fmtid; public uint Pid; }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_List_SizeW(out uint length, ref Guid interfaceClass, string? deviceId, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_ListW(ref Guid interfaceClass, string? deviceId, [Out] char[] buffer, uint length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_PropertyW(string deviceInterface, ref DevPropKey key, out uint propertyType, [Out] byte[]? buffer, ref uint size, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_Parent(out uint parent, uint devInst, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_IDW(uint devInst, [Out] char[] buffer, uint length, uint flags);
}
