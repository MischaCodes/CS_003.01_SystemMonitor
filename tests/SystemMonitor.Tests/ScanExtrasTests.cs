using System.Text;
using SystemMonitor.Domain;
using Xunit;

namespace SystemMonitor.Tests;

// Tests für die Auswertung der Kennungsdaten von Zugangspunkten (selbst gebaute Elementblöcke),
// die Hersteller- und Dienstnamen bei Bluetooth und die Ereignistexte der Scanner.

/// <summary>Tests für <see cref="WifiInfoElements"/>, <see cref="BluetoothNames"/> und <see cref="ScanChanges"/>.</summary>
public class ScanExtrasTests
{
    /// <summary>Baut ein Element: Kennung, Länge, Daten.</summary>
    private static byte[] Element(byte id, params byte[] data) => new[] { id, (byte)data.Length }.Concat(data).ToArray();

    private static byte[] Block(params byte[][] elements) => elements.SelectMany(e => e).ToArray();

    // Land, Auslastung, Roaming-Funktionen und Breite werden aus den Elementen gelesen.
    [Fact]
    public void Elemente_Land_Auslastung_Roaming_Breite()
    {
        var htOperation = new byte[22];
        htOperation[0] = 6;
        htOperation[1] = 0x05;   // Bit 2: breiter Kanal
        var block = Block(
            Element(7, (byte)'D', (byte)'E', (byte)' ', 1, 13, 20),
            Element(11, 12, 0, 26, 0, 0),
            Element(61, htOperation),
            Element(192, 1, 42, 0, 0, 0),
            Element(54, 0, 0, 0),
            Element(70, 0, 0, 0, 0, 0),
            Element(127, 0, 0, 0x08));
        var x = WifiInfoElements.Parse(block);
        Assert.Equal("DE", x.Country);
        Assert.Equal(12, x.Stations);
        Assert.Equal(10, x.UtilizationPercent);   // 26 von 255
        Assert.Equal(80, x.ChannelWidthMhz);
        Assert.True(x.Roaming11k);
        Assert.True(x.Roaming11v);
        Assert.True(x.Roaming11r);
    }

    // Ohne VHT-Element entscheidet das HT-Element: 40 MHz, sonst 20 MHz.
    [Theory]
    [InlineData(0x05, 40)]
    [InlineData(0x01, 20)]
    public void Breite_AusHt(byte flags, int expected)
    {
        var ht = new byte[22];
        ht[1] = flags;
        Assert.Equal(expected, WifiInfoElements.Parse(Element(61, ht)).ChannelWidthMhz);
    }

    // WPA2-Personal: PSK mit CCMP und erforderlichem PMF; WPA3: SAE.
    [Fact]
    public void Rsn_Verfahren_Verschluesselung_Pmf()
    {
        byte[] rsn =
        {
            1, 0, 0x00, 0x0F, 0xAC, 4,
            1, 0, 0x00, 0x0F, 0xAC, 4,
            2, 0, 0x00, 0x0F, 0xAC, 2, 0x00, 0x0F, 0xAC, 8,
            0xC0, 0
        };
        var x = WifiInfoElements.Parse(Element(48, rsn));
        Assert.Equal("PSK, SAE (WPA3)", x.KeyManagement);
        Assert.Equal("CCMP (AES)", x.Cipher);
        Assert.Equal("erforderlich", x.Pmf);
    }

    // Hersteller und Modell stehen in den WPS-Angaben (herstellerspezifisches Element).
    [Fact]
    public void Wps_Hersteller_Modell()
    {
        var data = new List<byte> { 0x00, 0x50, 0xF2, 0x04 };
        data.AddRange(new byte[] { 0x10, 0x21, 0x00, 0x04 });
        data.AddRange(Encoding.ASCII.GetBytes("Acme"));
        data.AddRange(new byte[] { 0x10, 0x23, 0x00, 0x02 });
        data.AddRange(Encoding.ASCII.GetBytes("X1"));
        var x = WifiInfoElements.Parse(Element(221, data.ToArray()));
        Assert.Equal("Acme", x.WpsMaker);
        Assert.Equal("X1", x.WpsModel);
    }

    // Datenströme aus HT- und VHT-Fähigkeiten; der größere Wert zählt.
    [Fact]
    public void Datenstroeme_AusHtUndVht()
    {
        var ht = new byte[26];
        ht[3] = 0xFF;
        ht[4] = 0xFF;
        var vht = new byte[12];
        vht[4] = 0xFA;   // Ströme 1 und 2 unterstützt, übrige „3 = nein“
        vht[5] = 0xFF;
        Assert.Equal(2, WifiInfoElements.Parse(Block(Element(45, ht), Element(191, vht))).Streams);
    }

    // Kaputte oder abgeschnittene Daten führen nicht zum Absturz.
    [Fact]
    public void KaputteDaten_WerdenUebergangen()
    {
        var x = WifiInfoElements.Parse(new byte[] { 48, 200, 1, 2, 3 });   // Länge größer als der Rest
        Assert.Equal("", x.KeyManagement);
        Assert.Equal(0, x.ChannelWidthMhz);
        Assert.Equal("", WifiInfoElements.Parse(ReadOnlySpan<byte>.Empty).Country);
    }

    // Hersteller-Kennungen und Dienste bekommen Namen; Unbekanntes bleibt als Kennung sichtbar.
    [Fact]
    public void Bluetooth_Namen()
    {
        Assert.Equal("Apple", BluetoothNames.Company(0x004C));
        Assert.Equal("", BluetoothNames.Company(0xFFFF));
        Assert.Equal("0x004C", BluetoothNames.CompanyHex(0x4C));
        Assert.Equal("Akku", BluetoothNames.Service(Guid.Parse("0000180f-0000-1000-8000-00805f9b34fb")));
        Assert.Equal("0xFEE0", BluetoothNames.Service(Guid.Parse("0000fee0-0000-1000-8000-00805f9b34fb")));
        Assert.Equal("6e400001-b5a3-f393-e0a9-e50e24dcca9e", BluetoothNames.Service(Guid.Parse("6e400001-b5a3-f393-e0a9-e50e24dcca9e")));
        Assert.Equal("Eingabegerät (Maus, Tastatur, Controller)", BluetoothNames.Appearance(15));
    }

    private static WifiNetwork Ap(string ssid, string bssid) => new(ssid, bssid, 6, "2,4 GHz", -50, 100, "802.11ax (WLAN 6)", "WPA2-Personal");

    // Beim ersten Lauf ist alles „gefunden“; später kommen Neue und Verschwundene einzeln dazu.
    [Fact]
    public void Wlan_Ereignisse()
    {
        var first = ScanChanges.Wifi(null, new[] { Ap("Heim", "A"), Ap("Heim", "B") });
        Assert.Equal(3, first.Count);
        Assert.StartsWith("Suche abgeschlossen: 2 Zugangspunkte in 1 Netzen", first[0]);
        Assert.StartsWith("Netz gefunden: Heim", first[1]);

        var second = ScanChanges.Wifi(new[] { Ap("Heim", "A"), Ap("Heim", "B") }, new[] { Ap("Heim", "A"), Ap("Gast", "C") });
        Assert.Contains(second, t => t.StartsWith("Netz gefunden: Gast"));
        Assert.Contains(second, t => t.StartsWith("Netz nicht mehr gefunden: Heim"));
        Assert.Equal(3, second.Count);
    }

    private static BluetoothDevice Bt(string address, string name) => new(address, name, false, false, "Low Energy", -70);

    // Geräte ohne Namen werden nur gezählt, damit wechselnde Adressen das Protokoll nicht fluten.
    [Fact]
    public void Bluetooth_Ereignisse_OhneNamenNurGezaehlt()
    {
        var texts = ScanChanges.Bluetooth(null, new[] { Bt("A", "Kopfhörer"), Bt("B", ""), Bt("C", "") });
        Assert.Equal(2, texts.Count);
        Assert.Contains("3 Geräte gefunden, davon 1 mit Namen und 2 ohne Namen", texts[0]);
        Assert.StartsWith("Gerät gefunden: Kopfhörer", texts[1]);

        var later = ScanChanges.Bluetooth(new[] { Bt("A", "Kopfhörer"), Bt("B", "") }, new[] { Bt("D", "") });
        Assert.Contains(later, t => t.StartsWith("Gerät nicht mehr gefunden: Kopfhörer"));
        Assert.Equal(2, later.Count);
    }
}
