// Tests für die Grafik „Signalstärke je Gerät“: Höhenskala, Filter, Reihenfolge und Begrenzung.
using SystemMonitor.Domain;
using Xunit;

namespace SystemMonitor.Tests;

/// <summary>Tests für <see cref="DeviceBars"/>.</summary>
public class DeviceBarsTests
{
    private static BluetoothDevice Dev(string name, int? dbm, bool paired = false, bool connected = false, string address = "") =>
        new(address.Length > 0 ? address : "AA:00:00:00:00:" + name.Length.ToString("X2") + dbm, name, paired, connected, "Low Energy", dbm);

    [Theory]
    [InlineData(-20, 100)]
    [InlineData(-60, 50)]
    [InlineData(-100, 0)]
    [InlineData(-10, 100)]   // stärker als die Skala: oben begrenzt
    [InlineData(-120, 0)]    // schwächer als die Skala: unten begrenzt
    public void Hoehe_aus_dBm(int dbm, int percent) => Assert.Equal(percent, DeviceBars.Percent(dbm));

    [Fact]
    // Geräte ohne Signal fehlen; stärkstes zuerst; bei gleichem Signal nach Name.
    public void Reihenfolge_und_ohne_Signal()
    {
        var list = DeviceBars.Select([Dev("Zebra", -70), Dev("Anton", -70), Dev("Nah", -40), Dev("Stumm", null)], 0);
        Assert.Equal(["Nah", "Anton", "Zebra"], list.Select(d => d.Name));
    }

    [Fact]
    // Ein Wert ab 0 dBm (z. B. 3 bei einem klassischen, gekoppelten Gerät) ist kein Empfangspegel und fehlt.
    public void Ungueltiger_Pegel_fehlt()
    {
        var list = DeviceBars.Select([Dev("G2", 3), Dev("Null", 0), Dev("Maus", -50)], 0);
        Assert.Equal(["Maus"], list.Select(d => d.Name));
    }

    [Fact]
    public void Filter_Namen_und_gekoppelt()
    {
        var all = new[] { Dev("Maus", -50, paired: true), Dev("", -60), Dev("Fremd", -70), Dev("Kopfhörer", -80, connected: true) };
        Assert.Equal(3, DeviceBars.Select(all, 1).Count);
        Assert.Equal(["Maus", "Kopfhörer"], DeviceBars.Select(all, 2).Select(d => d.Name));
        Assert.Equal(4, DeviceBars.Select(all, 0).Count);
    }

    [Fact]
    public void Hoechstzahl_wird_eingehalten()
    {
        var many = Enumerable.Range(0, 40).Select(i => Dev("G" + i, -30 - i, address: "AA:00:00:00:00:" + i.ToString("X2")));
        var list = DeviceBars.Select(many, 0);
        Assert.Equal(DeviceBars.MaxDevices, list.Count);
        Assert.Equal(-30, list[0].SignalDbm);
    }
}
