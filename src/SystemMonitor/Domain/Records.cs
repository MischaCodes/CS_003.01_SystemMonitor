namespace SystemMonitor.Domain;

// Schicht „Domain“: reine Datentypen ohne Abhängigkeit von Hardware-Bibliotheken, Windows-APIs oder WPF.
// Alle anderen Schichten dürfen sie verwenden; sie selbst kennt keine andere Schicht.

/// <summary>Art eines Sensors (unabhängig von der Sensor-Bibliothek).</summary>
public enum SensorKind
{
    Temperature, Fan, FanControl, Voltage, Current, Power, Load, Clock, Level, Data, Energy, Other
}

/// <summary>Ein Momentwert eines Sensors.</summary>
/// <param name="Key">Eindeutige Kennung des Sensors.</param>
/// <param name="HardwareId">Eindeutige Kennung des Geräts, zu dem der Sensor gehört. Sie unterscheidet auch gleichnamige Geräte
/// (z. B. zwei SSDs) und bestimmt, in welchem Reiter der Sensor erscheint.</param>
/// <param name="Hardware">Anzeigename des Geräts (Überschrift des Reiters).</param>
/// <param name="Name">Name des Sensors.</param>
/// <param name="Kind">Art des Sensors.</param>
/// <param name="Value">Aktueller Wert; null, wenn nicht lesbar.</param>
/// <param name="Min">Kleinster Wert seit Programmstart.</param>
/// <param name="Max">Größter Wert seit Programmstart.</param>
/// <param name="IsSolidState">Nur bei Datenträgern: wahr = SSD, falsch = Festplatte oder anderer Datenträger;
/// bei allen anderen Geräten (und wenn der Typ unbekannt ist) null.</param>
/// <param name="Disk">Nur bei Datenträgern: Angaben laut Windows (Laufwerksbuchstaben, Größe, Anschluss); sonst null.</param>
public sealed record SensorReading(
    string Key, string HardwareId, string Hardware, string Name, SensorKind Kind, float? Value, float? Min, float? Max,
    bool? IsSolidState = null, DiskDetails? Disk = null);

/// <summary>Ein Laufwerk (Volume) auf einem Datenträger, z. B. „C:“.</summary>
/// <param name="Letter">Laufwerksbuchstabe mit Doppelpunkt, z. B. „C:“.</param>
/// <param name="TotalBytes">Gesamtgröße; 0, wenn das Laufwerk nicht bereit ist.</param>
/// <param name="FreeBytes">Freier Platz.</param>
public sealed record VolumeInfo(string Letter, long TotalBytes, long FreeBytes, string Label = "");

/// <summary>Angaben zu einem physischen Datenträger laut Windows.</summary>
/// <param name="Name">Name des Datenträgers (Modellbezeichnung).</param>
/// <param name="Bus">Anschlussart, z. B. „NVMe“, „USB“, „SATA“; leer, wenn unbekannt.</param>
/// <param name="SizeBytes">Gesamtgröße des Datenträgers.</param>
/// <param name="Volumes">Die Laufwerke mit Buchstaben auf diesem Datenträger (leer, wenn keine zugewiesen sind).</param>
public sealed record DiskDetails(string Name, string Bus, long SizeBytes, IReadOnlyList<VolumeInfo> Volumes);

/// <summary>Aktueller Verbindungszustand eines WLAN-Adapters.</summary>
/// <param name="InterfaceName">Beschreibung des Adapters.</param>
/// <param name="Connected">Wahr, wenn eine Verbindung besteht.</param>
/// <param name="Ssid">Netzwerkname (leer, wenn getrennt).</param>
/// <param name="SignalPercent">Signalqualität 0–100 %.</param>
/// <param name="RxMbps">Empfangsrate laut Funkverbindung (Mbit/s).</param>
/// <param name="TxMbps">Senderate laut Funkverbindung (Mbit/s).</param>
/// <param name="Bssid">Adresse des Zugangspunkts, mit dem der Adapter gerade verbunden ist (leer, wenn getrennt).</param>
public sealed record WlanState(string InterfaceName, bool Connected, string Ssid, int SignalPercent, int RxMbps, int TxMbps, string Bssid = "");

/// <summary>Momentaufnahme eines Netzwerkadapters; Byte-Zähler sind seit Windows-Start aufsummiert.</summary>
public sealed record AdapterSnapshot(
    string Id, string Name, string Kind, bool IsUp, long SpeedBitsPerSecond,
    long BytesReceived, long BytesSent, string Address, string Gateway, string Dns = "");

/// <summary>Ergebnis eines Ping-Versuchs (Schicht 3 des OSI-Modells: IP-Erreichbarkeit).</summary>
public sealed record PingResult(string Target, bool Success, long RoundTripMs);

/// <summary>Ein angeschlossenes USB-Gerät.</summary>
/// <param name="Id">Eindeutige Geräte-Kennung (PNPDeviceID).</param>
/// <param name="Name">Anzeigename laut Treiber.</param>
/// <param name="Maker">Hersteller laut Treiber.</param>
/// <param name="Status">Zustand laut Windows („OK“, „Error“ ...).</param>
/// <param name="Class">Geräteklasse laut Windows, z. B. „Mouse“, „DiskDrive“, „USB“.</param>
/// <param name="Service">Name des zuständigen Treiberdienstes, z. B. „usbhub3“.</param>
/// <param name="ErrorCode">Fehlercode des Geräte-Managers; 0 = kein Fehler.</param>
/// <param name="HardwareId">Hardware-Kennung (Hersteller- und Produktnummer, z. B. „USB\\VID_0781&amp;PID_5581“).</param>
/// <param name="Speed">Geschwindigkeit am Anschluss; null, wenn nicht ermittelbar (z. B. Teilfunktionen, Hubs ohne Angabe).</param>
public sealed record UsbDevice(
    string Id, string Name, string Maker, string Status,
    string Class = "", string Service = "", int ErrorCode = 0, string HardwareId = "", UsbSpeed? Speed = null);

/// <summary>Zusatzangaben zum Treiber eines USB-Geräts; werden erst beim Auswählen des Geräts abgefragt.</summary>
public sealed record UsbDriverInfo(string Provider, string Version, string Date, string InfFile);

/// <summary>Ein Laufwerk (Buchstabe) auf einem per USB angeschlossenen Datenträger, z. B. Stick oder externe Platte.</summary>
/// <param name="Letter">Laufwerksbuchstabe mit Doppelpunkt, z. B. „E:“.</param>
/// <param name="Label">Datenträgerbezeichnung, leer wenn keine vergeben ist.</param>
/// <param name="Model">Modellname des Datenträgers laut Windows.</param>
/// <param name="FileSystem">Dateisystem, z. B. „NTFS“ oder „exFAT“.</param>
/// <param name="TotalBytes">Gesamtgröße in Byte.</param>
/// <param name="FreeBytes">Freier Platz in Byte.</param>
public sealed record UsbDrive(string Letter, string Label, string Model, string FileSystem, long TotalBytes, long FreeBytes);

/// <summary>
/// OSI-Schicht, der ein Ereignis zugeordnet wird. So sieht man bei einem WLAN-Ausfall sofort,
/// auf welcher Ebene das Problem liegt: Funk/Link (1–2), IP (3) oder Namensauflösung/Anwendung (7).
/// </summary>
public enum OsiLayer
{
    /// <summary>Kein Bezug zum Netzwerk (z. B. USB).</summary>
    None = 0,
    /// <summary>Schicht 1–2: Funkverbindung zum Router (Signal, Anmeldung am Access Point).</summary>
    PhysicalLink = 1,
    /// <summary>Schicht 3: IP-Verbindung (Ping zu Gateway und Internet).</summary>
    Network = 3,
    /// <summary>Schicht 7: Namensauflösung (DNS).</summary>
    Application = 7
}

/// <summary>Ein Ereignis, das protokolliert und angezeigt wird.</summary>
public sealed record MonitorEvent(DateTime Time, string Source, OsiLayer Layer, string Text);

/// <summary>Adapter mit berechneter Übertragungsrate (aus der Differenz zweier Zählerstände).</summary>
public sealed record AdapterRate(AdapterSnapshot Adapter, double DownBytesPerSecond, double UpBytesPerSecond);

/// <summary>Gesamtzustand des Netzwerks zu einem Zeitpunkt, geordnet nach OSI-Schichten.</summary>
/// <param name="Adapters">Alle Adapter mit Durchsatz (Schicht 1–2).</param>
/// <param name="Wlan">Funkzustand der WLAN-Adapter (Schicht 1–2).</param>
/// <param name="Gateway">Letzter Ping zum Router (Schicht 3); null, solange noch keiner gemessen wurde.</param>
/// <param name="Internet">Letzter Ping ins Internet (Schicht 3); null, solange noch keiner gemessen wurde.</param>
/// <param name="DnsOk">Ergebnis des letzten DNS-Tests (Schicht 7); null, solange noch keiner gemessen wurde.</param>
public sealed record NetworkSnapshot(
    IReadOnlyList<AdapterRate> Adapters, IReadOnlyList<WlanState> Wlan,
    PingResult? Gateway, PingResult? Internet, bool? DnsOk);

/// <summary>
/// Zustand der Lüfter und des Cooler-Boost-Modus (Lüfter auf Höchstdrehzahl), gelesen über die MSI-Schnittstelle.
/// </summary>
/// <param name="Available">Wahr, wenn die MSI-Schnittstelle erreichbar ist (setzt Administratorrechte voraus).</param>
/// <param name="CpuRpm">Drehzahl des Prozessorlüfters in U/min; null, wenn nicht lesbar.</param>
/// <param name="GpuRpm">Drehzahl des Grafiklüfters in U/min; null, wenn nicht lesbar.</param>
/// <param name="CoolerBoost">Wahr, wenn Cooler Boost eingeschaltet ist; null, wenn nicht lesbar.</param>
/// <param name="Message">Erklärung, warum die Lüfter nicht verfügbar sind (leer, wenn alles in Ordnung ist).</param>
/// <param name="CpuTemperature">Prozessortemperatur in °C laut Embedded Controller; null, wenn nicht lesbar.</param>
/// <param name="GpuTemperature">Grafikchip-Temperatur in °C laut Embedded Controller; null, wenn nicht lesbar.</param>
/// <param name="Battery">Akkudaten laut Embedded Controller; null, wenn nicht lesbar.</param>
/// <param name="Firmware">Firmware-Version und Build-Datum des Embedded Controllers; leer, wenn nicht lesbar.</param>
/// <param name="CpuPercent">Prozessorlüfter in Prozent der Höchstdrehzahl (aus der Drehzahl errechnet); null, wenn unbekannt.</param>
/// <param name="GpuPercent">Grafiklüfter in Prozent der Höchstdrehzahl; null, wenn unbekannt.</param>
/// <param name="FixedPercent">Feste Drehzahl in Prozent, die dieses Programm gerade eingestellt hat; null = keine feste Drehzahl.</param>
public sealed record FanState(
    bool Available, int? CpuRpm, int? GpuRpm, bool? CoolerBoost, string Message,
    int? CpuTemperature = null, int? GpuTemperature = null, EcBattery? Battery = null, string Firmware = "",
    int? CpuPercent = null, int? GpuPercent = null, int? FixedPercent = null);

/// <summary>
/// Akkudaten, wie sie der Embedded Controller des Laptops meldet (genauer als Windows, das z. B. 91 statt 92 % zeigt).
/// </summary>
/// <param name="DesignMah">Entwurfskapazität des neuen Akkus in mAh.</param>
/// <param name="FullMah">Tatsächliche Kapazität bei voller Ladung in mAh (sinkt mit dem Alter).</param>
/// <param name="RemainingMah">Aktuelle Restladung in mAh.</param>
/// <param name="NominalMillivolts">Nennspannung in mV.</param>
/// <param name="Millivolts">Aktuelle Spannung in mV.</param>
public sealed record EcBattery(int DesignMah, int FullMah, int RemainingMah, int NominalMillivolts, int Millivolts)
{
    /// <summary>Ladezustand in Prozent der aktuellen Vollkapazität.</summary>
    public double ChargePercent => FullMah > 0 ? 100.0 * RemainingMah / FullMah : 0;

    /// <summary>Verschleiß in Prozent: um wie viel die Vollkapazität unter der Entwurfskapazität liegt.</summary>
    public double WearPercent => DesignMah > 0 ? Math.Max(0, 100.0 * (1 - (double)FullMah / DesignMah)) : 0;
}

/// <summary>Eine Angabe aus dem BIOS oder dem Embedded Controller für den Reiter „BIOS / Controller“.</summary>
/// <param name="Section">Abschnitt, z. B. „BIOS“ oder „Arbeitsspeicher-Module“.</param>
/// <param name="Name">Bezeichnung der Angabe.</param>
/// <param name="Value">Der Wert als Text.</param>
public sealed record InfoItem(string Section, string Name, string Value);
