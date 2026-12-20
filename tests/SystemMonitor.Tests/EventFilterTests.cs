using SystemMonitor.Domain;
using Xunit;

namespace SystemMonitor.Tests;

public class EventFilterTests
{
    private static readonly MonitorEvent Wlan = new(new DateTime(2026, 12, 20, 15, 0, 0), "WLAN", OsiLayer.PhysicalLink, "Funkverbindung verloren (kein WLAN verbunden)");
    private static readonly MonitorEvent Usb = new(new DateTime(2026, 12, 20, 15, 1, 0), "USB", OsiLayer.None, "Angesteckt: USB-Massenspeichergerät");

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("", "", true)]
    [InlineData("Alle Bereiche", "  ", true)]
    [InlineData("WLAN", null, true)]
    [InlineData("USB", null, false)]
    [InlineData("Alle Bereiche", "funkverbindung", true)]
    [InlineData("Alle Bereiche", "verloren wlan", true)]      // mehrere Wörter: alle müssen vorkommen, Reihenfolge egal
    [InlineData("Alle Bereiche", "verloren usb", false)]
    [InlineData("WLAN", "physicallink", true)]                // auch die Schicht ist durchsuchbar
    [InlineData("wlan", null, false)]                         // Bereich wird exakt verglichen
    public void Filter_prueft_Bereich_und_Suchwoerter(string? source, string? search, bool expected) =>
        Assert.Equal(expected, EventFilter.Matches(Wlan, source, search));

    [Fact]
    public void Suche_findet_Text_anderer_Ereignisse_nicht()
    {
        Assert.True(EventFilter.Matches(Usb, EventFilter.AllSources, "angesteckt"));
        Assert.False(EventFilter.Matches(Wlan, EventFilter.AllSources, "angesteckt"));
    }
}
