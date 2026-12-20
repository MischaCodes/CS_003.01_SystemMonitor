using SystemMonitor.Domain;
using Xunit;

namespace SystemMonitor.Tests;

public class ScanHistoryTests
{
    private static readonly DateTime T0 = new(2026, 12, 20, 14, 0, 0);

    [Fact]
    public void Erster_Lauf_ist_nie_neu_und_zaehlt_Sichtungen()
    {
        var h = new ScanHistory();
        h.Record(T0, new[] { ("a", (int?)-50) });
        var s = h.Get("a")!;
        Assert.False(s.IsNew);          // nichts zum Vergleichen: alles ist „schon da“
        Assert.Equal(1, s.SeenRuns);
        Assert.Equal(T0, s.FirstSeen);
        Assert.True(s.Present);
    }

    [Fact]
    public void Spaeter_auftauchende_Schluessel_sind_neu_und_bekommen_Luecken_davor()
    {
        var h = new ScanHistory();
        h.Record(T0, new[] { ("a", (int?)-50) });
        h.Record(T0.AddSeconds(30), new[] { ("a", (int?)-52), ("b", (int?)-70) });
        Assert.True(h.Get("b")!.IsNew);
        Assert.Equal(new int?[] { null, -70 }, h.Series("b"));
        h.Record(T0.AddSeconds(60), new[] { ("a", (int?)-51), ("b", (int?)-71) });
        Assert.False(h.Get("b")!.IsNew);
        Assert.Equal(2, h.Get("b")!.SeenRuns);
        Assert.Equal(2, h.Get("b")!.RunsSinceFirst);
    }

    [Fact]
    public void Verschwundene_bekommen_Luecken_und_Present_false()
    {
        var h = new ScanHistory();
        h.Record(T0, new[] { ("a", (int?)-50), ("b", (int?)-60) });
        h.Record(T0.AddSeconds(30), new[] { ("a", (int?)-50) });
        var b = h.Get("b")!;
        Assert.False(b.Present);
        Assert.Equal(1, b.SeenRuns);
        Assert.Equal(2, b.RunsSinceFirst);
        Assert.Equal(T0, b.LastSeen);
        Assert.Equal(new int?[] { -60, null }, h.Series("b"));
        Assert.Equal("seit 14:00:00 (1/2)", b.Text);
    }

    [Fact]
    public void Messreihe_ist_auf_MaxRuns_begrenzt_und_doppelte_Schluessel_zaehlen_einmal()
    {
        var h = new ScanHistory();
        for (var i = 0; i < ScanHistory.MaxRuns + 20; i++)
        {
            h.Record(T0.AddSeconds(i), new[] { ("a", (int?)-i), ("a", (int?)-99) });
        }
        Assert.Equal(ScanHistory.MaxRuns, h.Series("a").Count);
        Assert.Equal(-(ScanHistory.MaxRuns + 19), h.Series("a")[^1]);
        Assert.Empty(h.Series("unbekannt"));
        Assert.Null(h.Get("unbekannt"));
    }

    [Fact]
    public void Clear_vergisst_alles()
    {
        var h = new ScanHistory();
        h.Record(T0, new[] { ("a", (int?)1) });
        h.Clear();
        Assert.Equal(0, h.Runs);
        Assert.Null(h.Get("a"));
    }

    [Fact]
    public void Roaming_beschreibt_Wechsel_und_ignoriert_Gleichstand()
    {
        var scan = new[]
        {
            new WifiNetwork("Haus", "3C:BB:CC:00:00:01", 36, "5 GHz", -55, 90, "802.11ax (WLAN 6)", "WPA2-Personal"),
            new WifiNetwork("Haus", "3C:BB:CC:00:00:02", 6, "2,4 GHz", -60, 80, "802.11n (WLAN 4)", "WPA2-Personal"),
        };
        var vendors = new OuiTable(new[] { "3CBBCC\tTestbau" });
        var a = new WlanState("Adapter", true, "Haus", 80, 100, 100, "3C:BB:CC:00:00:01");
        var b = a with { Bssid = "3C:BB:CC:00:00:02", SignalPercent = 70 };

        var text = ScanChanges.Roaming(a, b, scan, vendors);
        Assert.NotNull(text);
        Assert.Contains("Zugangspunkt gewechselt („Haus“)", text);
        Assert.Contains("5 GHz, Kanal 36, Testbau", text);
        Assert.Contains("2,4 GHz, Kanal 6", text);
        Assert.Null(ScanChanges.Roaming(a, a, scan, vendors));
        Assert.Null(ScanChanges.Roaming(a, a with { Connected = false }, scan, vendors));
        Assert.Null(ScanChanges.Roaming(null, b, scan, vendors));
        Assert.Contains("Netz gewechselt", ScanChanges.Roaming(a, b with { Ssid = "Andere" }, scan));
    }

    [Fact]
    public void WifiDetails_zeigen_Hersteller_Sichtung_und_eigene_Verbindung()
    {
        var net = new WifiNetwork("Haus", "3C:BB:CC:00:00:01", 36, "5 GHz", -55, 90, "802.11ax (WLAN 6)", "WPA2-Personal");
        var h = new ScanHistory();
        h.Record(T0, new[] { (net.Bssid, (int?)-55) });
        h.Record(T0.AddSeconds(30), new[] { (net.Bssid, (int?)-55) });
        var text = ScanDetails.Wifi(net, new[] { net }, "Haus", h.Get(net.Bssid), net.Bssid, new OuiTable(new[] { "3CBBCC\tTestbau" }));
        Assert.Contains("Hersteller laut Adresse: Testbau", text);
        Assert.Contains("mit DIESEM Zugangspunkt", text);
        Assert.Contains("seit 14:00:00 in 2 von 2 Läufen", text);
    }
}

public class BluetoothDetailsTests
{
    private static readonly DateTime T0 = new(2026, 12, 20, 15, 0, 0);

    [Fact]
    public void Details_zeigen_Akku_Sichtung_und_Funkchip_bei_oeffentlicher_Adresse()
    {
        var device = new BluetoothDevice("3C:BB:CC:00:00:09", "Kopfhörer", true, true, "Klassisch", -60, BatteryPercent: 80);
        var h = new ScanHistory();
        h.Record(T0, new[] { (Wireless.BluetoothKey(device), device.SignalDbm) });
        h.Record(T0.AddSeconds(30), new[] { (Wireless.BluetoothKey(device), device.SignalDbm) });
        var text = ScanDetails.Bluetooth(device, h.Get(Wireless.BluetoothKey(device)), new OuiTable(new[] { "3CBBCC\tTestbau" }));
        Assert.Contains("Akku: 80 %", text);
        Assert.Contains("Gesehen: seit 15:00:00 in 2 von 2 Läufen", text);
        Assert.Contains("Funkchips laut Adresse: Testbau", text);
    }

    [Fact]
    public void Zufallsadressen_verraten_keinen_Hersteller_und_Schluessel_trennt_die_Art()
    {
        var advert = new BluetoothAdvert("Zufällig", null, 1, -70, -70, null, "", [], "", "", "", "");
        var random = new BluetoothDevice("3C:BB:CC:00:00:09", "", false, false, "Low Energy", -70, Advert: advert);
        Assert.DoesNotContain("Funkchips", ScanDetails.Bluetooth(random, null, new OuiTable(new[] { "3CBBCC\tTestbau" })));
        Assert.NotEqual(Wireless.BluetoothKey(random), Wireless.BluetoothKey(random with { Kind = "Klassisch" }));
        Assert.DoesNotContain("Akku", ScanDetails.Bluetooth(random));
    }
}
