namespace SystemMonitor.Services;

/// <summary>
/// Erkennt Ausfälle aus einer Folge von Messungen. Ein einzelner verlorener Ping ist normal
/// (Funkstörung, Last); erst mehrere Fehlversuche in Folge gelten als Ausfall.
/// </summary>
public sealed class OutageTracker
{
    /// <summary>Anzahl aufeinanderfolgender Fehlversuche, ab der ein Ausfall gemeldet wird.</summary>
    private readonly int _threshold;
    private int _failures;
    private DateTime? _since;

    /// <param name="threshold">Fehlversuche in Folge bis zur Ausfallmeldung.</param>
    public OutageTracker(int threshold) => _threshold = threshold;

    /// <summary>Wahr, solange ein Ausfall gemeldet ist.</summary>
    public bool InOutage => _since is not null;

    /// <summary>Ergebnis einer Meldung: was ist passiert?</summary>
    public enum Change { None, OutageBegan, OutageEnded }

    /// <summary>
    /// Meldet das Ergebnis einer Messung.
    /// </summary>
    /// <param name="ok">Wahr, wenn die Messung erfolgreich war.</param>
    /// <param name="now">Zeitpunkt der Messung.</param>
    /// <param name="duration">Bei OutageEnded: Dauer des Ausfalls.</param>
    /// <returns>Ob ein Ausfall gerade begonnen oder geendet hat.</returns>
    public Change Report(bool ok, DateTime now, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        if (ok)
        {
            _failures = 0;
            if (_since is null)
            {
                return Change.None;
            }
            duration = now - _since.Value;
            _since = null;
            return Change.OutageEnded;
        }

        _failures++;
        if (_since is null && _failures >= _threshold)
        {
            _since = now;
            return Change.OutageBegan;
        }
        return Change.None;
    }
}
