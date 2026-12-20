using System.Collections;

namespace SystemMonitor.Presentation;

/// <summary>
/// Vergleicht Texte so, wie Menschen Zahlen in Namen ordnen: „Core #2“ kommt vor „Core #10“ (nicht, wie bei der
/// reinen Zeichenreihenfolge, dahinter). Zahlen in Texten werden als Zahlen verglichen, alles andere ohne Beachtung
/// der Groß-/Kleinschreibung.
/// </summary>
public sealed class NaturalComparer : IComparer<string>
{
    /// <summary>Die gemeinsam genutzte Instanz (der Vergleich hat keinen Zustand).</summary>
    public static readonly NaturalComparer Instance = new();

    /// <summary>Vergleicht zwei Texte in natürlicher Reihenfolge; null zählt als leerer Text.</summary>
    /// <returns>Negativ, wenn a vor b kommt; positiv, wenn danach; 0 bei Gleichheit.</returns>
    public int Compare(string? a, string? b)
    {
        a ??= "";
        b ??= "";
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                // Beide Zahlenfolgen vollständig lesen und als Zahl vergleichen (ohne führende Nullen,
                // ohne Überlaufgefahr: erst nach Länge, dann Ziffer für Ziffer).
                var startA = i;
                var startB = j;
                while (i < a.Length && char.IsDigit(a[i])) i++;
                while (j < b.Length && char.IsDigit(b[j])) j++;
                var numA = a[startA..i].TrimStart('0');
                var numB = b[startB..j].TrimStart('0');
                if (numA.Length != numB.Length)
                {
                    return numA.Length.CompareTo(numB.Length);
                }
                var byDigits = string.CompareOrdinal(numA, numB);
                if (byDigits != 0)
                {
                    return byDigits;
                }
            }
            else
            {
                var byChar = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                if (byChar != 0)
                {
                    return byChar;
                }
                i++;
                j++;
            }
        }
        // Ein Text ist Anfang des anderen: der kürzere kommt zuerst.
        return (a.Length - i).CompareTo(b.Length - j);
    }
}

/// <summary>
/// Ordnet Sensorzeilen für die Tabellen: bei gruppierter Anzeige zuerst nach Sensorart (damit die Gruppen
/// zusammenhängen), dann immer in natürlicher Reihenfolge nach Name.
/// </summary>
public sealed class SensorRowComparer : IComparer
{
    private readonly bool _byKindFirst;

    /// <summary>Legt fest, ob zuerst nach Sensorart geordnet wird.</summary>
    /// <param name="byKindFirst">Wahr für die gruppierte Gesamtliste; falsch für eine Liste mit nur einer Sensorart.</param>
    public SensorRowComparer(bool byKindFirst) => _byKindFirst = byKindFirst;

    /// <summary>Vergleicht zwei <see cref="SensorRow"/>.</summary>
    public int Compare(object? x, object? y)
    {
        if (x is not SensorRow a || y is not SensorRow b)
        {
            return 0;
        }
        if (_byKindFirst)
        {
            var byKind = string.Compare(a.KindText, b.KindText, StringComparison.CurrentCultureIgnoreCase);
            if (byKind != 0)
            {
                return byKind;
            }
        }
        // Gesamtwerte vor Einzelkernen, Leistungskerne vor Effizienzkernen, danach natürliche Reihenfolge.
        var byRank = NameRank(a.Name).CompareTo(NameRank(b.Name));
        return byRank != 0 ? byRank : NaturalComparer.Instance.Compare(a.Name, b.Name);
    }

    /// <summary>
    /// Ordnungsstufe eines Sensornamens, damit Mehrkern-Prozessoren sinnvoll sortiert sind: Namen ohne Nummer
    /// (Gesamtwerte wie „CPU Core“, „Core Max“, „CPU Total“) zuerst, dann die Leistungskerne („P-Core #n“), dann die
    /// Effizienzkerne („E-Core #n“), dann alle übrigen nummerierten Sensoren (z. B. „CPU Core #3“). Innerhalb einer Stufe
    /// entscheidet die natürliche Reihenfolge – ohne diese Stufen stünden alle „E-Core“ vor „P-Core“, nur weil E vor P kommt.
    /// </summary>
    /// <param name="name">Name des Sensors.</param>
    public static int NameRank(string name)
    {
        if (!name.Contains('#'))
        {
            return 0;
        }
        if (name.StartsWith("P-Core", StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }
        return name.StartsWith("E-Core", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
    }
}
