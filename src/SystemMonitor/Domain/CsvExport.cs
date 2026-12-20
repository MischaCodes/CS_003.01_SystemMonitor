using System.Globalization;
using System.Text;

namespace SystemMonitor.Domain;

/// <summary>
/// Wandelt Scanner-Ergebnisse in CSV-Text um: Semikolon als Trenner (so öffnet deutsches Excel die Datei direkt),
/// Zahlen mit Dezimalpunkt unlokalisiert, Zeit als „2026-12-20 14:30:00“. Rein rechnerisch, ohne Dateizugriff.
/// </summary>
public static class CsvExport
{
    /// <summary>Spaltentrenner.</summary>
    public const char Separator = ';';

    private static readonly string[] WifiHeader =
    [
        "Zeit", "Netzwerk", "BSSID", "Kanal", "Band", "Frequenz MHz", "Breite MHz", "Signal dBm", "Signal %", "Standard",
        "Sicherheit", "Anmeldung", "Verschlüsselung", "PMF", "Verbundene Geräte", "Kanalauslastung %", "Datenströme",
        "Roaming 802.11k", "Roaming 802.11v", "Roaming 802.11r", "Land", "WPS Hersteller", "WPS Modell", "Kennungssignal ms", "Laufzeit Stunden",
        "Hersteller (laut Adresse)"
    ];

    private static readonly string[] BluetoothHeader =
    [
        "Zeit", "Name", "Adresse", "Art", "Signal dBm", "Hersteller", "Hersteller-Kennung", "Klasse", "Gekoppelt", "Verbunden",
        "Koppelbar", "Verbindbar", "Adressart", "Sendeleistung dBm", "Sendepakete", "Signal min dBm", "Signal max dBm",
        "Dienste", "Sendeart", "Bake", "Herstellerdaten"
    ];

    /// <summary>CSV der WLAN-Suche, eine Zeile je Zugangspunkt.</summary>
    /// <param name="networks">Die gefundenen Zugangspunkte.</param>
    /// <param name="time">Zeitpunkt der Suche; steht in jeder Zeile.</param>
    public static string Wifi(IEnumerable<WifiNetwork> networks, DateTime time, OuiTable? vendors = null)
    {
        var stamp = Time(time);
        var rows = networks.Select(n =>
        {
            var x = n.Extra;
            return new[]
            {
                stamp, n.Ssid, n.Bssid, Num(n.Channel), n.Band, Num(n.FrequencyMhz), x is { ChannelWidthMhz: > 0 } ? Num(x.ChannelWidthMhz) : "",
                Num(n.SignalDbm), Num(n.SignalPercent), n.Standard, n.Security,
                x?.KeyManagement ?? "", x?.Cipher ?? "", x?.Pmf ?? "",
                x?.Stations is { } st ? Num(st) : "", x?.UtilizationPercent is { } u ? Num(u) : "",
                x is { Streams: > 0 } ? Num(x.Streams) : "",
                x is null ? "" : Bool(x.Roaming11k), x is null ? "" : Bool(x.Roaming11v), x is null ? "" : Bool(x.Roaming11r),
                x?.Country ?? "", x?.WpsMaker ?? "", x?.WpsModel ?? "",
                n.BeaconMs > 0 ? Num(n.BeaconMs) : "",
                n.Uptime is { } up ? ((long)Math.Round(up.TotalHours)).ToString(CultureInfo.InvariantCulture) : "",
                vendors?.Lookup(n.Bssid) ?? ""
            };
        });
        return Build(WifiHeader, rows);
    }

    /// <summary>CSV der Bluetooth-Suche, eine Zeile je Gerät.</summary>
    /// <param name="devices">Die gefundenen Geräte.</param>
    /// <param name="time">Zeitpunkt der Suche; steht in jeder Zeile.</param>
    public static string Bluetooth(IEnumerable<BluetoothDevice> devices, DateTime time)
    {
        var stamp = Time(time);
        var rows = devices.Select(d =>
        {
            var a = d.Advert;
            return new[]
            {
                stamp, d.Name, d.Address, d.Kind, d.SignalDbm is { } s ? Num(s) : "",
                d.Maker.Length > 0 ? d.Maker : a?.Maker ?? "",
                a?.CompanyId is { } id ? BluetoothNames.CompanyHex(id) : "",
                d.DeviceClass, Bool(d.Paired), Bool(d.Connected),
                d.CanPair is { } cp ? Bool(cp) : "", d.Connectable is { } c ? Bool(c) : "",
                a?.AddressType ?? "", a?.TxPowerDbm is { } tx ? Num(tx) : "",
                a is null ? "" : Num(a.Packets), a is null ? "" : Num(a.RssiMin), a is null ? "" : Num(a.RssiMax),
                a is null ? "" : string.Join(", ", a.Services), a?.AdvertType ?? "", a?.Beacon ?? "", a?.ManufacturerData ?? ""
            };
        });
        return Build(BluetoothHeader, rows);
    }

    private static string Time(DateTime time) => time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Bool(bool value) => value ? "ja" : "nein";

    private static string Build(string[] header, IEnumerable<string[]> rows)
    {
        var text = new StringBuilder();
        text.AppendLine(string.Join(Separator, header.Select(Cell)));
        foreach (var row in rows)
        {
            text.AppendLine(string.Join(Separator, row.Select(Cell)));
        }
        return text.ToString();
    }

    /// <summary>
    /// Macht einen Wert CSV-tauglich: Felder mit Trenner, Anführungszeichen oder Zeilenumbruch kommen in Anführungszeichen.
    /// Beginnt ein Text mit =, +, - oder @ (und ist keine Zahl), setzt ein Apostroph davor – sonst würde Excel ihn als
    /// Formel ausführen, und Netzwerk- und Gerätenamen stammen von Fremden.
    /// </summary>
    /// <param name="value">Der Rohwert.</param>
    public static string Cell(string value)
    {
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])
            && !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
        {
            value = "'" + value;
        }
        return value.IndexOfAny([Separator, '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }
}
