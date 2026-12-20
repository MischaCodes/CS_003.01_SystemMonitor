namespace SystemMonitor.Domain;

/// <summary>Wie lange und wie oft ein Gerät oder Netz bei den bisherigen Suchläufen gesehen wurde.</summary>
/// <param name="FirstSeen">Zeitpunkt des Laufs, in dem es zum ersten Mal auftauchte.</param>
/// <param name="LastSeen">Zeitpunkt des letzten Laufs, in dem es zu sehen war.</param>
/// <param name="SeenRuns">In wie vielen Läufen es zu sehen war.</param>
/// <param name="RunsSinceFirst">Wie viele Läufe es seit dem ersten Auftauchen gab (einschließlich des ersten).</param>
/// <param name="IsNew">Wahr, wenn es im jüngsten Lauf zum ersten Mal auftauchte und davor schon Läufe stattfanden.</param>
/// <param name="Present">Wahr, wenn es im jüngsten Lauf zu sehen war.</param>
public sealed record Sighting(DateTime FirstSeen, DateTime LastSeen, int SeenRuns, int RunsSinceFirst, bool IsNew, bool Present)
{
    /// <summary>Kurztext für die Tabelle, z. B. „seit 14:20 (5 von 8)“ oder „neu“.</summary>
    public string Text => IsNew ? "neu" : $"seit {FirstSeen:HH:mm:ss} ({SeenRuns} von {RunsSinceFirst})";
}

/// <summary>
/// Merkt sich für jeden Schlüssel (Zugangspunkt-Adresse, Bluetooth-Adresse) die Sichtungen und eine Messreihe über die
/// letzten Suchläufe. Rein rechnerisch und ohne Oberfläche; nur aus einem Thread zu benutzen.
/// </summary>
public sealed class ScanHistory
{
    /// <summary>Wie viele Läufe höchstens gemerkt werden; ältere fallen aus den Messreihen heraus.</summary>
    public const int MaxRuns = 120;

    private sealed class Track
    {
        public DateTime FirstSeen;
        public DateTime LastSeen;
        public int SeenRuns;
        public int RunsSinceFirst;
        public bool IsNew;
        public bool Present;
        /// <summary>Messwert je Lauf (null = in diesem Lauf nicht gesehen), im Gleichtakt mit allen Läufen.</summary>
        public List<int?> Values = new();
    }

    private readonly Dictionary<string, Track> _tracks = new(StringComparer.Ordinal);

    /// <summary>Anzahl der bisherigen Läufe (höchstens <see cref="MaxRuns"/> in den Messreihen).</summary>
    public int Runs { get; private set; }

    /// <summary>Vergisst alles.</summary>
    public void Clear()
    {
        _tracks.Clear();
        Runs = 0;
    }

    /// <summary>
    /// Trägt einen Suchlauf ein. Schlüssel, die nicht mehr vorkommen, bekommen eine Lücke in ihrer Messreihe.
    /// </summary>
    /// <param name="time">Zeitpunkt des Laufs.</param>
    /// <param name="items">Alles, was der Lauf gefunden hat: Schlüssel und Messwert (z. B. Signal in dBm; null, wenn es keinen gibt).</param>
    public void Record(DateTime time, IEnumerable<(string Key, int? Value)> items)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var hadRuns = Runs > 0;
        foreach (var (key, value) in items)
        {
            if (!seen.Add(key))
            {
                continue;   // derselbe Schlüssel zweimal im Lauf: nur der erste zählt
            }
            if (!_tracks.TryGetValue(key, out var track))
            {
                track = new Track { FirstSeen = time };
                // Läufe vor dem ersten Auftauchen: Lücken, damit alle Messreihen gleich lang bleiben.
                track.Values.AddRange(Enumerable.Repeat<int?>(null, Math.Min(Runs, MaxRuns - 1)));
                track.IsNew = hadRuns;
                _tracks[key] = track;
            }
            else
            {
                track.IsNew = false;
            }
            track.LastSeen = time;
            track.SeenRuns++;
            track.RunsSinceFirst++;
            track.Present = true;
            track.Values.Add(value);
        }

        foreach (var (key, track) in _tracks)
        {
            if (seen.Contains(key))
            {
                continue;
            }
            track.Present = false;
            track.IsNew = false;
            track.RunsSinceFirst++;
            track.Values.Add(null);
        }

        foreach (var track in _tracks.Values)
        {
            if (track.Values.Count > MaxRuns)
            {
                track.Values.RemoveRange(0, track.Values.Count - MaxRuns);
            }
        }
        Runs++;
    }

    /// <summary>Sichtungen zu einem Schlüssel; null, wenn er noch nie vorkam.</summary>
    /// <param name="key">Schlüssel, z. B. die Zugangspunkt-Adresse.</param>
    public Sighting? Get(string key) => _tracks.TryGetValue(key, out var t)
        ? new Sighting(t.FirstSeen, t.LastSeen, t.SeenRuns, t.RunsSinceFirst, t.IsNew, t.Present)
        : null;

    /// <summary>Messreihe der letzten Läufe (älteste zuerst, null = nicht gesehen); leer, wenn der Schlüssel unbekannt ist.</summary>
    /// <param name="key">Schlüssel.</param>
    public IReadOnlyList<int?> Series(string key) => _tracks.TryGetValue(key, out var t) ? t.Values : [];
}
