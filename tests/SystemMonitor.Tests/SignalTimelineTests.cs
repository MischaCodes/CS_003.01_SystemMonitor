using SystemMonitor.Domain;
using Xunit;

namespace SystemMonitor.Tests;

public class SignalTimelineTests
{
    private static readonly DateTime T0 = new(2026, 12, 20, 16, 0, 0);

    [Fact]
    public void Verbundener_Zugangspunkt_laeuft_ohne_Suche_mit()
    {
        var t = new SignalTimeline();
        for (var i = 0; i < 3; i++)
        {
            t.Sample(T0.AddSeconds(i), null, [], ("AA", -50 - i));
        }
        Assert.Equal(new double?[] { -50, -51, -52 }, t.Series("AA"));
        Assert.Equal(3, t.Count);
    }

    [Fact]
    public void Suchwerte_gelten_95_Sekunden_dann_Luecke_und_Live_gewinnt()
    {
        var t = new SignalTimeline();
        var scan = new[] { ("AA", -60), ("BB", -70) };
        t.Sample(T0.AddSeconds(10), T0, scan, ("AA", -55));          // Live überschreibt die Suche
        t.Sample(T0.AddSeconds(94), T0, scan, null);                 // noch innerhalb von 95 s
        t.Sample(T0.AddSeconds(96), T0, scan, null);                 // abgelaufen
        Assert.Equal(new double?[] { -55, -60, null }, t.Series("AA"));
        Assert.Equal(new double?[] { -70, -70, null }, t.Series("bb"));   // Adressvergleich ohne Beachtung der Schreibweise
        Assert.Equal(new double?[] { null, null, null }, t.Series("unbekannt"));
    }

    [Fact]
    public void Kapazitaet_und_Beschriftung_und_Umrechnung()
    {
        var t = new SignalTimeline();
        Assert.Equal("älter", t.StartLabel);
        for (var i = 0; i < SignalTimeline.Capacity + 10; i++)
        {
            t.Sample(T0.AddSeconds(i), null, [], ("AA", -50));
        }
        Assert.Equal(SignalTimeline.Capacity, t.Count);
        Assert.Equal("vor 4 min", t.StartLabel);
        Assert.Equal(-50, SignalTimeline.DbmFromPercent(100));
        Assert.Equal(-100, SignalTimeline.DbmFromPercent(0));
        Assert.Equal(-60, SignalTimeline.DbmFromPercent(80));
        Assert.Equal(-100, SignalTimeline.DbmFromPercent(-5));
    }
}

public class SignalTimelineManyTests
{
    [Fact]
    public void SampleMany_nimmt_genau_die_uebergebenen_Werte_auf()
    {
        var t = new SignalTimeline();
        t.SampleMany([("Low Energy|AA", -60), ("Low Energy|BB", -80)]);
        t.SampleMany([("Low Energy|AA", -62)]);
        Assert.Equal(new double?[] { -60, -62 }, t.Series("Low Energy|AA"));
        Assert.Equal(new double?[] { -80, null }, t.Series("low energy|bb"));
        Assert.Equal(2, t.Count);
    }
}
