using System.Runtime.InteropServices;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Liest den Akkustand gekoppelter Bluetooth-Geräte (Kopfhörer, Mäuse, Tastaturen), den Windows beim Geräteknoten
/// als Eigenschaft „Akku in Prozent“ ablegt. Nicht jedes Gerät meldet ihn; dann kommt null.
/// </summary>
internal static class BluetoothBattery
{
    /// <summary>
    /// Eigenschaften mit dem Akkustand (jeweils Nummer 2): DEVPKEY_Bluetooth_Battery {…BBAA} bei Mäusen, Tastaturen und
    /// BLE-Geräten, und {…BBE5} am Knoten „Hands-Free AG“ (HFP) bei klassischen Headsets (am G2 geprüft).
    /// </summary>
    private static readonly Guid[] BatteryKeyGuids =
    [
        new("104EA319-6EE2-4701-BD47-8DDBF425BBAA"),
        new("104EA319-6EE2-4701-BD47-8DDBF425BBE5"),
    ];
    private const uint BatteryKeyPid = 2;

    private const uint FilterEnumerator = 0x1;
    private const uint FilterPresent = 0x100;
    private const int CrSuccess = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct DevPropKey
    {
        public Guid Fmtid;
        public uint Pid;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_List_SizeW(out uint length, string filter, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, uint length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_DevNode_PropertyW(uint devInst, ref DevPropKey key, out uint type, byte[] buffer, ref uint size, uint flags);

    /// <summary>Akkustand in Prozent; null, wenn das Gerät keinen meldet oder nicht gefunden wird.</summary>
    /// <param name="address">Bluetooth-Adresse „AA:BB:CC:DD:EE:FF“.</param>
    public static int? Read(string address)
    {
        try
        {
            var hex = address.Replace(":", "").ToUpperInvariant();
            // Klassische Geräte liegen unter BTHENUM, Low-Energy-Geräte unter BTHLE (und ihre Dienste unter BTHLEDEVICE).
            foreach (var enumerator in new[] { "BTHENUM", "BTHLE", "BTHLEDEVICE" })
            {
                foreach (var id in InstanceIds(enumerator).Where(i => i.Contains(hex, StringComparison.OrdinalIgnoreCase)))
                {
                    if (ReadByte(id) is { } percent && percent is >= 0 and <= 100)
                    {
                        return percent;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException)
        {
            // Ohne Konfigurationsmanager gibt es keinen Akkustand.
        }
        return null;
    }

    private static List<string> InstanceIds(string enumerator)
    {
        var result = new List<string>();
        if (CM_Get_Device_ID_List_SizeW(out var length, enumerator, FilterEnumerator | FilterPresent) != CrSuccess || length < 2)
        {
            return result;
        }
        var buffer = new char[length];
        if (CM_Get_Device_ID_ListW(enumerator, buffer, length, FilterEnumerator | FilterPresent) != CrSuccess)
        {
            return result;
        }
        // Mehrfach-Zeichenkette: Einträge getrennt durch \0, Ende durch \0\0.
        result.AddRange(new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries));
        return result;
    }

    private static int? ReadByte(string instanceId)
    {
        if (CM_Locate_DevNodeW(out var node, instanceId, 0) != CrSuccess)
        {
            return null;
        }
        foreach (var guid in BatteryKeyGuids)
        {
            var key = new DevPropKey { Fmtid = guid, Pid = BatteryKeyPid };
            var data = new byte[4];
            var size = (uint)data.Length;
            // Der Wert liegt je nach Treiber als Byte oder als größere Zahl vor; der Prozentwert steht im ersten Byte (0 bis 100).
            if (CM_Get_DevNode_PropertyW(node, ref key, out _, data, ref size, 0) == CrSuccess && size >= 1)
            {
                return data[0];
            }
        }
        return null;
    }
}
