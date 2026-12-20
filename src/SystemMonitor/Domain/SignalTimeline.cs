namespace SystemMonitor.Domain;

/// <summary>
/// Sekundengenauer Signalverlauf der WLAN-Netze, der von selbst läuft – unabhängig davon, ob jemand sucht oder etwas anklickt.
/// Der verbundene Zugangspunkt wird jede Sekunde gemessen; die übrigen Netze kommen aus dem letzten Suchlauf und gelten
/// danach noch <see cref="HoldFor"/> lang (Stand der Suche), dann entsteht eine Lücke. Rein rechnerisch.
/// </summary>
public sealed class SignalTimeline
{
    /// <summary>Anzahl der gemerkten Sekunden (fünf Minuten).</summary>
    public const int Capacity = 300;

    /// <summary>Wie lange der Wert einer Suche weiter gezeichnet wird: etwas mehr als ein Wiederholabstand von 30 Sekunden.</summary>
    public static readonly TimeSpan HoldFor = TimeSpan.FromSeconds(95);

    private readonly List<Dictionary<string, int>> _samples = new();

    /// <summary>Anzahl der gemerkten Sekunden.</summary>
    public int Count => _samples.Count;

    /// <summary>Nimmt eine Sekunde auf.</summary>
    /// <param name="now">Jetzt.</param>
    /// <param name="scanTime">Zeitpunkt der letzten Suche; null, wenn noch nie gesucht wurde.</param>
    /// <param name="scan">Ergebnis der letzten Suche: Zugangspunkt-Adresse und Signal in dBm.</param>
    /// <param name="live">Aktuell gemessener verbundener Zugangspunkt (Adresse, dBm); null, wenn nicht verbunden.</param>
    public void Sample(DateTime now, DateTime? scanTime, IEnumerable<(string Bssid, int Dbm)> scan, (string Bssid, int Dbm)? live)
    {
        var sample = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (scanTime is { } at && now - at < HoldFor)
        {
            foreach (var (bssid, dbm) in scan)
            {
                sample[bssid] = dbm;
            }
        }
        if (live is { } l && l.Bssid.Length > 0)
        {
            sample[l.Bssid] = l.Dbm;   // die Live-Messung ist genauer als der Wert der Suche
        }
        _samples.Add(sample);
        if (_samples.Count > Capacity)
        {
            _samples.RemoveAt(0);
        }
    }

    /// <summary>Nimmt eine Sekunde mit genau den übergebenen Werten auf (für Quellen, die laufend mithören, z. B. Bluetooth).</summary>
    /// <param name="values">Schlüssel (z. B. Geräteadresse) und Pegel in dBm.</param>
    public void SampleMany(IEnumerable<(string Key, int Dbm)> values)
    {
        var sample = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, dbm) in values)
        {
            sample[key] = dbm;
        }
        _samples.Add(sample);
        if (_samples.Count > Capacity)
        {
            _samples.RemoveAt(0);
        }
    }

    /// <summary>Verlauf eines Zugangspunkts, älteste Sekunde zuerst; null = in dieser Sekunde kein Wert.</summary>
    /// <param name="bssid">Adresse des Zugangspunkts.</param>
    public IReadOnlyList<double?> Series(string bssid) =>
        _samples.Select(s => s.TryGetValue(bssid, out var dbm) ? (double?)dbm : null).ToList();

    /// <summary>Signal in dBm aus der Prozentangabe von Windows (Umkehrung von <see cref="Wireless.PercentFromDbm"/>).</summary>
    /// <param name="percent">Signalqualität 0–100 %.</param>
    public static int DbmFromPercent(int percent) => Math.Clamp(percent, 0, 100) / 2 - 100;

    /// <summary>Beschriftung für den Anfang der Zeitachse, z. B. „vor 40 s“ oder „vor 3 min“.</summary>
    public string StartLabel => Count < 2 ? "älter" : Count < 120 ? $"vor {Count - 1} s" : $"vor {(Count - 1) / 60} min";
}
