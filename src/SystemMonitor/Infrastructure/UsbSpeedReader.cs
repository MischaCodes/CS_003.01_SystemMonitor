using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SystemMonitor.Domain;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Liest, mit welcher Geschwindigkeit ein USB-Gerät am Anschluss läuft. Dazu fragt es den Hub, an dem das Gerät steckt,
/// nach dem Zustand dieses Anschlusses (DeviceIoControl „USB_NODE_CONNECTION_INFORMATION_EX“ und die V2-Fassung).
/// Ergebnisse werden je Gerät gemerkt, denn die Geschwindigkeit ändert sich nur durch Abziehen und Anstecken.
/// </summary>
public sealed class UsbSpeedReader
{
    private static readonly Guid HubInterface = new("f18a0e88-c30c-11d0-8815-00a0c906bed8");
    private static readonly Guid AddressKeyGuid = new("a45c254e-df1c-4efd-8020-67d146a850e0");
    private const uint AddressKeyPid = 30;      // DEVPKEY_Device_Address: Nummer des Anschlusses am Hub
    private const uint TypeUInt32 = 0x07;

    private const uint IoctlNodeConnectionInfoEx = 0x220448;
    private const uint IoctlNodeConnectionInfoExV2 = 0x22045C;
    private const int CrSuccess = 0;

    private readonly Dictionary<string, UsbSpeed?> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Geschwindigkeit des Geräts; null, wenn es nicht direkt an einem Hub steckt (z. B. Teilfunktion) oder der Hub schweigt.</summary>
    /// <param name="instanceId">Geräte-ID (PNPDeviceID), z. B. „USB\VID_0781&amp;PID_5581\…“.</param>
    /// <param name="isHub">Wahr bei Hubs: Ein USB-3-Hub meldet sich zusätzlich mit seiner USB-2-Seite, dort ist ein „könnte schneller“ kein Befund.</param>
    public UsbSpeed? Read(string instanceId, bool isHub = false)
    {
        if (_cache.TryGetValue(instanceId, out var cached))
        {
            return cached;
        }
        UsbSpeed? result = null;
        try
        {
            result = ReadUncached(instanceId, isHub);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException or ArgumentException)
        {
            // Ohne die Windows-Funktionen gibt es keine Geschwindigkeit; die Liste bleibt ohne diese Spalte.
        }
        // Nur gelungene Ergebnisse merken: ein Fehlschlag (Gerät noch nicht bereit) darf beim nächsten Durchlauf erneut versucht werden.
        if (result is not null)
        {
            _cache[instanceId] = result;
        }
        return result;
    }

    /// <summary>Vergisst die Ergebnisse von Geräten, die nicht mehr angeschlossen sind.</summary>
    /// <param name="presentIds">Geräte-IDs aller derzeit vorhandenen Geräte.</param>
    public void Forget(IReadOnlySet<string> presentIds)
    {
        foreach (var id in _cache.Keys.Where(id => !presentIds.Contains(id)).ToList())
        {
            _cache.Remove(id);
        }
    }

    private static UsbSpeed? ReadUncached(string instanceId, bool isHub)
    {
        if (CM_Locate_DevNodeW(out var node, instanceId, 0) != CrSuccess
            || CM_Get_Parent(out var parent, node, 0) != CrSuccess)
        {
            return null;
        }

        var key = new DevPropKey { Fmtid = AddressKeyGuid, Pid = AddressKeyPid };
        var data = new byte[4];
        var size = 4u;
        if (CM_Get_DevNode_PropertyW(node, ref key, out var type, data, ref size, 0) != CrSuccess || type != TypeUInt32)
        {
            return null;
        }
        var port = BitConverter.ToUInt32(data, 0);

        var idBuffer = new char[512];
        if (CM_Get_Device_IDW(parent, idBuffer, (uint)idBuffer.Length, 0) != CrSuccess)
        {
            return null;
        }
        var hubId = new string(idBuffer).TrimEnd('\0');
        var path = HubPath(hubId);
        if (path is null)
        {
            return null;   // Elternknoten ist kein Hub (z. B. Verbundgerät): keine Angabe
        }

        using var handle = CreateFileW(path, 0x40000000 /* GENERIC_WRITE */, 2 /* FILE_SHARE_WRITE */, IntPtr.Zero, 3 /* OPEN_EXISTING */, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return null;
        }

        // Grundangabe: Verbindungszustand und Geschwindigkeit dieses Anschlusses.
        var info = new byte[512];
        BitConverter.GetBytes(port).CopyTo(info, 0);
        if (!DeviceIoControl(handle, IoctlNodeConnectionInfoEx, info, (uint)info.Length, info, (uint)info.Length, out _, IntPtr.Zero))
        {
            return null;
        }
        var speed = info[23];
        var status = BitConverter.ToUInt32(info, 31);   // 1 = DeviceConnected
        if (status != 1)
        {
            return null;
        }

        // Zusatzangabe (nicht jeder Hub liefert sie): was das Gerät könnte und was es tut.
        uint? flags = null;
        var v2 = new byte[16];
        BitConverter.GetBytes(port).CopyTo(v2, 0);
        BitConverter.GetBytes(16u).CopyTo(v2, 4);
        BitConverter.GetBytes(4u).CopyTo(v2, 8);   // Eingabe: „ich verstehe USB 3.0“ (Bit Usb300); ohne diese Angabe lehnt der Hub ab
        if (DeviceIoControl(handle, IoctlNodeConnectionInfoExV2, v2, 16, v2, 16, out _, IntPtr.Zero))
        {
            flags = BitConverter.ToUInt32(v2, 12);
        }
        return UsbSpeeds.Describe(speed, flags, isHub);
    }

    /// <summary>Geräte-Pfad der Hub-Schnittstelle zu einer Geräte-ID; null, wenn das Gerät keine hat.</summary>
    private static string? HubPath(string hubInstanceId)
    {
        var guid = HubInterface;
        var set = SetupDiGetClassDevsW(ref guid, hubInstanceId, IntPtr.Zero, 0x2 | 0x10 /* PRESENT | DEVICEINTERFACE */);
        if (set == new IntPtr(-1))
        {
            return null;
        }
        try
        {
            var iface = new SpDeviceInterfaceData { CbSize = (uint)Marshal.SizeOf<SpDeviceInterfaceData>() };
            if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, 0, ref iface))
            {
                return null;
            }
            SetupDiGetDeviceInterfaceDetailW(set, ref iface, IntPtr.Zero, 0, out var needed, IntPtr.Zero);
            var detail = Marshal.AllocHGlobal((int)needed);
            try
            {
                // cbSize der Detail-Struktur: 8 unter 64 Bit, 6 unter 32 Bit (feste Vorgabe der Schnittstelle).
                Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                return SetupDiGetDeviceInterfaceDetailW(set, ref iface, detail, needed, out _, IntPtr.Zero)
                    ? Marshal.PtrToStringUni(detail + 4)
                    : null;
            }
            finally
            {
                Marshal.FreeHGlobal(detail);
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevPropKey
    {
        public Guid Fmtid;
        public uint Pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDeviceInterfaceData
    {
        public uint CbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public UIntPtr Reserved;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_Parent(out uint parent, uint devInst, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_IDW(uint devInst, [Out] char[] buffer, uint length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_DevNode_PropertyW(uint devInst, ref DevPropKey key, out uint type, byte[] buffer, ref uint size, uint flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, string? enumerator, IntPtr hwnd, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid guid, uint index, ref SpDeviceInterfaceData data);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref SpDeviceInterfaceData data, IntPtr detail, uint size, out uint needed, IntPtr info);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, uint inputSize, byte[] output, uint outputSize, out uint returned, IntPtr overlapped);
}
