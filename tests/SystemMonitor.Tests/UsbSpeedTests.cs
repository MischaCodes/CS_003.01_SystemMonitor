using SystemMonitor.Domain;
using Xunit;

namespace SystemMonitor.Tests;

public class UsbSpeedTests
{
    [Theory]
    [InlineData(0, "USB 1.x · 1,5 Mbit/s")]
    [InlineData(1, "USB 1.1 · 12 Mbit/s")]
    [InlineData(2, "USB 2.0 · 480 Mbit/s")]
    [InlineData(3, "USB 3.0 · 5 Gbit/s")]
    public void Grundangabe_wird_benannt(int speed, string expected) =>
        Assert.Equal(expected, UsbSpeeds.Describe(speed, null)!.Short);

    [Fact]
    public void Unbekannte_Angabe_liefert_null() => Assert.Null(UsbSpeeds.Describe(9, null));

    [Fact]
    public void SuperSpeed_Plus_wird_ueber_die_Zusatzangabe_erkannt()
    {
        var plus = UsbSpeeds.Describe(3, 0b0111);   // läuft SS, SS+, kann SS
        Assert.Equal("USB 3.1+ · ab 10 Gbit/s", plus!.Short);
        Assert.Equal("", plus.Hint);
    }

    [Fact]
    public void Hinweis_wenn_USB3_Geraet_nur_mit_USB2_laeuft()
    {
        var slow = UsbSpeeds.Describe(2, 0b0010);   // kann SuperSpeed, läuft nicht damit
        Assert.Contains("kann USB 3", slow!.Hint);
        Assert.Equal("", UsbSpeeds.Describe(2, 0)!.Hint);   // reines USB-2-Gerät: kein Hinweis
    }

    [Fact]
    public void Zusatzangabe_korrigiert_die_Grundangabe_wenn_das_Geraet_mit_SuperSpeed_laeuft()
    {
        // Der Hub meldet SuperSpeed-Geräte in der Grundangabe als „High Speed“.
        Assert.Equal("USB 3.0 · 5 Gbit/s", UsbSpeeds.Describe(2, 0b0011)!.Short);
    }

    [Fact]
    public void Hubs_bekommen_keinen_Schneller_koennte_Hinweis()
    {
        Assert.Equal("", UsbSpeeds.Describe(2, 0b0010, isHub: true)!.Hint);
        Assert.Contains("kann USB 3", UsbSpeeds.Describe(2, 0b0010, isHub: false)!.Hint);
    }

    [Fact]
    public void Hinweis_wenn_10_Gbit_Geraet_nur_mit_5_laeuft()
    {
        var slower = UsbSpeeds.Describe(3, 0b1011);   // läuft SS, kann SS und SS+, läuft nicht mit SS+
        Assert.Contains("10 Gbit/s", slower!.Hint);
    }
}
