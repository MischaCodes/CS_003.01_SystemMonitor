using SystemMonitor.Domain;
using Xunit;

namespace SystemMonitor.Tests;

// Tests für den CSV-Export der Scanner.

/// <summary>Tests für <see cref="CsvExport"/>.</summary>
public class CsvExportTests
{
    private static readonly DateTime Time = new(2026, 12, 20, 14, 30, 0);

    // Trenner, Anführungszeichen und Zeilenumbrüche werden maskiert.
    [Theory]
    [InlineData("einfach", "einfach")]
    [InlineData("a;b", "\"a;b\"")]
    [InlineData("sag \"hallo\"", "\"sag \"\"hallo\"\"\"")]
    [InlineData("zwei\nZeilen", "\"zwei\nZeilen\"")]
    [InlineData("", "")]
    public void Zellen_Maskierung(string value, string expected) => Assert.Equal(expected, CsvExport.Cell(value));

    // Namen, die wie Formeln beginnen, werden entschärft; echte Zahlen bleiben Zahlen.
    [Theory]
    [InlineData("=HYPERLINK(\"x\")", "\"'=HYPERLINK(\"\"x\"\")\"")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("+49 123", "'+49 123")]
    [InlineData("-Netz", "'-Netz")]
    [InlineData("-52", "-52")]
    public void Zellen_Formelschutz(string value, string expected) => Assert.Equal(expected, CsvExport.Cell(value));

    // WLAN: Kopfzeile plus eine Zeile je Zugangspunkt; fehlende Zusatzangaben bleiben leer, Zahlen unlokalisiert.
    [Fact]
    public void Wlan_Zeilen()
    {
        var plain = new WifiNetwork("Heim", "AA:BB", 6, "2,4 GHz", -52, 96, "802.11ax (WLAN 6)", "WPA2-Personal");
        var rich = plain with
        {
            Ssid = "=Boese;", FrequencyMhz = 2437, BeaconMs = 100, Uptime = TimeSpan.FromHours(30),
            Extra = new WifiExtras(40, 3, 10, "DE", true, false, true, "PSK", "CCMP (AES)", "nein", "Acme", "X1", "", 4)
        };
        var lines = CsvExport.Wifi(new[] { plain, rich }, Time).TrimEnd().Split(Environment.NewLine);
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("Zeit;Netzwerk;BSSID;Kanal;Band;", lines[0]);
        Assert.Equal(lines[0].Split(';').Length, lines[1].Split(';').Length);
        Assert.StartsWith("2026-12-20 14:30:00;Heim;AA:BB;6;2,4 GHz;0;;-52;96;", lines[1]);
        Assert.Contains("\"'=Boese;\"", lines[2]);
        Assert.Contains(";2437;40;-52;", lines[2]);
        Assert.EndsWith(";Acme;X1;100;30;", lines[2]);
    }

    // Bluetooth: Zusatzangaben aus den Sendepaketen erscheinen, fehlende bleiben leer; Dienste stehen in einer Zelle.
    [Fact]
    public void Bluetooth_Zeilen()
    {
        var advert = new BluetoothAdvert("Zufällig", 4, 15, -82, -73, 0x004C, "Apple", new[] { "Akku", "Eingabegerät (HID)" }, "verbindbar", "", "iBeacon", "1005");
        var full = new BluetoothDevice("AA:BB", "Kopfhörer", false, false, "Low Energy", -77, "Audio/Video", "", "", true, true, advert);
        var bare = new BluetoothDevice("CC:DD", "", true, true, "Klassisch", null);
        var lines = CsvExport.Bluetooth(new[] { full, bare }, Time).TrimEnd().Split(Environment.NewLine);
        Assert.Equal(3, lines.Length);
        Assert.Equal(lines[0].Split(';').Length, lines[2].Split(';').Length);
        Assert.Contains(";Apple;0x004C;Audio/Video;nein;nein;ja;ja;Zufällig;4;15;-82;-73;", lines[1]);
        Assert.Contains(";Akku, Eingabegerät (HID);verbindbar;iBeacon;1005", lines[1]);
        Assert.StartsWith("2026-12-20 14:30:00;;CC:DD;Klassisch;;", lines[2]);
    }
}
