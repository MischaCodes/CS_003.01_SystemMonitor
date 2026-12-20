using System.Globalization;

namespace SystemMonitor.Domain;

/// <summary>
/// Merkt sich die letzten Ping-Ergebnisse zu einem Ziel (Router oder Internet) und rechnet daraus Antwortzeiten,
/// Schwankung und Paketverlust aus – rein rechnerisch.
/// </summary>
/// <param name="capacity">Wie viele Messungen höchstens gemerkt werden (bei einer Messung alle 2 Sekunden: 5 Minuten bei 150).</param>
public sealed class PingHistory(int capacity = 150)
{
    private readonly List<double?> _values = new();

    /// <summary>Antwortzeiten in Millisekunden, älteste zuerst; null = keine Antwort (Paket verloren).</summary>
    public IReadOnlyList<double?> Values => _values;

    /// <summary>Anzahl der gemerkten Messungen.</summary>
    public int Samples => _values.Count;

    /// <summary>Anzahl der Messungen ohne Antwort.</summary>
    public int Lost => _values.Count(v => v is null);

    /// <summary>Anteil der verlorenen Messungen in Prozent (0 ohne Messungen).</summary>
    public double LossPercent => Samples == 0 ? 0 : 100.0 * Lost / Samples;

    /// <summary>Mittlere Antwortzeit der beantworteten Messungen; null, wenn es keine gibt.</summary>
    public double? Average => Answered.Count == 0 ? null : Answered.Average();

    /// <summary>Kürzeste Antwortzeit; null, wenn es keine gibt.</summary>
    public double? Min => Answered.Count == 0 ? null : Answered.Min();

    /// <summary>Längste Antwortzeit; null, wenn es keine gibt.</summary>
    public double? Max => Answered.Count == 0 ? null : Answered.Max();

    /// <summary>
    /// Schwankung (Jitter): mittlere Abweichung zwischen zwei aufeinanderfolgenden beantworteten Messungen.
    /// Hohe Werte bedeuten ruckelnde Verbindungen, auch wenn die mittlere Zeit gut ist. Null bei weniger als zwei Antworten in Folge.
    /// </summary>
    public double? Jitter
    {
        get
        {
            var diffs = new List<double>();
            for (var i = 1; i < _values.Count; i++)
            {
                if (_values[i] is { } now && _values[i - 1] is { } before)
                {
                    diffs.Add(Math.Abs(now - before));
                }
            }
            return diffs.Count == 0 ? null : diffs.Average();
        }
    }

    private List<double> Answered => _values.Where(v => v is not null).Select(v => v!.Value).ToList();

    /// <summary>Trägt ein Messergebnis ein; null (noch nichts gemessen) wird ignoriert.</summary>
    /// <param name="result">Ergebnis des Pings.</param>
    public void Add(PingResult? result)
    {
        if (result is null)
        {
            return;
        }
        _values.Add(result.Success ? result.RoundTripMs : null);
        if (_values.Count > capacity)
        {
            _values.RemoveAt(0);
        }
    }

    /// <summary>Zusammenfassung als Text, z. B. „Ø 12 ms (8–40), Schwankung 3 ms, Verlust 2 % von 60“; „keine Messung“ vor der ersten.</summary>
    public string Summary()
    {
        if (Samples == 0)
        {
            return "keine Messung";
        }
        var inv = CultureInfo.CurrentCulture;
        var loss = $"Verlust {LossPercent.ToString("0.#", inv)} % von {Samples}";
        return Average is { } avg
            ? $"Ø {avg.ToString("0", inv)} ms ({Min!.Value.ToString("0", inv)}–{Max!.Value.ToString("0", inv)})"
                + (Jitter is { } j ? $", Schwankung {j.ToString("0.#", inv)} ms" : "") + $", {loss}"
            : $"keine Antwort, {loss}";
    }

    /// <summary>Obergrenze der senkrechten Achse: der nächste „glatte“ Wert über dem größten Wert (mindestens 20).</summary>
    /// <param name="largest">Größter anzuzeigender Wert; null, wenn es keinen gibt.</param>
    public static double AxisMax(double? largest)
    {
        foreach (var step in new double[] { 20, 40, 100, 200, 400, 1000, 2000 })
        {
            if ((largest ?? 0) <= step)
            {
                return step;
            }
        }
        return Math.Ceiling((largest ?? 0) / 1000) * 1000;
    }
}
