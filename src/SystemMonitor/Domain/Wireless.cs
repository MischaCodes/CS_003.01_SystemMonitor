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
/// <param name="FrequencyMhz">Mittenfrequenz in MHz.</param>
/// <param name="BeaconMs">Abstand der Kennungssignale des Zugangspunkts in Millisekunden (meist 100).</param>
/// <param name="Uptime">Laufzeit des Zugangspunkts seit seinem letzten Start laut dessen Zeitzähler; null, wenn unbekannt.</param>
/// <param name="Extra">Weitere Angaben aus den Kennungsdaten des Zugangspunkts (Breite, Auslastung, Verfahren ...); null, wenn nicht lesbar.</param>
public sealed record WifiNetwork(
    string Ssid, string Bssid, int Channel, string Band, int SignalDbm, int SignalPercent, string Standard, string Security,
    int FrequencyMhz = 0, int BeaconMs = 0, TimeSpan? Uptime = null, WifiExtras? Extra = null);

/// <summary>Ein Bluetooth-Gerät, gekoppelt oder in der Umgebung gefunden.</summary>
/// <param name="Address">Bluetooth-Adresse, z. B. „AA:BB:CC:DD:EE:FF“; sie bleibt für das Gerät gleich.</param>
/// <param name="Name">Name laut Gerät; leer, wenn es keinen sendet.</param>
/// <param name="Paired">Mit diesem PC gekoppelt.</param>
/// <param name="Connected">Gerade verbunden.</param>
/// <param name="Kind">„Klassisch“ oder „Low Energy“.</param>
/// <param name="SignalDbm">Empfangsstärke in dBm beim Suchen; null, wenn Windows keine meldet.</param>
/// <param name="DeviceClass">Geräteklasse, z. B. „Audio/Video“ oder „Peripherie (Maus, Tastatur)“; leer, wenn unbekannt.</param>
/// <param name="Maker">Hersteller, falls das Gerät ihn meldet.</param>
/// <param name="Model">Modellname, falls das Gerät ihn meldet.</param>
/// <param name="CanPair">Ob sich das Gerät koppeln lässt; null, wenn unbekannt.</param>
/// <param name="Connectable">Ob ein Low-Energy-Gerät gerade Verbindungen annimmt; null, wenn unbekannt.</param>
/// <param name="Advert">Was das Gerät beim Suchen gesendet hat (nur Low Energy); null, wenn nichts empfangen wurde.</param>
/// <param name="BatteryPercent">Akkustand in Prozent, wenn das gekoppelte Gerät ihn meldet; sonst null.</param>
public sealed record BluetoothDevice(
    string Address, string Name, bool Paired, bool Connected, string Kind, int? SignalDbm,
    string DeviceClass = "", string Maker = "", string Model = "", bool? CanPair = null, bool? Connectable = null,
    BluetoothAdvert? Advert = null, int? BatteryPercent = null);

/// <summary>Was ein Low-Energy-Gerät bei der Suche per Funk ausgesendet hat.</summary>
/// <param name="AddressType">„Öffentlich“ (feste Adresse) oder „Zufällig“ (kann wechseln); leer, wenn unbekannt.</param>
/// <param name="TxPowerDbm">Vom Gerät angegebene Sendeleistung in dBm; null, wenn nicht angegeben.</param>
/// <param name="Packets">Anzahl der empfangenen Sendepakete während der Suche (mehr = sendet häufiger oder ist näher).</param>
/// <param name="RssiMin">Schwächstes empfangenes Signal in dBm.</param>
/// <param name="RssiMax">Stärkstes empfangenes Signal in dBm.</param>
/// <param name="CompanyId">Hersteller-Kennung laut Bluetooth SIG; null, wenn keine gesendet wurde.</param>
/// <param name="Maker">Name des Herstellers zur Kennung; leer, wenn die Kennung nicht in der Liste steht.</param>
/// <param name="Services">Angebotene Dienste (z. B. „Akku“, „Eingabegerät (HID)“).</param>
/// <param name="AdvertType">Sendeart, z. B. „verbindbar“ oder „nicht verbindbar (Beacon)“.</param>
/// <param name="LocalName">Name aus dem Sendepaket; leer, wenn keiner gesendet wurde.</param>
/// <param name="Beacon">„iBeacon“ oder „Eddystone“, wenn das Gerät als Bake sendet.</param>
/// <param name="ManufacturerData">Herstellerdaten als Hexfolge (gekürzt); leer, wenn keine gesendet wurden.</param>
public sealed record BluetoothAdvert(
    string AddressType, int? TxPowerDbm, int Packets, int RssiMin, int RssiMax, int? CompanyId, string Maker,
    IReadOnlyList<string> Services, string AdvertType, string LocalName, string Beacon, string ManufacturerData);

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

    /// <summary>Beurteilung der WLAN-Empfangsstärke in Worten.</summary>
    /// <param name="dbm">Empfangsstärke in dBm.</param>
    public static string SignalQuality(int dbm) => dbm switch
    {
        >= -50 => "ausgezeichnet",
        >= -60 => "sehr gut",
        >= -70 => "gut",
        >= -80 => "schwach",
        _ => "sehr schwach (Verbindung unzuverlässig)"
    };

    /// <summary>
    /// Zählt die anderen Zugangspunkte, die denselben Kanal belegen, und – nur im 2,4-GHz-Band, wo sich Kanäle
    /// überlappen – die auf Nachbarkanälen (bis vier Kanäle Abstand, bei 20 MHz Breite).
    /// </summary>
    /// <param name="network">Der betrachtete Zugangspunkt.</param>
    /// <param name="all">Alle gefundenen Zugangspunkte.</param>
    /// <returns>Anzahl auf demselben Kanal und Anzahl auf überlappenden Nachbarkanälen.</returns>
    public static (int SameChannel, int Overlapping) ChannelLoad(WifiNetwork network, IEnumerable<WifiNetwork> all)
    {
        var others = all.Where(o => o.Bssid != network.Bssid && o.Band == network.Band).ToList();
        var same = others.Count(o => o.Channel == network.Channel);
        var overlap = network.Band == "2,4 GHz"
            ? others.Count(o => o.Channel != network.Channel && Math.Abs(o.Channel - network.Channel) <= 4)
            : 0;
        return (same, overlap);
    }

    /// <summary>Grobe Entfernungsschätzung aus der Bluetooth-Signalstärke (hängt stark von Wänden und Gerät ab).</summary>
    /// <param name="dbm">Empfangsstärke in dBm.</param>
    public static string DistanceHint(int dbm) => dbm switch
    {
        >= -50 => "sehr nah (etwa unter 1 m)",
        >= -65 => "nah (etwa 1–3 m)",
        >= -80 => "mittel (etwa 3–10 m)",
        _ => "weit weg oder durch Wände gedämpft"
    };

    /// <summary>Hauptklasse eines Bluetooth-Geräts (Teil des „Class of Device“-Codes) als deutscher Text.</summary>
    /// <param name="majorClass">Hauptklasse laut Bluetooth-Spezifikation (0–31).</param>
    public static string BluetoothClass(int majorClass) => majorClass switch
    {
        1 => "Computer",
        2 => "Telefon",
        3 => "Netzwerkzugang",
        4 => "Audio/Video (Kopfhörer, Lautsprecher, Freisprecheinrichtung)",
        5 => "Peripherie (Maus, Tastatur, Controller)",
        6 => "Bild (Drucker, Scanner, Kamera)",
        7 => "Wearable (Uhr, Tracker)",
        8 => "Spielzeug",
        9 => "Gesundheit (Messgerät)",
        _ => ""
    };

    /// <summary>Laufzeit als kurzer Text, z. B. „3 Tage 4 Std.“, „5 Std. 12 Min.“ oder „7 Min.“.</summary>
    /// <param name="span">Die Dauer.</param>
    public static string Duration(TimeSpan span) => span switch
    {
        { TotalDays: >= 1 } => $"{(int)span.TotalDays} Tage {span.Hours} Std.",
        { TotalHours: >= 1 } => $"{(int)span.TotalHours} Std. {span.Minutes} Min.",
        _ => $"{Math.Max(0, (int)span.TotalMinutes)} Min."
    };

    /// <summary>Hardware-Adresse als Text „AA:BB:CC:DD:EE:FF“.</summary>
    /// <param name="bytes">Die Adresse als Bytefolge (6 Bytes).</param>
    public static string Address(IEnumerable<byte> bytes) => string.Join(':', bytes.Select(b => b.ToString("X2")));

    /// <summary>Schlüssel eines Geräts für die Sichtungs-Historie: Art und Adresse (dieselbe Adresse kann klassisch und Low Energy vorkommen).</summary>
    /// <param name="device">Das Gerät.</param>
    public static string BluetoothKey(BluetoothDevice device) => $"{device.Kind}|{device.Address}";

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
