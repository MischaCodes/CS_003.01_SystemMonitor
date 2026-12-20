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

// Tests für die Einzelheiten, die beim Klick auf ein gefundenes Gerät erscheinen.

/// <summary>Tests für <see cref="ScanDetails"/> und die zugehörigen Umrechnungen.</summary>
public class ScanDetailsTests
{
    private static WifiNetwork Ap(string ssid, string bssid, int channel, string band, int dbm) =>
        new(ssid, bssid, channel, band, dbm, Wireless.PercentFromDbm(dbm), "802.11ax (WLAN 6)", "WPA2-Personal", 2437, 100, TimeSpan.FromHours(30));

    // Kanalbelegung: im 2,4-GHz-Band zählen Nachbarkanäle mit, im 5-GHz-Band nur derselbe Kanal.
    [Fact]
    public void Kanalbelegung_ZaehltNachbarn()
    {
        var me = Ap("A", "1", 6, "2,4 GHz", -50);
        var all = new[]
        {
            me, Ap("B", "2", 6, "2,4 GHz", -60), Ap("C", "3", 8, "2,4 GHz", -70),
            Ap("D", "4", 11, "2,4 GHz", -70), Ap("E", "5", 6, "5 GHz", -70)
        };
        Assert.Equal((1, 1), Wireless.ChannelLoad(me, all));
        var five = Ap("E", "5", 36, "5 GHz", -70);
        Assert.Equal((0, 0), Wireless.ChannelLoad(five, new[] { five, Ap("F", "6", 40, "5 GHz", -60) }));
    }

    // Der WLAN-Text nennt Verbindung, Signalurteil, Laufzeit und die weiteren Zugangspunkte desselben Netzes.
    [Fact]
    public void Wlan_Details_EnthaltenWesentliches()
    {
        var a = Ap("Heim", "AA", 6, "2,4 GHz", -52);
        var b = Ap("Heim", "BB", 100, "5 GHz", -80);
        var text = ScanDetails.Wifi(a, new[] { a, b }, "Heim");
        var one = ScanDetails.Wifi(a with { Extra = new WifiExtras(80, 1, 5, "", false, false, false, "", "", "", "", "", "", 0) }, new[] { a }, "");
        Assert.Contains("Auslastung: 1 verbundenes Gerät, Kanal zu 5 %", one);
        Assert.Contains("mit diesem PC verbunden", text);
        Assert.Contains("sehr gut", text);
        Assert.Contains("1 Tage 6 Std.", text);
        Assert.Contains("5 GHz Kanal 100, -80 dBm", text);
    }

    // Ein offenes oder schwaches Netz bekommt einen Hinweis.
    [Fact]
    public void Wlan_Details_WarnenBeiSchwachemSignal()
    {
        var weak = Ap("Fern", "CC", 1, "2,4 GHz", -85);
        Assert.Contains("Signal ist schwach", ScanDetails.Wifi(weak, new[] { weak }, ""));
    }

    // Beim Bluetooth-Gerät erscheinen nur die Angaben, die Windows tatsächlich kennt.
    [Fact]
    public void Bluetooth_Details_LassenUnbekanntesWeg()
    {
        var minimal = new BluetoothDevice("AA:BB", "", false, false, "Low Energy", null);
        var text = ScanDetails.Bluetooth(minimal);
        Assert.Contains("sendet keinen Namen", text);
        Assert.DoesNotContain("Signal:", text);
        Assert.DoesNotContain("Hersteller", text);

        var full = new BluetoothDevice("AA:BB", "Kopfhörer", true, true, "Klassisch", -55, "Audio/Video", "Acme", "X1", true, null);
        var all = ScanDetails.Bluetooth(full);
        Assert.Contains("verbunden", all);
        Assert.Contains("nah (etwa 1–3 m)", all);
        Assert.Contains("Hersteller: Acme", all);
        Assert.Contains("Koppelbar: ja", all);
        Assert.DoesNotContain("Nimmt Verbindungen an", all);
        var le = new BluetoothDevice("AA:BB", "Sensor", false, false, "Low Energy", -90, "", "", "", null, true);
        Assert.Contains("Nimmt Verbindungen an: ja", ScanDetails.Bluetooth(le));
        var classicWithFlag = full with { Connectable = false };
        Assert.DoesNotContain("Nimmt Verbindungen an", ScanDetails.Bluetooth(classicWithFlag));
    }

    // Laufzeit und Geräteklasse werden lesbar umgesetzt.
    [Theory]
    [InlineData(4, "Audio/Video (Kopfhörer, Lautsprecher, Freisprecheinrichtung)")]
    [InlineData(5, "Peripherie (Maus, Tastatur, Controller)")]
    [InlineData(31, "")]
    public void Geraeteklasse(int major, string expected) => Assert.Equal(expected, Wireless.BluetoothClass(major));

    [Fact]
    public void Laufzeit_Formatierung()
    {
        Assert.Equal("3 Tage 4 Std.", Wireless.Duration(TimeSpan.FromHours(76)));
        Assert.Equal("5 Std. 12 Min.", Wireless.Duration(new TimeSpan(5, 12, 0)));
        Assert.Equal("7 Min.", Wireless.Duration(TimeSpan.FromMinutes(7)));
    }
}
