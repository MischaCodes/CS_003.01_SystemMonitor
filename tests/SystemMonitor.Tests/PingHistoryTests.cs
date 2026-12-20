using SystemMonitor.Domain;
using Xunit;

namespace SystemMonitor.Tests;

public class PingHistoryTests
{
    private static PingResult Ok(long ms) => new("x", true, ms);
    private static PingResult Lost() => new("x", false, 0);

    [Fact]
    public void Statistik_aus_Antworten_und_Verlusten()
    {
        var h = new PingHistory();
        foreach (var r in new[] { Ok(10), Ok(20), Lost(), Ok(40) })
        {
            h.Add(r);
        }
        h.Add(null);   // noch nichts gemessen: ignoriert
        Assert.Equal(4, h.Samples);
        Assert.Equal(1, h.Lost);
        Assert.Equal(25, h.LossPercent);
        Assert.Equal(70.0 / 3, h.Average);
        Assert.Equal(10, h.Min);
        Assert.Equal(40, h.Max);
        Assert.Equal(new double?[] { 10, 20, null, 40 }, h.Values);
        // Schwankung: nur Paare beantworteter Messungen in Folge zählen (10→20 = 10; 20→verloren und verloren→40 nicht).
        Assert.Equal(10, h.Jitter);
    }

    [Fact]
    public void Leere_und_reine_Verlust_Historie()
    {
        var h = new PingHistory();
        Assert.Equal("keine Messung", h.Summary());
        Assert.Null(h.Average);
        Assert.Null(h.Jitter);
        h.Add(Lost());
        Assert.Contains("keine Antwort", h.Summary());
        Assert.Equal(100, h.LossPercent);
    }

    [Fact]
    public void Kapazitaet_begrenzt_die_Reihe()
    {
        var h = new PingHistory(3);
        for (var i = 1; i <= 5; i++)
        {
            h.Add(Ok(i));
        }
        Assert.Equal(new double?[] { 3, 4, 5 }, h.Values);
    }

    [Fact]
    public void Zusammenfassung_nennt_Schwankung_und_Verlust()
    {
        var h = new PingHistory();
        h.Add(Ok(10));
        h.Add(Ok(14));
        h.Add(Lost());
        var summary = h.Summary();
        Assert.Contains("Ø 12 ms (10–14)", summary);
        Assert.Contains("Schwankung 4 ms", summary);
        Assert.Contains("Verlust 33,3 % von 3", summary.Replace('.', ','));
    }

    [Theory]
    [InlineData(null, 20.0)]
    [InlineData(18.0, 20.0)]
    [InlineData(21.0, 40.0)]
    [InlineData(120.0, 200.0)]
    [InlineData(1500.0, 2000.0)]
    [InlineData(2500.0, 3000.0)]
    public void Achsenobergrenze_ist_glatt(double? largest, double expected) =>
        Assert.Equal(expected, PingHistory.AxisMax(largest));
}
