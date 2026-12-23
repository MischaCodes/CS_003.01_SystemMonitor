using System.Globalization;
using System.Windows.Data;

namespace SystemMonitor.Presentation;

/// <summary>
/// Alle Erklärtexte der Oberfläche (Tooltips) an einer Stelle: für Reiter, Spaltenüberschriften und Sensorarten.
/// Die Texte erscheinen, wenn man mit der Maus auf einem Reiter oder einer Überschrift verweilt.
/// </summary>
public static class Descriptions
{
    // ---- Reiter ----------------------------------------------------------------------------------

    /// <summary>Erklärung des festen Reiters „Netzwerk / WLAN“.</summary>
    public const string NetworkTab =
        "Zeigt oben, ob und auf welcher Ebene das Netzwerk ein Problem hat (Funk, Router/Internet, Namensauflösung) " +
        "danach der Verlauf der Antwortzeiten zu Router und Internet mit Paketverlust und alle Netzwerkadapter mit aktueller Übertragungsrate. Hilft herauszufinden, warum das WLAN ausfällt.";

    /// <summary>Erklärung des festen Reiters „USB“.</summary>
    public const string UsbTab =
        "Oben die Laufwerke an USB (Sticks, externe Platten) mit Buchstabe, Größe und freiem Platz, darunter alle angeschlossenen USB-Geräte mit ihrem Tempo am Anschluss – " +
        "auch interne wie Kamera oder Bluetooth-Modul. Hubs und Teilfunktionen sind ausgeblendet und lassen sich einblenden. " +
        "Anstecken und Abziehen wird zusätzlich im Reiter „Ereignisse“ festgehalten.";

    /// <summary>Erklärung des festen Reiters „Bluetooth“.</summary>
    public const string BluetoothTab =
        "Das Bluetooth-Funkmodul des PCs und alle mit ihm gekoppelten Geräte (Kopfhörer, Mäuse, Tastaturen ...) mit Verbindungszustand. " +
        "Koppeln, Verbinden und Trennen wird zusätzlich im Reiter „Ereignisse“ festgehalten.";

    /// <summary>Erklärung des festen Reiters „WLAN-Scanner“.</summary>
    public const string WifiScannerTab =
        "Sucht auf Knopfdruck nach WLAN-Netzen in der Umgebung und zeigt je Zugangspunkt Signalstärke, Kanal, Band, Standard und Verschlüsselung. " +
        "Ein Klick auf eine Zeile zeigt Einzelheiten (Hersteller, Kanalbreite, Auslastung, Verfahren, Roaming, Sichtbarkeit). Unten die Kanalbelegung je Band und der Signalverlauf. Funde und verschwundene Netze stehen im Reiter „Ereignisse“.";

    /// <summary>Erklärung des festen Reiters „Bluetooth-Scanner“.</summary>
    public const string BluetoothScannerTab =
        "Sucht auf Knopfdruck 10 Sekunden lang nach Bluetooth-Geräten in Reichweite, auch fremden, und zeigt Signalstärke, Art und Kopplungsstatus. " +
        "Ein Klick auf eine Zeile zeigt Einzelheiten (Hersteller, Dienste, Adressart, Sendeleistung, grobe Entfernung, Akku, wie oft gesehen). Unten links die Signalstärke je Gerät (eine Fläche pro Gerät, je höher desto näher), rechts der Signalverlauf. Gefundene Geräte mit Namen stehen im Reiter „Ereignisse“.";

    /// <summary>Erklärung des festen Reiters „Lüfter“.</summary>
    public const string FanTab =
        "Live-Drehzahl von Prozessor- und Grafiklüfter und der Schalter für Cooler Boost (alle Lüfter auf Höchstdrehzahl). " +
        "Läuft über die MSI-Schnittstelle des Laptops und braucht Administratorrechte.";

    /// <summary>Erklärung des festen Reiters „BIOS / Controller“.</summary>
    public const string BiosTab =
        "Werte direkt aus dem BIOS (Herstellertabellen) und aus dem Embedded Controller des Laptops – ohne Umweg über Windows, " +
        "dessen Schätzungen oft ungenau sind (z. B. zeigt Windows 91 % Akku, wo der Controller 91,8 % meldet).";

    /// <summary>Erklärung der Spalten im Reiter „BIOS / Controller“ (Schlüssel = Überschrift).</summary>
    public static readonly IReadOnlyDictionary<string, string> InfoColumns = new Dictionary<string, string>
    {
        ["Angabe"] = "Bezeichnung des Werts. Die Abschnitte trennen BIOS-Tabellen (ändern sich nie) und den Embedded Controller (Livewerte).",
        ["Wert"] = "Der Wert laut BIOS bzw. Controller."
    };

    /// <summary>Erklärung des festen Reiters „Ereignisse“.</summary>
    public const string EventsTab =
        "Chronik von Auffälligkeiten: WLAN getrennt, wieder verbunden oder Zugangspunkt gewechselt, Router/Internet/DNS nicht erreichbar, USB angesteckt oder abgezogen. Filter und Suche oben. " +
        "Alles wird zusätzlich in die Datei ereignisse.log im Datenordner geschrieben.";

    /// <summary>
    /// Überschrift für den Reiter eines Geräts. Meldet das Gerät keinen Namen, wird aus der Art des Geräts und seiner Kennung
    /// ein Ersatzname gebildet, damit jeder Reiter lesbar beschriftet ist.
    /// </summary>
    /// <param name="hardwareId">Geräte-Kennung der Sensor-Bibliothek, z. B. „/intelcpu/0“.</param>
    /// <param name="name">Name, den das Gerät meldet (kann leer sein).</param>
    public static string TabTitle(string hardwareId, string name)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            return name.Trim();
        }
        return $"{DeviceKind(hardwareId).Title} ({IdTail(hardwareId)})";
    }

    /// <summary>Letzter Teil der Geräte-Kennung in lesbarer Form, z. B. „hdd 6“ aus „/hdd/6“; unterscheidet gleichnamige Geräte.</summary>
    /// <param name="hardwareId">Geräte-Kennung der Sensor-Bibliothek.</param>
    public static string IdTail(string hardwareId) => hardwareId.Trim('/').Replace('/', ' ');

    /// <summary>Erklärung des Reiters eines Geräts: was es ist und was die Sensoren darin bedeuten.</summary>
    /// <param name="hardwareId">Geräte-Kennung der Sensor-Bibliothek.</param>
    /// <param name="name">Gerätename.</param>
    public static string DeviceTab(string hardwareId, string name)
    {
        var kind = DeviceKind(hardwareId);
        return $"{kind.Title}: {kind.Text}\nGeräte-Kennung: {hardwareId}";
    }

    /// <summary>
    /// Die Gruppen, in die die Geräte-Reiter einsortiert werden (oberste Reiterebene). Die Reihenfolge hier ist
    /// die Reihenfolge der Reiter im Fenster. „Memory“ fasst Arbeitsspeicher und virtuellen Speicher zusammen.
    /// </summary>
    public static readonly IReadOnlyList<(string Title, string Text)> DeviceGroups = new[]
    {
        ("Prozessor", "Alle Prozessoren (CPU). Darunter ein Reiter je Prozessor mit Temperaturen, Takt, Auslastung und Leistung."),
        ("Grafik", "Alle Grafikchips: die dedizierte NVIDIA-Grafikkarte und die in den Prozessor eingebaute Grafik, je ein Reiter."),
        ("Memory", "Arbeitsspeicher und virtueller Speicher. Darunter je ein Reiter für „Total Memory“ (der eingebaute Arbeitsspeicher) " +
            "und „Virtual Memory“ (Arbeitsspeicher plus Auslagerungsdatei)."),
        ("SSD", "Alle SSDs (NVMe und SATA, auch in USB-Gehäusen), je ein Reiter mit Name, Temperatur, Belegung und Verschleiß."),
        ("Festplatten", "Alle Datenträger, die keine SSD sind: klassische Festplatten (HDD), auch in USB-Gehäusen, und sonstige Laufwerke, " +
            "je ein Reiter mit Name, Laufwerksbuchstaben, Temperatur und Belegung."),
        ("Akku", "Der Laptop-Akku mit Ladezustand, Spannung, Lade-/Entladeleistung und Restkapazität."),
        ("Mainboard", "Messchips der Hauptplatine: Gehäuse- und Systemtemperaturen, Lüfterdrehzahlen und Versorgungsspannungen."),
        ("Weitere Geräte", "Geräte mit Sensoren, die keiner der anderen Gruppen zugeordnet werden konnten.")
    };

    /// <summary>
    /// Index der Gruppe (siehe <see cref="DeviceGroups"/>), in die ein Gerät gehört. Die Zuordnung folgt der Geräteart,
    /// die aus der Geräte-Kennung abgeleitet wird.
    /// </summary>
    /// <param name="hardwareId">Geräte-Kennung der Sensor-Bibliothek, z. B. „/ram“ oder „/nvme/0“.</param>
    /// <param name="isSolidState">Nur bei Datenträgern: ob es eine SSD ist (falsch = „Festplatten“).</param>
    public static int GroupOf(string hardwareId, bool? isSolidState = null)
    {
        var group = DeviceKind(hardwareId).Group;
        return group == DiskGroup && isSolidState == false ? DiskGroup + 1 : group;
    }

    /// <summary>Index der Gruppe „SSD“; die Gruppe „Festplatten“ folgt direkt dahinter.</summary>
    public const int DiskGroupIndex = 3;

    /// <summary>Kurzname für <see cref="DiskGroupIndex"/> innerhalb dieser Klasse.</summary>
    private const int DiskGroup = DiskGroupIndex;

    /// <summary>Ordnet eine Geräte-Kennung einer Geräteart mit Erklärung zu (nach dem ersten Teil der Kennung).</summary>
    private static (string Title, string Text, int Group) DeviceKind(string hardwareId)
    {
        var id = hardwareId.ToLowerInvariant();
        if (id.Contains("cpu"))
        {
            return ("Prozessor (CPU)", "Der Hauptprozessor. Zeigt Temperaturen der Kerne und des gesamten Chips (Package), Takt je Kern, " +
                "Auslastung und Leistungsaufnahme.", 0);
        }
        if (id.Contains("gpu"))
        {
            return ("Grafikchip (GPU)", "Eine Grafikeinheit (dedizierte NVIDIA-Karte oder in den Prozessor eingebaute Grafik). " +
                "Zeigt Temperatur, Takt, Auslastung, Grafikspeicher, Leistung und Lüfter der Karte.", 1);
        }
        if (id.StartsWith("/vram"))
        {
            return ("Virtueller Speicher", "Arbeitsspeicher plus Auslagerungsdatei auf dem Datenträger. Ist er fast voll, wird Windows langsam.", 2);
        }
        if (id.StartsWith("/ram"))
        {
            return ("Arbeitsspeicher (RAM)", "Der physisch eingebaute Arbeitsspeicher: wie viel belegt und wie viel frei ist.", 2);
        }
        if (id.Contains("nvme") || id.Contains("hdd") || id.Contains("ssd") || id.Contains("storage"))
        {
            return ("Datenträger", "Eine Festplatte oder SSD. Zeigt Temperatur, Belegung, Lese-/Schreibgeschwindigkeit und " +
                "bei SSDs den Verschleiß („Lebensdauer“).", 3);
        }
        if (id.Contains("battery"))
        {
            return ("Akku", "Der Laptop-Akku: Ladezustand, Spannung, Lade-/Entladeleistung und Restkapazität.", 5);
        }
        if (id.Contains("lpc") || id.Contains("mainboard") || id.Contains("motherboard") || id.Contains("embedded"))
        {
            return ("Mainboard", "Messchips der Hauptplatine: Gehäuse- und Systemtemperaturen, Lüfterdrehzahlen und Versorgungsspannungen.", 6);
        }
        return ("Gerät", "Ein weiteres Gerät mit Sensoren.", 7);
    }

    // ---- Spaltenüberschriften ----------------------------------------------------------------------

    /// <summary>Erklärungen der Spalten in den Sensor-Reitern (Schlüssel = Überschrift).</summary>
    public static readonly IReadOnlyDictionary<string, string> SensorColumns = new Dictionary<string, string>
    {
        ["Sensor"] = "Name des Messpunkts, wie ihn das Gerät meldet – z. B. „CPU Package“ (gesamter Prozessor) oder „Core #1“ (ein einzelner Kern).",
        ["Wert"] = "Aktueller Messwert, wird jede Sekunde aktualisiert. „–“ heißt: Der Sensor liefert gerade keinen Wert " +
            "(meist fehlen Administratorrechte oder der passende Treiber).",
        ["Min"] = "Kleinster Wert, der seit dem Programmstart gemessen wurde.",
        ["Max"] = "Größter Wert seit dem Programmstart. Zeigt Spitzen, die man beim Hinsehen verpasst hätte."
    };

    /// <summary>Erklärungen der Spalten in der Adaptertabelle.</summary>
    public static readonly IReadOnlyDictionary<string, string> AdapterColumns = new Dictionary<string, string>
    {
        ["Adapter"] = "Name des Netzwerkadapters in Windows (z. B. „WLAN“, „Ethernet“, „NordLynx“ für das VPN).",
        ["Art"] = "Art des Adapters: WLAN (Funk), LAN (Kabel), Tunnel/VPN oder virtueller Adapter (z. B. von VMware).",
        ["Status"] = "„Aktiv“: Der Adapter ist verbunden und einsatzbereit. „Getrennt“: kein Kabel, kein WLAN oder abgeschaltet.",
        ["Tempo"] = "Verbindungsgeschwindigkeit laut Treiber (Bruttorate der Verbindung zum Router, nicht die tatsächliche Internetgeschwindigkeit).",
        ["↓ Empfang"] = "Datenmenge pro Sekunde, die der Adapter gerade empfängt (Download).",
        ["↑ Senden"] = "Datenmenge pro Sekunde, die der Adapter gerade sendet (Upload).",
        ["IPv4"] = "Die IPv4-Adresse des Adapters im Netzwerk. Adressen, die mit 169.254 beginnen, bedeuten: keine Adresse vom Router erhalten."
    };

    /// <summary>Erklärungen der Spalten in der USB-Tabelle.</summary>
    public static readonly IReadOnlyDictionary<string, string> UsbColumns = new Dictionary<string, string>
    {
        ["Gerät"] = "Name des USB-Geräts laut Windows-Treiber. Anklicken zeigt unten Einzelheiten samt Treiber.",
        ["Art"] = "Geräteart laut Windows, z. B. Maus, Tastatur, Datenträger, Kamera, Audio oder USB-Hub.",
        ["Tempo"] = "Mit welcher USB-Geschwindigkeit das Gerät am Anschluss läuft (USB 2.0 = 480 Mbit/s, USB 3.0 = 5 Gbit/s). Läuft ein USB-3-Gerät nur mit USB 2.0, steht ein Hinweis in den Einzelheiten. „–“: nicht ermittelbar, z. B. bei Teilfunktionen und Hubs.",
        ["Hersteller"] = "Hersteller laut Treiber; bei Standardgeräten steht hier die Treibergruppe, z. B. „Standard-USB-Hostcontroller“.",
        ["Status"] = "„OK“: Das Gerät arbeitet. Sonst steht hier das Problem, das Windows meldet, meist fehlt der Treiber.",
        ["Geräte-ID"] = "Eindeutige Kennung des Geräts (Hersteller-, Produkt- und Seriennummer). Bleibt beim Abziehen und Anstecken gleich."
    };

    /// <summary>Erklärungen der Spalten in der USB-Laufwerksliste.</summary>
    public static readonly IReadOnlyDictionary<string, string> UsbDriveColumns = new Dictionary<string, string>
    {
        ["Laufwerk"] = "Laufwerksbuchstabe, unter dem der Datenträger im Explorer erscheint.",
        ["Name"] = "Datenträgerbezeichnung, die dem Laufwerk gegeben wurde; leer, wenn keine vergeben ist.",
        ["Datenträger"] = "Modellname des angeschlossenen Sticks oder der externen Platte laut Windows.",
        ["Dateisystem"] = "Format des Laufwerks, z. B. NTFS, exFAT oder FAT32.",
        ["Größe"] = "Gesamtgröße des Laufwerks.",
        ["Frei"] = "Noch freier Speicherplatz."
    };

    /// <summary>Erklärungen der Spalten der gekoppelten Bluetooth-Geräte.</summary>
    public static readonly IReadOnlyDictionary<string, string> BluetoothColumns = new Dictionary<string, string>
    {
        ["Gerät"] = "Name, den das Gerät sendet; ohne Namen steht „(ohne Namen)“.",
        ["Verbindung"] = "„Verbunden“: Das Gerät ist gerade mit dem PC in Verbindung. „Getrennt“: gekoppelt, aber aus, außer Reichweite oder anderweitig verbunden.",
        ["Art"] = "„Klassisch“ ist das herkömmliche Bluetooth (Kopfhörer, Lautsprecher). „Low Energy“ ist das sparsame Bluetooth (Mäuse, Tastaturen, Sensoren).",
        ["Akku"] = "Akkustand in Prozent, wenn Windows ihn für das gekoppelte Gerät kennt (nicht jedes Gerät meldet ihn). „–“: unbekannt.",
        ["Adresse"] = "Eindeutige Bluetooth-Adresse des Geräts; bleibt dauerhaft gleich."
    };

    /// <summary>Erklärungen der Spalten der WLAN-Suche.</summary>
    public static readonly IReadOnlyDictionary<string, string> WifiColumns = new Dictionary<string, string>
    {
        ["Netzwerk"] = "Name des WLAN-Netzes (SSID). „(versteckt)“: Das Netz sendet seinen Namen nicht.",
        ["Signal"] = "Empfangsstärke in dBm und als Prozentwert. Um −50 dBm ist sehr gut, ab etwa −70 dBm wird es schwach, unter −80 dBm unzuverlässig.",
        ["Kanal"] = "Funkkanal des Zugangspunkts. Viele Netze auf demselben oder benachbarten Kanal (2,4 GHz) stören sich gegenseitig.",
        ["Band"] = "Frequenzband: 2,4 GHz reicht weiter, 5 und 6 GHz sind schneller und weniger überlaufen.",
        ["Breite"] = "Kanalbreite in MHz. Breitere Kanäle sind schneller, belegen aber mehr Funkplatz und stören sich im 2,4-GHz-Band leichter. „–“: Der Zugangspunkt meldet sie nicht.",
        ["Standard"] = "WLAN-Standard des Zugangspunkts, z. B. 802.11ax (WLAN 6).",
        ["Sicherheit"] = "Verschlüsselung des Netzes. „Offen“ bedeutet: ohne Passwort, jeder kann mitlesen.",
        ["Auslastung"] = "Wie viele Geräte am Zugangspunkt angemeldet sind und wie stark der Kanal belegt ist. „–“: Der Zugangspunkt meldet das nicht (viele Router tun das nicht).",
        ["Adresse (BSSID)"] = "Hardware-Adresse des einzelnen Zugangspunkts. Ein Netz kann mehrere haben (z. B. je Band).",
        ["Status"] = "„Verbunden“: mit diesem Zugangspunkt ist der PC gerade verbunden. „Neu“: im letzten Lauf zum ersten Mal gesehen (erst ab dem zweiten Lauf).",
        ["Hersteller"] = "Hersteller des Funkchips laut Adresse (IEEE-Liste). Leer bei zufällig vergebenen Adressen, wie sie Telefone und Hotspots nutzen, und bei unbekannten.",
        ["Sichtbar"] = "Seit wann der Zugangspunkt in den Suchläufen auftaucht und in wie vielen der Läufe seither er zu sehen war, z. B. „seit 14:20:05 (5/8)“. Hilft, Dauernetze von Vorbeifahrenden zu trennen."
    };

    /// <summary>Erklärungen der Spalten der Bluetooth-Suche.</summary>
    public static readonly IReadOnlyDictionary<string, string> BluetoothScanColumns = new Dictionary<string, string>
    {
        ["Gerät"] = "Name, den das Gerät sendet. Viele Geräte senden keinen Namen und erscheinen nur mit ihrer Adresse.",
        ["Signal"] = "Empfangsstärke in dBm: näher an 0 ist stärker, das Gerät ist also meist näher. Nicht jedes Gerät meldet einen Wert.",
        ["Art"] = "„Klassisch“ oder „Low Energy“ (siehe Reiter „Bluetooth“).",
        ["Hersteller"] = "Hersteller laut Gerät, laut Hersteller-Kennung der Sendepakete (Liste der Bluetooth SIG) oder – bei öffentlicher Adresse – des Funkchips (mit Zusatz „Funkchip“). „–“: nichts gesendet; viele Geräte tarnen sich mit wechselnden Zufallsadressen.",
        ["Akku"] = "Akkustand in Prozent, nur bei gekoppelten Geräten, die ihn Windows melden. „–“: unbekannt.",
        ["Gesehen"] = "Seit wann das Gerät in den Suchläufen auftaucht und in wie vielen Läufen seither es zu hören war, z. B. „seit 15:02:10 (4/6)“, also 4 von 6 Läufen. Geräte mit wechselnder Zufallsadresse erscheinen immer wieder „neu“.",
        ["Klasse"] = "Geräteart laut Gerät (z. B. Audio/Video, Computer, Telefon). „–“: Das Gerät meldet keine.",
        ["Status"] = "„Gekoppelt“ und „Verbunden“ betreffen diesen PC; „Nicht gekoppelt“ sind fremde Geräte in Reichweite.",
        ["Adresse"] = "Bluetooth-Adresse des Geräts. Manche Geräte wechseln sie aus Datenschutzgründen regelmäßig."
    };

    /// <summary>Erklärungen der Spalten in der Ereignisliste.</summary>
    public static readonly IReadOnlyDictionary<string, string> EventColumns = new Dictionary<string, string>
    {
        ["Zeit"] = "Wann das Ereignis eingetreten ist (Tag.Monat. Stunde:Minute:Sekunde).",
        ["Bereich"] = "Woher das Ereignis stammt (oben nach Bereich filterbar): WLAN, Netzwerk, USB, Bluetooth, WLAN-Scan und Bluetooth-Scan (Funde der Scanner), Programm oder Windows-Protokoll (aus dem Windows-Ereignisprotokoll nachgeladen).",
        ["OSI-Schicht"] = "Ebene des Netzwerks, auf der das Problem liegt: PhysicalLink = Funk/Verbindung zum Router (Schicht 1–2), " +
            "Network = IP-Erreichbarkeit (Schicht 3), Application = DNS (Schicht 7), None = kein Netzwerkbezug.",
        ["Ereignis"] = "Beschreibung dessen, was passiert ist."
    };

    // ---- Sensorarten (Gruppenüberschriften) ---------------------------------------------------------

    /// <summary>Erklärung einer Sensorart; der Schlüssel ist die deutsche Bezeichnung der Gruppe.</summary>
    public static readonly IReadOnlyDictionary<string, string> Kinds = new Dictionary<string, string>
    {
        ["Temperatur"] = "Wärme in °C. Dauerhaft über etwa 90 °C ist bei CPU und GPU kritisch; der Lüfter sollte dann hochdrehen.",
        ["Lüfter"] = "Drehzahl eines Lüfters in Umdrehungen pro Minute (U/min). 0 bedeutet: Der Lüfter steht (Zero-RPM-Modus bei niedriger Last).",
        ["Lüftersteuerung"] = "Sollwert der Lüftersteuerung in Prozent der Höchstdrehzahl (nicht die gemessene Drehzahl).",
        ["Spannung"] = "Elektrische Spannung in Volt (V), z. B. Kernspannung der CPU oder Akkuspannung.",
        ["Strom"] = "Stromstärke in Ampere (A).",
        ["Leistung"] = "Aufgenommene elektrische Leistung in Watt (W). Gibt an, wie viel Energie das Bauteil gerade braucht.",
        ["Auslastung"] = "Wie stark das Bauteil beschäftigt ist, in Prozent (100 % = voll ausgelastet).",
        ["Takt"] = "Arbeitsgeschwindigkeit in Megahertz (MHz). Wird bei Last erhöht und im Leerlauf gesenkt, um Strom zu sparen.",
        ["Belegung"] = "Belegung oder Ladestand in Prozent, z. B. Akkustand oder Belegung eines Datenträgers.",
        ["Daten"] = "Datenmenge, z. B. belegter und freier Speicher in Gigabyte (GB).",
        ["Energie"] = "Energiemenge in Milliwattstunden (mWh), z. B. Restkapazität des Akkus.",
        ["Sonstige"] = "Messwert ohne feste Einheit."
    };

    /// <summary>Liefert die Erklärung einer Spaltenüberschrift aus einer der Tabellen oben, oder null, wenn es keine gibt.</summary>
    public static string? ForColumn(IReadOnlyDictionary<string, string> table, object? header) =>
        header is string text && table.TryGetValue(text, out var description) ? description : null;
}

/// <summary>
/// Wandelt den Namen einer Sensorgruppe (z. B. „Temperatur“) in ihre Erklärung um; wird für den Tooltip
/// der Gruppenüberschrift in den Sensor-Reitern gebraucht (siehe App.xaml).
/// </summary>
public sealed class KindDescriptionConverter : IValueConverter
{
    /// <summary>Gruppenname → Erklärungstext (leer, wenn unbekannt).</summary>
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string name && Descriptions.Kinds.TryGetValue(name, out var text) ? text : "";

    /// <summary>Nicht benötigt: Die Umwandlung geht nur in eine Richtung.</summary>
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
