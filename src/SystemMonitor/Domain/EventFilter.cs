namespace SystemMonitor.Domain;

/// <summary>Filtert die Ereignisliste nach Bereich und Suchtext – rein rechnerisch.</summary>
public static class EventFilter
{
    /// <summary>Text der Auswahl „alle Bereiche“.</summary>
    public const string AllSources = "Alle Bereiche";

    /// <summary>
    /// Prüft, ob ein Ereignis zum Filter passt. Der Suchtext darf aus mehreren Wörtern bestehen; jedes Wort muss irgendwo
    /// im Ereignis vorkommen (Bereich, Schicht, Text), Groß- und Kleinschreibung spielt keine Rolle.
    /// </summary>
    /// <param name="evt">Das Ereignis.</param>
    /// <param name="source">Gewählter Bereich oder <see cref="AllSources"/>/leer für alle.</param>
    /// <param name="search">Suchtext; leer = kein Textfilter.</param>
    public static bool Matches(MonitorEvent evt, string? source, string? search)
    {
        if (!string.IsNullOrEmpty(source) && source != AllSources && !string.Equals(evt.Source, source, StringComparison.Ordinal))
        {
            return false;
        }
        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }
        var haystack = $"{evt.Source} {evt.Layer} {evt.Text}";
        return search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .All(word => haystack.Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}
