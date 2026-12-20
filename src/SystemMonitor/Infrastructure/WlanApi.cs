using System.Runtime.InteropServices;
using System.Text;
using SystemMonitor.Domain;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Dünne Hülle um die native Windows-WLAN-API (wlanapi.dll).
/// Sie liefert den Verbindungszustand und meldet Verbindungsabbrüche sofort per Ereignis –
/// inklusive des von Windows genannten Grundes (Reason Code).
/// </summary>
public sealed class WlanApi : IDisposable
{
    // ---- Konstanten der nativen API ------------------------------------------------------------

    /// <summary>Benachrichtigungsquelle „Auto Configuration Module“ (alle Verbindungsereignisse).</summary>
    private const uint SourceAcm = 0x00000008;

    /// <summary>Abfrage-Code „aktuelle Verbindung“ für WlanQueryInterface.</summary>
    private const int OpcodeCurrentConnection = 7;

    /// <summary>Zustand „verbunden“ der Schnittstelle.</summary>
    private const int StateConnected = 1;

    // Ausgewählte Benachrichtigungscodes der ACM-Quelle.
    private const uint NotifConnectionStart = 9;
    private const uint NotifConnectionComplete = 10;
    private const uint NotifConnectionAttemptFail = 11;
    private const uint NotifDisconnecting = 20;
    private const uint NotifDisconnected = 21;

    // ---- Native Strukturen ---------------------------------------------------------------------

    /// <summary>Benachrichtigung, die Windows an unsere Rückruffunktion übergibt.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NotificationData
    {
        public uint Source;
        public uint Code;
        public Guid InterfaceGuid;
        public uint DataSize;
        public IntPtr Data;
    }

    /// <summary>Netzwerkname (SSID) als Länge plus 32 Bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Dot11Ssid
    {
        public uint Length;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Bytes;
    }

    /// <summary>Angaben zur aktuellen Funkverbindung (Netzwerk, Signal, Raten).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct AssociationAttributes
    {
        public Dot11Ssid Ssid;
        public int BssType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public byte[] Bssid;
        public int PhyType;
        public uint PhyIndex;
        public uint SignalQuality;
        public uint RxRate;   // in kbit/s
        public uint TxRate;   // in kbit/s
    }

    /// <summary>Ergebnis der Abfrage „aktuelle Verbindung“ (Sicherheitsangaben werden nicht gebraucht).</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ConnectionAttributes
    {
        public int State;
        public int Mode;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string ProfileName;
        public AssociationAttributes Association;
    }

    /// <summary>Beschreibung eines WLAN-Adapters in der Adapterliste.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct InterfaceInfo
    {
        public Guid Guid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        public int State;
    }

    // ---- Native Funktionen ---------------------------------------------------------------------

    /// <summary>Rückruffunktion, die Windows bei WLAN-Ereignissen aufruft.</summary>
    private delegate void NotificationCallback(ref NotificationData data, IntPtr context);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr handle);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanQueryInterface(IntPtr handle, ref Guid interfaceGuid, int opcode, IntPtr reserved,
        out uint dataSize, out IntPtr data, IntPtr opcodeValueType);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanRegisterNotification(IntPtr handle, uint source, bool ignoreDuplicate,
        NotificationCallback? callback, IntPtr context, IntPtr reserved, IntPtr previousSource);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanReasonCodeToString(uint reasonCode, int bufferSize, StringBuilder buffer, IntPtr reserved);

    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(IntPtr memory);

    // ---- Zustand -------------------------------------------------------------------------------

    private IntPtr _handle;

    /// <summary>
    /// Hält die Rückruffunktion fest, damit der Garbage Collector sie nicht einsammelt,
    /// solange Windows sie noch aufrufen kann (sonst Absturz).
    /// </summary>
    private readonly NotificationCallback _callback;

    /// <summary>
    /// Wird ausgelöst, wenn sich die WLAN-Verbindung ändert (Text beschreibt das Ereignis).
    /// Achtung: Der Aufruf kommt aus einem Windows-Hintergrundthread, nicht aus dem Oberflächen-Thread.
    /// </summary>
    public event Action<string>? ConnectionEvent;

    /// <summary>Öffnet die WLAN-API und registriert sich für Verbindungsereignisse.</summary>
    public WlanApi()
    {
        _callback = OnNotification;
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out _handle) != 0)
        {
            _handle = IntPtr.Zero;   // Kein WLAN-Dienst vorhanden (z. B. Desktop ohne WLAN).
            return;
        }
        WlanRegisterNotification(_handle, SourceAcm, false, _callback, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Liefert den Zustand aller WLAN-Adapter (meist genau einer).</summary>
    public List<WlanState> Query()
    {
        var states = new List<WlanState>();
        if (_handle == IntPtr.Zero || WlanEnumInterfaces(_handle, IntPtr.Zero, out var list) != 0)
        {
            return states;
        }

        try
        {
            // Aufbau der Liste: Anzahl (4 Byte), Index (4 Byte), danach die Adapter nacheinander.
            var count = Marshal.ReadInt32(list);
            var itemSize = Marshal.SizeOf<InterfaceInfo>();
            for (var i = 0; i < count; i++)
            {
                var info = Marshal.PtrToStructure<InterfaceInfo>(list + 8 + i * itemSize);
                states.Add(QueryConnection(info));
            }
        }
        finally
        {
            WlanFreeMemory(list);
        }
        return states;
    }

    /// <summary>Fragt für einen Adapter die aktuelle Verbindung ab (oder meldet „getrennt“).</summary>
    private WlanState QueryConnection(InterfaceInfo info)
    {
        var guid = info.Guid;
        var disconnected = new WlanState(info.Description, false, "", 0, 0, 0);
        if (info.State != StateConnected ||
            WlanQueryInterface(_handle, ref guid, OpcodeCurrentConnection, IntPtr.Zero, out _, out var data, IntPtr.Zero) != 0)
        {
            return disconnected;
        }

        try
        {
            var attrs = Marshal.PtrToStructure<ConnectionAttributes>(data);
            var ssid = Encoding.UTF8.GetString(attrs.Association.Ssid.Bytes, 0, (int)attrs.Association.Ssid.Length);
            return new WlanState(info.Description, true, ssid,
                (int)attrs.Association.SignalQuality,
                (int)(attrs.Association.RxRate / 1000),
                (int)(attrs.Association.TxRate / 1000),
                Wireless.Address(attrs.Association.Bssid));
        }
        finally
        {
            WlanFreeMemory(data);
        }
    }

    /// <summary>Rückruf von Windows: übersetzt Benachrichtigungen in lesbare Texte.</summary>
    private void OnNotification(ref NotificationData data, IntPtr context)
    {
        if (data.Source != SourceAcm)
        {
            return;
        }

        var text = data.Code switch
        {
            NotifConnectionStart => "Verbindungsaufbau gestartet",
            NotifConnectionComplete => "Verbunden",
            NotifConnectionAttemptFail => "Verbindungsaufbau fehlgeschlagen",
            NotifDisconnecting => "Trennung beginnt",
            NotifDisconnected => "Getrennt",
            _ => null   // Alle anderen Codes (Scans, Profiländerungen ...) sind für die Ausfallsuche uninteressant.
        };
        if (text is null)
        {
            return;
        }

        // Bei Aufbau/Trennung hängt Windows Name und Grund an: Struktur ab Byte 0 =
        // Modus(4) + Profilname(512) + SSID(36) + BSS-Typ(4) + Sicherheit(4) + Grundcode(4).
        if (data.Data != IntPtr.Zero && data.DataSize >= 564 &&
            (data.Code == NotifDisconnected || data.Code == NotifConnectionAttemptFail || data.Code == NotifConnectionComplete))
        {
            var profile = Marshal.PtrToStringUni(data.Data + 4, 256)?.Split('\0')[0] ?? "";
            var reason = (uint)Marshal.ReadInt32(data.Data + 560);
            text += $" (Netzwerk „{profile}“, Grund: {ReasonText(reason)})";
        }
        ConnectionEvent?.Invoke(text);
    }

    /// <summary>Übersetzt den Grundcode von Windows in Klartext (0 bedeutet „kein Fehler“).</summary>
    private static string ReasonText(uint code)
    {
        if (code == 0)
        {
            return "kein Fehler / vom Benutzer";
        }
        var buffer = new StringBuilder(512);
        return WlanReasonCodeToString(code, buffer.Capacity, buffer, IntPtr.Zero) == 0
            ? $"{buffer} [{code}]"
            : $"Code {code}";
    }

    /// <summary>Meldet die Rückruffunktion ab und schließt die WLAN-API.</summary>
    public void Dispose()
    {
        if (_handle == IntPtr.Zero)
        {
            return;
        }
        WlanRegisterNotification(_handle, 0, false, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        WlanCloseHandle(_handle, IntPtr.Zero);
        _handle = IntPtr.Zero;
    }
}
