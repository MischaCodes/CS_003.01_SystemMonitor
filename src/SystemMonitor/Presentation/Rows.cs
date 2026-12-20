using SystemMonitor.Domain;

namespace SystemMonitor.Presentation;

// Schicht „Presentation“: Anzeige-Zeilen für die Tabellen. Sie halten fertig formatierte Texte
// und melden Änderungen einzeln, damit die Tabellen ohne Flackern live aktualisiert werden.

/// <summary>Eine Sensorzeile (Temperatur, Lüfter, Spannung ...) in der Sensortabelle.</summary>
public sealed class SensorRow : Observable
{
    private string _value = "";
    private string _min = "";
    private string _max = "";

    /// <summary>Eindeutige Kennung des Sensors; dient zum Wiederfinden der Zeile bei jeder Aktualisierung.</summary>
    public string Key { get; init; } = "";

    /// <summary>Eindeutige Kennung des Geräts; jedes Gerät hat einen eigenen Reiter.</summary>
    public string HardwareId { get; init; } = "";

    /// <summary>Anzeigename des Geräts (z. B. „Intel Core Ultra 9 285HX“); steht in der Reiterüberschrift.</summary>
    public string Hardware { get; init; } = "";

    /// <summary>Name des Sensors (z. B. „CPU Package“).</summary>
    public string Name { get; init; } = "";

    /// <summary>Sensorart; dient dem Filter.</summary>
    public SensorKind Kind { get; init; }

    /// <summary>Anzeigename der Sensorart auf Deutsch.</summary>
    public string KindText { get; init; } = "";

    /// <summary>Aktueller Messwert mit Einheit.</summary>
    public string Value { get => _value; set => Set(ref _value, value); }

    /// <summary>Kleinster Wert seit Programmstart.</summary>
    public string Min { get => _min; set => Set(ref _min, value); }

    /// <summary>Größter Wert seit Programmstart.</summary>
    public string Max { get => _max; set => Set(ref _max, value); }
}

/// <summary>Eine Zeile im Reiter „BIOS / Controller“: eine Angabe aus dem BIOS oder dem Embedded Controller.</summary>
public sealed class InfoRow : Observable
{
    private string _value = "";

    /// <summary>Abschnitt, in dem die Zeile gruppiert wird (z. B. „BIOS und Gerät“).</summary>
    public string Section { get; init; } = "";

    /// <summary>Reihenfolge des Abschnitts im Reiter (kleinere Zahl zuerst).</summary>
    public int SectionOrder { get; init; }

    /// <summary>Reihenfolge der Zeile innerhalb des Abschnitts (Reihenfolge des Entstehens).</summary>
    public int Order { get; init; }

    /// <summary>Bezeichnung der Angabe.</summary>
    public string Name { get; init; } = "";

    /// <summary>Der Wert als Text; bei Livewerten ändert er sich laufend.</summary>
    public string Value { get => _value; set => Set(ref _value, value); }
}

/// <summary>Ordnet die Zeilen des Reiters „BIOS / Controller“: erst nach Abschnitt, dann in der Reihenfolge des Entstehens.</summary>
public sealed class InfoRowComparer : System.Collections.IComparer
{
    /// <summary>Vergleicht zwei <see cref="InfoRow"/>.</summary>
    public int Compare(object? x, object? y) => x is InfoRow a && y is InfoRow b
        ? a.SectionOrder != b.SectionOrder ? a.SectionOrder.CompareTo(b.SectionOrder) : a.Order.CompareTo(b.Order)
        : 0;
}

/// <summary>Ein Netzwerkadapter (WLAN, LAN, VPN ...) mit aktuellem Durchsatz.</summary>
public sealed class AdapterRow : Observable
{
    private string _status = "";
    private string _speed = "";
    private string _down = "";
    private string _up = "";
    private string _address = "";

    /// <summary>Eindeutige Kennung des Adapters (von Windows vergeben).</summary>
    public string Id { get; init; } = "";

    /// <summary>Anzeigename in Windows (z. B. „WLAN“).</summary>
    public string Name { get; init; } = "";

    /// <summary>Art des Adapters (WLAN, LAN, Tunnel ...).</summary>
    public string Kind { get; init; } = "";

    /// <summary>Betriebszustand (Aktiv / Getrennt).</summary>
    public string Status { get => _status; set => Set(ref _status, value); }

    /// <summary>Verbindungsgeschwindigkeit laut Treiber.</summary>
    public string Speed { get => _speed; set => Set(ref _speed, value); }

    /// <summary>Empfangsrate (Download) als Text.</summary>
    public string Down { get => _down; set => Set(ref _down, value); }

    /// <summary>Senderate (Upload) als Text.</summary>
    public string Up { get => _up; set => Set(ref _up, value); }

    /// <summary>Erste IPv4-Adresse des Adapters.</summary>
    public string Address { get => _address; set => Set(ref _address, value); }
}
