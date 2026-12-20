using System.Runtime.InteropServices;
using System.Text;
using SystemMonitor.Domain;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Sucht per Funk nach WLAN-Netzen in der Umgebung (wlanapi.dll): löst einen neuen Suchlauf aus und liest dann
/// alle gehörten Zugangspunkte samt Kanal, Signalstärke, Standard und Verschlüsselung.
/// </summary>
public sealed class WlanScanner : IDisposable
{
    /// <summary>Beschreibung eines WLAN-Adapters in der Adapterliste (Aufbau wie in wlanapi.h).</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct InterfaceInfo
    {
        public Guid Guid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        public int State;
    }

    [DllImport("wlanapi.dll")]
    private static extern uint WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr handle);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanScan(IntPtr handle, ref Guid interfaceGuid, IntPtr ssid, IntPtr information, IntPtr reserved);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanGetNetworkBssList(IntPtr handle, ref Guid interfaceGuid, IntPtr ssid, int bssType,
        bool securityEnabled, IntPtr reserved, out IntPtr list);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanGetAvailableNetworkList(IntPtr handle, ref Guid interfaceGuid, uint flags, IntPtr reserved, out IntPtr list);

    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(IntPtr memory);

    // Aufbau von WLAN_BSS_ENTRY (64-Bit, Größe 360 Byte): Versatz der benötigten Felder.
    private const int BssEntrySize = 360;
    private const int BssOffsetBssid = 40;
    private const int BssOffsetPhyType = 52;
    private const int BssOffsetRssi = 56;
    private const int BssOffsetQuality = 60;
    private const int BssOffsetBeacon = 66;
    private const int BssOffsetTimestamp = 72;
    private const int BssOffsetFrequency = 92;
    private const int BssOffsetIeOffset = 352;
    private const int BssOffsetIeSize = 356;

    // Aufbau von WLAN_AVAILABLE_NETWORK (Größe 628 Byte): Profilname (512) vor der SSID.
    private const int NetEntrySize = 628;
    private const int NetOffsetSsid = 512;
    private const int NetOffsetSecurityEnabled = 608;
    private const int NetOffsetAuthAlgorithm = 612;

    /// <summary>Wie lange der Funkscan dauert, bis die Ergebnisse vollständig sind (Windows braucht etwa 3–4 Sekunden).</summary>
    private static readonly TimeSpan ScanWait = TimeSpan.FromSeconds(4);

    private IntPtr _handle;

    /// <summary>Öffnet die WLAN-API; ohne WLAN-Dienst bleibt der Scanner leer.</summary>
    public WlanScanner()
    {
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out _handle) != 0)
        {
            _handle = IntPtr.Zero;
        }
    }

    /// <summary>
    /// Löst auf allen WLAN-Adaptern einen Suchlauf aus, wartet kurz und liefert alle gehörten Zugangspunkte,
    /// stärkste zuerst. Ohne WLAN-Adapter ist die Liste leer.
    /// </summary>
    public async Task<List<WifiNetwork>> ScanAsync(CancellationToken token = default)
    {
        var networks = new List<WifiNetwork>();
        if (_handle == IntPtr.Zero)
        {
            return networks;
        }

        var interfaces = ListInterfaces();
        foreach (var guid in interfaces)
        {
            var g = guid;
            WlanScan(_handle, ref g, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }
        if (interfaces.Count > 0)
        {
            await Task.Delay(ScanWait, token);
        }
        foreach (var guid in interfaces)
        {
            networks.AddRange(ReadNetworks(guid));
        }
        return networks.OrderByDescending(n => n.SignalDbm).ToList();
    }

    /// <summary>Alle WLAN-Adapter des PCs.</summary>
    private List<Guid> ListInterfaces()
    {
        var result = new List<Guid>();
        if (WlanEnumInterfaces(_handle, IntPtr.Zero, out var list) != 0)
        {
            return result;
        }
        try
        {
            // Aufbau: Anzahl (4 Byte), Index (4 Byte), danach die Adapter nacheinander.
            var count = Marshal.ReadInt32(list);
            var size = Marshal.SizeOf<InterfaceInfo>();
            for (var i = 0; i < count; i++)
            {
                result.Add(Marshal.PtrToStructure<InterfaceInfo>(list + 8 + i * size).Guid);
            }
        }
        finally
        {
            WlanFreeMemory(list);
        }
        return result;
    }

    /// <summary>Liest die Zugangspunkte eines Adapters und ergänzt je Netzwerkname die Verschlüsselung.</summary>
    private List<WifiNetwork> ReadNetworks(Guid interfaceGuid)
    {
        var result = new List<WifiNetwork>();
        var security = ReadSecurity(interfaceGuid);
        // BSS-Typ 3 = alle (Infrastruktur und Ad-hoc).
        if (WlanGetNetworkBssList(_handle, ref interfaceGuid, IntPtr.Zero, 3, false, IntPtr.Zero, out var list) != 0)
        {
            return result;
        }
        try
        {
            // Kopf: Gesamtgröße (4 Byte), Anzahl (4 Byte); danach die Einträge.
            var count = Marshal.ReadInt32(list, 4);
            for (var i = 0; i < count; i++)
            {
                var entry = list + 8 + i * BssEntrySize;
                var ssid = ReadSsid(entry);
                var bssid = new byte[6];
                Marshal.Copy(entry + BssOffsetBssid, bssid, 0, 6);
                var frequency = (uint)Marshal.ReadInt32(entry, BssOffsetFrequency);
                var rssi = Marshal.ReadInt32(entry, BssOffsetRssi);
                result.Add(new WifiNetwork(
                    ssid,
                    Wireless.Address(bssid),
                    Wireless.Channel(frequency),
                    Wireless.Band(frequency),
                    rssi,
                    Marshal.ReadInt32(entry, BssOffsetQuality),
                    Wireless.Standard(Marshal.ReadInt32(entry, BssOffsetPhyType)),
                    security.GetValueOrDefault(ssid, "unbekannt"),
                    (int)(frequency / 1000),
                    (ushort)Marshal.ReadInt16(entry, BssOffsetBeacon),
                    Uptime(Marshal.ReadInt64(entry, BssOffsetTimestamp)),
                    ReadExtras(entry)));
            }
        }
        finally
        {
            WlanFreeMemory(list);
        }
        return result;
    }

    /// <summary>Liest den Block der Kennungsdaten (Information Elements), der hinter dem Eintrag steht, und wertet ihn aus.</summary>
    private static WifiExtras? ReadExtras(IntPtr entry)
    {
        var offset = Marshal.ReadInt32(entry, BssOffsetIeOffset);
        var size = Marshal.ReadInt32(entry, BssOffsetIeSize);
        if (offset <= 0 || size <= 0 || size > 8192)
        {
            return null;
        }
        var bytes = new byte[size];
        Marshal.Copy(entry + offset, bytes, 0, size);
        return WifiInfoElements.Parse(bytes);
    }

    /// <summary>Laufzeit aus dem Zeitzähler des Zugangspunkts (Mikrosekunden); null, wenn er nichts Brauchbares meldet.</summary>
    private static TimeSpan? Uptime(long microseconds) =>
        microseconds > 0 && microseconds < TimeSpan.MaxValue.Ticks / 10 ? TimeSpan.FromTicks(microseconds * 10) : null;

    /// <summary>Verschlüsselung je Netzwerkname laut Windows-Liste der sichtbaren Netze.</summary>
    private Dictionary<string, string> ReadSecurity(Guid interfaceGuid)
    {
        var result = new Dictionary<string, string>();
        if (WlanGetAvailableNetworkList(_handle, ref interfaceGuid, 0, IntPtr.Zero, out var list) != 0)
        {
            return result;
        }
        try
        {
            // Kopf: Anzahl (4 Byte), Index (4 Byte); danach die Einträge.
            var count = Marshal.ReadInt32(list);
            for (var i = 0; i < count; i++)
            {
                var entry = list + 8 + i * NetEntrySize;
                var ssid = ReadSsid(entry + NetOffsetSsid);
                result.TryAdd(ssid, Wireless.Security(
                    Marshal.ReadInt32(entry, NetOffsetAuthAlgorithm),
                    Marshal.ReadInt32(entry, NetOffsetSecurityEnabled) != 0));
            }
        }
        finally
        {
            WlanFreeMemory(list);
        }
        return result;
    }

    /// <summary>Liest eine SSID (Länge, dann 32 Bytes) ab der angegebenen Stelle.</summary>
    private static string ReadSsid(IntPtr at)
    {
        var length = Math.Min(Marshal.ReadInt32(at), 32);
        var bytes = new byte[length];
        Marshal.Copy(at + 4, bytes, 0, length);
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>Schließt die WLAN-API.</summary>
    public void Dispose()
    {
        if (_handle != IntPtr.Zero)
        {
            WlanCloseHandle(_handle, IntPtr.Zero);
            _handle = IntPtr.Zero;
        }
    }
}
