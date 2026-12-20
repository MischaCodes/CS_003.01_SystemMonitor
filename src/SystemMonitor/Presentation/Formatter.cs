using SystemMonitor.Domain;

namespace SystemMonitor.Presentation;

/// <summary>Formatiert Domain-Werte für die Anzeige (Einheiten, deutsche Bezeichnungen).</summary>
public static class Formatter
{
    /// <summary>Deutsche Bezeichnung einer Sensorart.</summary>
    public static string KindText(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => "Temperatur",
        SensorKind.Fan => "Lüfter",
        SensorKind.FanControl => "Lüftersteuerung",
        SensorKind.Voltage => "Spannung",
        SensorKind.Current => "Strom",
        SensorKind.Power => "Leistung",
        SensorKind.Load => "Auslastung",
        SensorKind.Clock => "Takt",
        SensorKind.Level => "Belegung",
        SensorKind.Data => "Daten",
        SensorKind.Energy => "Energie",
        _ => "Sonstige"
    };

    /// <summary>Formatiert einen Messwert mit passender Einheit; fehlende Werte erscheinen als „–“.</summary>
    public static string Value(SensorKind kind, float? value)
    {
        if (value is null)
        {
            return "–";
        }
        var v = value.Value;
        return kind switch
        {
            SensorKind.Temperature => $"{v:0.#} °C",
            SensorKind.Fan => $"{v:0} U/min",
            SensorKind.FanControl or SensorKind.Load or SensorKind.Level => $"{v:0.#} %",
            SensorKind.Voltage => $"{v:0.###} V",
            SensorKind.Current => $"{v:0.###} A",
            SensorKind.Power => $"{v:0.#} W",
            SensorKind.Clock => $"{v:0} MHz",
            SensorKind.Data => $"{v:0.#} GB",
            SensorKind.Energy => $"{v:0} mWh",
            _ => $"{v:0.##}"
        };
    }

    /// <summary>
    /// Der breiteste Text, den ein Wert dieser Sensorart plausibel annehmen kann (z. B. „99999 U/min“).
    /// Die Tabellen messen damit die Spaltenbreite, damit sie von Anfang an für alle möglichen Werte reicht
    /// und beim Wechsel der Werte nie springt.
    /// </summary>
    public static string WidestValue(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => "-999,9 °C",
        SensorKind.Fan => "99999 U/min",
        SensorKind.FanControl or SensorKind.Load or SensorKind.Level => "100,0 %",
        SensorKind.Voltage => "-99,999 V",
        SensorKind.Current => "-999,999 A",
        SensorKind.Power => "-9999,9 W",
        SensorKind.Clock => "99999 MHz",
        SensorKind.Data => "99999,9 GB",
        SensorKind.Energy => "999999 mWh",
        _ => "-99999,99"
    };

    /// <summary>Formatiert eine Größe in Byte lesbar als B, MB, GB oder TB (z. B. „3,6 TB“).</summary>
    /// <param name="bytes">Größe in Byte.</param>
    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 40 => $"{bytes / (double)(1L << 40):0.#} TB",
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.#} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.#} MB",
        _ => $"{bytes} B"
    };

    /// <summary>Übersetzt die Geräteklasse von Windows in eine deutsche Geräteart (unbekannte Klassen bleiben unverändert).</summary>
    /// <param name="deviceClass">Klasse laut Windows, z. B. „HIDClass“ oder „DiskDrive“; leer = unbekannt.</param>
    public static string UsbKind(string deviceClass) => deviceClass switch
    {
        "" => "Unbekannt",
        "USB" => "USB-Hub / Controller",
        "HIDClass" => "Eingabegerät (HID)",
        "Keyboard" => "Tastatur",
        "Mouse" => "Maus",
        "DiskDrive" => "Datenträger",
        "SCSIAdapter" => "Speicher-Adapter",
        "WPD" => "Tragbares Gerät",
        "Camera" or "Image" => "Kamera / Bild",
        "MEDIA" or "AudioEndpoint" => "Audio",
        "Bluetooth" => "Bluetooth",
        "Net" => "Netzwerk",
        "Ports" => "Anschluss (COM/LPT)",
        "Printer" or "PrintQueue" => "Drucker",
        "USBDevice" => "USB-Gerät (allgemein)",
        _ => deviceClass
    };

    /// <summary>Zustand eines USB-Geräts als Text: „OK“ oder die Fehlernummer des Geräte-Managers mit Erklärung.</summary>
    /// <param name="status">Status laut Windows („OK“, „Error“ ...).</param>
    /// <param name="errorCode">Fehlercode des Geräte-Managers; 0 = kein Fehler.</param>
    public static string UsbState(string status, int errorCode) => errorCode switch
    {
        0 => status.Equals("OK", StringComparison.OrdinalIgnoreCase) || status.Length == 0 ? "OK" : status,
        10 => "Gerät startet nicht (Code 10)",
        22 => "Deaktiviert (Code 22)",
        28 => "Treiber fehlt (Code 28)",
        43 => "Gerät hat Fehler gemeldet (Code 43)",
        _ => $"Problem (Code {errorCode})"
    };

    /// <summary>Ein Laufwerk als Text: Buchstabe und – falls vergeben – Name, z. B. „C: Windows11“ oder „F:“.</summary>
    /// <param name="volume">Das Laufwerk.</param>
    public static string VolumeText(VolumeInfo volume) =>
        volume.Label.Length > 0 ? $"{volume.Letter} {volume.Label}" : volume.Letter;

    /// <summary>
    /// Laufwerke eines Datenträgers mit Buchstabe und Name, z. B. „C: Windows11, D: Workspace“; leer, wenn kein
    /// Buchstabe zugewiesen ist.
    /// </summary>
    /// <param name="disk">Angaben zum Datenträger; null ergibt einen leeren Text.</param>
    public static string Letters(DiskDetails? disk) =>
        disk is null ? "" : string.Join(", ", disk.Volumes.Select(VolumeText));

    /// <summary>
    /// Beschreibung eines Datenträgers für die Kopfzeile seines Reiters: Anschluss, Typ, Größe und je Laufwerk
    /// Buchstabe mit Größe und Belegung, z. B. „NVMe · SSD · 3,6 TB · Laufwerke: C: (3,6 TB, 41 % belegt)“.
    /// </summary>
    /// <param name="disk">Angaben zum Datenträger.</param>
    /// <param name="isSolidState">Wahr = SSD, falsch = Festplatte, null = unbekannt.</param>
    public static string DiskSummary(DiskDetails disk, bool? isSolidState)
    {
        var parts = new List<string>();
        if (disk.Bus.Length > 0)
        {
            parts.Add(disk.Bus);
        }
        parts.Add(isSolidState switch { true => "SSD", false => "Festplatte", _ => "Datenträger" });
        if (disk.SizeBytes > 0)
        {
            parts.Add(Size(disk.SizeBytes));
        }
        if (disk.Volumes.Count == 0)
        {
            parts.Add("kein Laufwerksbuchstabe zugewiesen");
        }
        else
        {
            var volumes = disk.Volumes.Select(v => v.TotalBytes > 0
                ? $"{VolumeText(v)} ({Size(v.TotalBytes)}, {100.0 * (v.TotalBytes - v.FreeBytes) / v.TotalBytes:0} % belegt)"
                : VolumeText(v));
            parts.Add("Laufwerke: " + string.Join(", ", volumes));
        }
        return string.Join(" · ", parts);
    }

    /// <summary>Formatiert eine Übertragungsrate (B/s, KB/s, MB/s).</summary>
    /// <param name="bytesPerSecond">Rate in Byte pro Sekunde.</param>
    public static string Rate(double bytesPerSecond) => bytesPerSecond switch
    {
        >= 1024 * 1024 => $"{bytesPerSecond / 1024 / 1024:0.0} MB/s",
        >= 1024 => $"{bytesPerSecond / 1024:0.0} KB/s",
        _ => $"{bytesPerSecond:0} B/s"
    };

    /// <summary>Formatiert die Verbindungsgeschwindigkeit eines Adapters (Bit/s) als Mbit/s oder Gbit/s.</summary>
    public static string LinkSpeed(long bitsPerSecond) => bitsPerSecond switch
    {
        <= 0 => "–",
        >= 1_000_000_000 => $"{bitsPerSecond / 1_000_000_000.0:0.#} Gbit/s",
        _ => $"{bitsPerSecond / 1_000_000.0:0} Mbit/s"
    };
}
