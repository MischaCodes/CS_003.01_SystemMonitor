using SystemMonitor.Domain;
using Xunit;

namespace SystemMonitor.Tests;

public class ChannelMapTests
{
    private static WifiNetwork Net(string band, int mhz, int width = 20) =>
        new("N", "3C:00:00:00:00:01", 1, band, -50, 90, "x", "y", mhz, Extra: new WifiExtras(width, null, null, "", false, false, false, "", "", "", "", "", "", 0));

    [Fact]
    public void Axis_2_4_hat_13_Kanaele_mit_richtiger_Mittenfrequenz()
    {
        var axis = ChannelMap.Axis("2,4 GHz", []);
        Assert.Equal(13, axis.Ticks.Count);
        Assert.Equal((1, 2412.0), axis.Ticks[0]);
        Assert.Equal((13, 2472.0), axis.Ticks[^1]);
    }

    [Fact]
    public void Axis_5_GHz_folgt_den_gefundenen_Netzen_mit_Rand_und_echten_Kanalnummern()
    {
        var axis = ChannelMap.Axis("5 GHz", new[] { Net("5 GHz", 5180, 80), Net("5 GHz", 5500) });
        Assert.True(axis.FromMhz <= 5180 && axis.FromMhz >= 5160);   // nie weiter links als der Kanalbeginn von 5 GHz
        Assert.True(axis.ToMhz >= 5540);
        Assert.Contains(axis.Ticks, t => t == (36, 5180.0));
        Assert.Contains(axis.Ticks, t => t == (100, 5500.0));
    }

    [Fact]
    public void Axis_ohne_Netze_ist_nicht_leer_und_Breite_hat_Rueckfall()
    {
        Assert.True(ChannelMap.Axis("5 GHz", []).ToMhz - ChannelMap.Axis("5 GHz", []).FromMhz >= 120);
        Assert.Equal(20, ChannelMap.WidthMhz(Net("5 GHz", 5180) with { Extra = null }));
        Assert.Equal(80, ChannelMap.WidthMhz(Net("5 GHz", 5180, 80)));
        Assert.Equal("5 GHz", ChannelMap.BandOf(5500));
        Assert.Equal("6 GHz", ChannelMap.BandOf(6000));
        Assert.Equal("", ChannelMap.BandOf(900));
    }
}
