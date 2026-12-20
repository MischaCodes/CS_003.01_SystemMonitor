using SystemMonitor.Domain;
using Xunit;

namespace SystemMonitor.Tests;

// Tests für die Umrechnungen der Scanner (WLAN-Kanal, Standard, Verschlüsselung, Adressen).

/// <summary>Tests für <see cref="Wireless"/>.</summary>
public class WirelessTests
{
    // Kanalnummer aus der Mittenfrequenz in allen drei Bändern; Ungültiges ergibt 0.
    [Theory]
    [InlineData(2412000, 1)]
    [InlineData(2437000, 6)]
    [InlineData(2472000, 13)]
    [InlineData(2484000, 14)]
    [InlineData(5180000, 36)]
    [InlineData(5745000, 149)]
    [InlineData(5955000, 1)]
    [InlineData(6415000, 93)]
    [InlineData(1000000, 0)]
    public void Kanal_AusFrequenz(long khz, int expected) => Assert.Equal(expected, Wireless.Channel(khz));

    // Das Band ergibt sich aus der Frequenz.
    [Theory]
    [InlineData(2437000, "2,4 GHz")]
    [InlineData(5180000, "5 GHz")]
    [InlineData(6415000, "6 GHz")]
    public void Band_AusFrequenz(long khz, string expected) => Assert.Equal(expected, Wireless.Band(khz));

    // Standard aus dem PHY-Typ; unbekannte Codes bleiben „unbekannt“.
    [Theory]
    [InlineData(10, "802.11ax (WLAN 6)")]
    [InlineData(8, "802.11ac (WLAN 5)")]
    [InlineData(99, "unbekannt")]
    public void Standard_AusPhyTyp(int phy, string expected) => Assert.Equal(expected, Wireless.Standard(phy));

    // Offene Netze erkennt man an fehlender Sicherheit; sonst zählt das Verfahren.
    [Theory]
    [InlineData(1, false, "Offen")]
    [InlineData(7, true, "WPA2-Personal")]
    [InlineData(9, true, "WPA3-Personal")]
    [InlineData(6, true, "WPA2-Enterprise")]
    public void Sicherheit_AusVerfahren(int auth, bool enabled, string expected) =>
        Assert.Equal(expected, Wireless.Security(auth, enabled));

    // Adressen werden als sechs Hexpaare mit Doppelpunkt geschrieben.
    [Fact]
    public void Adressen_AlsText()
    {
        Assert.Equal("AA:BB:0C:DD:EE:01", Wireless.Address(new byte[] { 0xAA, 0xBB, 0x0C, 0xDD, 0xEE, 0x01 }));
        Assert.Equal("00:1A:2B:3C:4D:5E", Wireless.BluetoothAddress(0x001A2B3C4D5E));
    }

    // Qualität in Prozent aus dBm, begrenzt auf 0–100.
    [Theory]
    [InlineData(-30, 100)]
    [InlineData(-50, 100)]
    [InlineData(-75, 50)]
    [InlineData(-100, 0)]
    [InlineData(-120, 0)]
    public void Prozent_AusDbm(int dbm, int expected) => Assert.Equal(expected, Wireless.PercentFromDbm(dbm));
}

// Tests für die Erkennung von Änderungen bei den gekoppelten Bluetooth-Geräten.

/// <summary>Tests für <see cref="BluetoothChanges"/>.</summary>
public class BluetoothChangesTests
{
    private static BluetoothDevice Dev(string address, string name, bool connected) =>
        new(address, name, true, connected, "Klassisch", null);

    // Neues, verschwundenes sowie verbundenes und getrenntes Gerät werden einzeln beschrieben.
    [Fact]
    public void Aenderungen_WerdenBeschrieben()
    {
        var before = new[] { Dev("A", "Kopfhörer", false), Dev("B", "Maus", true), Dev("C", "Alt", false) };
        var after = new[] { Dev("A", "Kopfhörer", true), Dev("B", "Maus", false), Dev("D", "", false) };
        var texts = BluetoothChanges.Describe(before, after);
        Assert.Equal(
            new[] { "Gekoppelt: D", "Entkoppelt: Alt", "Verbunden: Kopfhörer", "Getrennt: Maus" },
            texts);
    }

    // Ohne Änderung gibt es keine Ereignisse.
    [Fact]
    public void KeineAenderung_KeineEreignisse()
    {
        var same = new[] { Dev("A", "Kopfhörer", true) };
        Assert.Empty(BluetoothChanges.Describe(same, same));
    }
}
