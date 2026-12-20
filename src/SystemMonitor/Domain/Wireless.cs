namespace SystemMonitor.Domain;

/// <summary>Ein per Funk erreichbares WLAN-Netz (genauer: ein Zugangspunkt, erkannt an seiner BSSID).</summary>
/// <param name="Ssid">Netzwerkname; leer bei versteckten Netzen.</param>
/// <param name="Bssid">Hardware-Adresse des Zugangspunkts, z. B. „AA:BB:CC:DD:EE:FF“.</param>
/// <param name="Channel">Funkkanal (Mittenfrequenz als Kanalnummer).</param>
/// <param name="Band">Frequenzband: „2,4 GHz“, „5 GHz“ oder „6 GHz“.</param>
/// <param name="SignalDbm">Empfangsstärke in dBm (näher an 0 = stärker, z. B. -45 sehr gut, -80 schwach).</param>
/// <param name="SignalPercent">Signalqualität laut Windows, 0–100.</param>
/// <param name="Standard">WLAN-Standard, z. B. „802.11ax (WLAN 6)“.</param>
/// <param name="Security">Verschlüsselung, z. B. „WPA2-Personal“ oder „Offen“.</param>
public sealed record WifiNetwork(
    string Ssid, string Bssid, int Channel, string Band, int SignalDbm, int SignalPercent, string Standard, string Security);

/// <summary>Ein Bluetooth-Gerät, gekoppelt oder in der Umgebung gefunden.</summary>
/// <param name="Address">Bluetooth-Adresse, z. B. „AA:BB:CC:DD:EE:FF“; sie bleibt für das Gerät gleich.</param>
/// <param name="Name">Name laut Gerät; leer, wenn es keinen sendet.</param>
/// <param name="Paired">Mit diesem PC gekoppelt.</param>
/// <param name="Connected">Gerade verbunden.</param>
/// <param name="Kind">„Klassisch“ oder „Low Energy“.</param>
/// <param name="SignalDbm">Empfangsstärke in dBm beim Suchen; null, wenn Windows keine meldet.</param>
public sealed record BluetoothDevice(string Address, string Name, bool Paired, bool Connected, string Kind, int? SignalDbm);

/// <summary>Stand von Bluetooth: Funkmodul und gekoppelte Geräte.</summary>
/// <param name="Radio">Zustand des Funkmoduls, z. B. „Ein“, „Aus“ oder „nicht vorhanden“.</param>
/// <param name="Devices">Die mit diesem PC gekoppelten Geräte.</param>
public sealed record BluetoothSnapshot(string Radio, IReadOnlyList<BluetoothDevice> Devices);

/// <summary>Umrechnungen für Funkdaten (WLAN-Kanäle, Standards, Verschlüsselung, Adressen) – ohne Zugriff auf Windows, daher testbar.</summary>
public static class Wireless
{
    /// <summary>Funkkanal aus der Mittenfrequenz; 0, wenn die Frequenz in keinem WLAN-Band liegt.</summary>
    /// <param name="frequencyKhz">Mittenfrequenz in kHz, wie Windows sie meldet (z. B. 2437000).</param>
    public static int Channel(long frequencyKhz)
    {
        var mhz = (int)(frequencyKhz / 1000);
        return mhz switch
        {
            2484 => 14,
            >= 2412 and <= 2472 => (mhz - 2407) / 5,
            >= 5160 and <= 5885 => (mhz - 5000) / 5,
            >= 5955 and <= 7115 => (mhz - 5950) / 5,
            _ => 0
        };
    }

    /// <summary>Frequenzband aus der Mittenfrequenz.</summary>
    /// <param name="frequencyKhz">Mittenfrequenz in kHz.</param>
    public static string Band(long frequencyKhz) => (frequencyKhz / 1000) switch
    {
        >= 2400 and < 2500 => "2,4 GHz",
        >= 5000 and < 5925 => "5 GHz",
        >= 5925 and < 7200 => "6 GHz",
        _ => "?"
    };

    /// <summary>WLAN-Standard aus dem PHY-Typ von Windows (DOT11_PHY_TYPE).</summary>
    /// <param name="phyType">PHY-Typ-Code.</param>
    public static string Standard(int phyType) => phyType switch
    {
        4 => "802.11a",
        5 => "802.11b",
        6 => "802.11g",
        7 => "802.11n (WLAN 4)",
        8 => "802.11ac (WLAN 5)",
        10 => "802.11ax (WLAN 6)",
        11 => "802.11be (WLAN 7)",
        _ => "unbekannt"
    };

    /// <summary>Verschlüsselung aus dem Authentifizierungs-Code von Windows (DOT11_AUTH_ALGORITHM).</summary>
    /// <param name="authAlgorithm">Code des Verfahrens.</param>
    /// <param name="securityEnabled">Ob das Netz überhaupt Sicherheit verlangt.</param>
    public static string Security(int authAlgorithm, bool securityEnabled)
    {
        if (!securityEnabled && authAlgorithm <= 1)
        {
            return "Offen";
        }
        return authAlgorithm switch
        {
            1 => "WEP",
            2 => "WEP (Shared Key)",
            3 => "WPA-Enterprise",
            4 => "WPA-Personal",
            6 => "WPA2-Enterprise",
            7 => "WPA2-Personal",
            8 or 11 => "WPA3-Enterprise",
            9 => "WPA3-Personal",
            10 => "Offen (verschlüsselt, OWE)",
            _ => "unbekannt"
        };
    }

    /// <summary>Hardware-Adresse als Text „AA:BB:CC:DD:EE:FF“.</summary>
    /// <param name="bytes">Die Adresse als Bytefolge (6 Bytes).</param>
    public static string Address(IEnumerable<byte> bytes) => string.Join(':', bytes.Select(b => b.ToString("X2")));

    /// <summary>Bluetooth-Adresse (48 Bit als Zahl) als Text „AA:BB:CC:DD:EE:FF“.</summary>
    /// <param name="address">Adresse wie Windows sie liefert.</param>
    public static string BluetoothAddress(ulong address) =>
        Address(Enumerable.Range(0, 6).Select(i => (byte)(address >> (8 * (5 - i)))));

    /// <summary>
    /// Wandelt „dBm“ in eine Qualität von 0–100 % (−100 dBm oder schlechter = 0, −50 dBm oder besser = 100),
    /// wie sie auch Windows für die Balkenanzeige verwendet.
    /// </summary>
    /// <param name="dbm">Empfangsstärke in dBm.</param>
    public static int PercentFromDbm(int dbm) => Math.Clamp(2 * (dbm + 100), 0, 100);
}

/// <summary>Vergleicht zwei Stände der gekoppelten Bluetooth-Geräte und beschreibt, was sich geändert hat.</summary>
public static class BluetoothChanges
{
    /// <summary>
    /// Liefert je Änderung einen Satz: „Gekoppelt“, „Entkoppelt“, „Verbunden“ oder „Getrennt“.
    /// Nicht erkannte Geräte werden mit ihrer Adresse genannt.
    /// </summary>
    /// <param name="previous">Stand beim letzten Durchlauf.</param>
    /// <param name="current">Stand jetzt.</param>
    public static List<string> Describe(IReadOnlyList<BluetoothDevice> previous, IReadOnlyList<BluetoothDevice> current)
    {
        var before = previous.ToDictionary(d => (d.Address, d.Kind));
        var after = current.ToDictionary(d => (d.Address, d.Kind));
        var texts = new List<string>();
        foreach (var d in current.Where(d => !before.ContainsKey((d.Address, d.Kind))))
        {
            texts.Add($"Gekoppelt: {Label(d)}");
        }
        foreach (var d in previous.Where(d => !after.ContainsKey((d.Address, d.Kind))))
        {
            texts.Add($"Entkoppelt: {Label(d)}");
        }
        foreach (var d in current.Where(d => before.TryGetValue((d.Address, d.Kind), out var old) && old.Connected != d.Connected))
        {
            texts.Add($"{(d.Connected ? "Verbunden" : "Getrennt")}: {Label(d)}");
        }
        return texts;
    }

    /// <summary>Name des Geräts, ersatzweise seine Adresse.</summary>
    public static string Label(BluetoothDevice d) => d.Name.Length > 0 ? d.Name : d.Address;
}
