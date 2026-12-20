namespace SystemMonitor.Domain;

/// <summary>Frequenzbereich und Kanalraster eines WLAN-Bandes für die Kanalübersicht – rein rechnerisch.</summary>
/// <param name="Band">Name des Bandes („2,4 GHz“, „5 GHz“, „6 GHz“).</param>
/// <param name="FromMhz">Linker Rand der Achse in MHz.</param>
/// <param name="ToMhz">Rechter Rand der Achse in MHz.</param>
/// <param name="Ticks">Kanäle mit ihrer Mittenfrequenz, an denen die Achse beschriftet wird.</param>
public sealed record ChannelAxis(string Band, double FromMhz, double ToMhz, IReadOnlyList<(int Channel, double Mhz)> Ticks);

/// <summary>Berechnet die Achse der Kanalübersicht und die Breite der Zugangspunkte darin.</summary>
public static class ChannelMap
{
    /// <summary>Die Bänder, die die Übersicht kennt, in Anzeigereihenfolge.</summary>
    public static readonly string[] Bands = ["2,4 GHz", "5 GHz", "6 GHz"];

    /// <summary>
    /// Achse für ein Band. 2,4 GHz: feste Achse mit Kanal 1–13. 5 und 6 GHz: nur der Bereich der gefundenen Netze,
    /// mit Rand, damit nicht 700 MHz fast leer dargestellt werden.
    /// </summary>
    /// <param name="band">Name des Bandes.</param>
    /// <param name="networks">Alle gefundenen Zugangspunkte (andere Bänder werden ignoriert).</param>
    public static ChannelAxis Axis(string band, IEnumerable<WifiNetwork> networks)
    {
        if (band == "2,4 GHz")
        {
            return new ChannelAxis(band, 2399, 2497, Enumerable.Range(1, 13).Select(c => (c, 2407.0 + 5 * c)).ToList());
        }

        var inBand = networks.Where(n => n.Band == band && n.FrequencyMhz > 0).ToList();
        var step = 20;   // Kanalabstand in MHz, auf dem die Achse beschriftet wird
        var (centerFrom, centerTo) = band == "5 GHz" ? (5180, 5825) : (5955, 7115);
        var low = inBand.Count == 0 ? centerFrom : inBand.Min(n => n.FrequencyMhz) - 40;
        var high = inBand.Count == 0 ? centerFrom + 160 : inBand.Max(n => n.FrequencyMhz) + 40;
        low = Math.Max(centerFrom - 10, Math.Min(low, high - 120));
        high = Math.Min(centerTo + 10, Math.Max(high, low + 120));
        var ticks = new List<(int, double)>();
        for (var mhz = (int)Math.Ceiling(low / (double)step) * step; mhz <= high; mhz += step)
        {
            var channel = band == "5 GHz" ? (mhz - 5000) / 5 : (mhz - 5950) / 5;
            if (channel > 0)
            {
                ticks.Add((channel, mhz));
            }
        }
        return new ChannelAxis(band, low, high, ticks);
    }

    /// <summary>Welches Band zu einem Zugangspunkt gehört, falls dort nichts gespeichert ist (Fallback über die Frequenz).</summary>
    /// <param name="frequencyMhz">Mittenfrequenz.</param>
    public static string BandOf(int frequencyMhz) => frequencyMhz switch
    {
        > 2300 and < 2600 => "2,4 GHz",
        > 4900 and < 5900 => "5 GHz",
        >= 5900 => "6 GHz",
        _ => ""
    };

    /// <summary>Belegte Breite eines Zugangspunkts in MHz: die gemeldete Kanalbreite, sonst 20 MHz.</summary>
    /// <param name="network">Der Zugangspunkt.</param>
    public static int WidthMhz(WifiNetwork network) => network.Extra is { ChannelWidthMhz: > 0 } e ? e.ChannelWidthMhz : 20;
}
