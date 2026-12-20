using System.Text;

namespace SystemMonitor.Domain;

/// <summary>Zusatzangaben eines Zugangspunkts aus seinen Kennungssignalen (Information Elements). Leere Werte: nicht gesendet.</summary>
/// <param name="ChannelWidthMhz">Kanalbreite in MHz (20, 40, 80, 160); 0 = unbekannt.</param>
/// <param name="Stations">Anzahl der gerade verbundenen Geräte; null, wenn der Zugangspunkt sie nicht meldet.</param>
/// <param name="UtilizationPercent">Auslastung des Kanals in Prozent; null, wenn nicht gemeldet.</param>
/// <param name="Country">Ländercode, auf den der Zugangspunkt eingestellt ist (z. B. „DE“).</param>
/// <param name="Roaming11k">Unterstützt Nachbarschaftsberichte (802.11k) für schnelleren Wechsel.</param>
/// <param name="Roaming11v">Kann Geräte zu einem besseren Zugangspunkt lenken (802.11v).</param>
/// <param name="Roaming11r">Unterstützt schnellen Wechsel zwischen Zugangspunkten (802.11r).</param>
/// <param name="KeyManagement">Anmeldeverfahren, z. B. „PSK, SAE“.</param>
/// <param name="Cipher">Verschlüsselungsverfahren, z. B. „CCMP“.</param>
/// <param name="Pmf">Schutz der Verwaltungsrahmen (PMF): „erforderlich“, „möglich“ oder „nein“; leer, wenn unbekannt.</param>
/// <param name="WpsMaker">Hersteller laut WPS-Angabe.</param>
/// <param name="WpsModel">Modell laut WPS-Angabe.</param>
/// <param name="WpsName">Gerätename laut WPS-Angabe.</param>
/// <param name="Streams">Anzahl der Datenströme (MIMO); 0 = unbekannt.</param>
public sealed record WifiExtras(
    int ChannelWidthMhz, int? Stations, int? UtilizationPercent, string Country,
    bool Roaming11k, bool Roaming11v, bool Roaming11r,
    string KeyManagement, string Cipher, string Pmf,
    string WpsMaker, string WpsModel, string WpsName, int Streams);

/// <summary>Liest die Information Elements (Kennungsdaten) eines Zugangspunkts aus – rein rechnerisch, ohne Zugriff auf Windows.</summary>
public static class WifiInfoElements
{
    // Kennungen der Elemente laut IEEE 802.11.
    private const int IdCountry = 7;
    private const int IdQbssLoad = 11;
    private const int IdRsn = 48;
    private const int IdMobilityDomain = 54;
    private const int IdHtCapabilities = 45;
    private const int IdHtOperation = 61;
    private const int IdRmCapabilities = 70;
    private const int IdExtendedCapabilities = 127;
    private const int IdVhtCapabilities = 191;
    private const int IdVhtOperation = 192;
    private const int IdVendor = 221;
    private const int IdExtension = 255;
    private const int ExtHeOperation = 36;

    /// <summary>Wertet den Block aller Elemente aus (jeweils Kennung, Länge, Daten).</summary>
    /// <param name="elements">Rohdaten wie von Windows geliefert; kaputte oder abgeschnittene Elemente werden übergangen.</param>
    public static WifiExtras Parse(ReadOnlySpan<byte> elements)
    {
        int htWidth = 0, vhtWidth = 0, heWidth = 0, streams = 0;
        int? stations = null, utilization = null;
        string country = "", keyManagement = "", cipher = "", pmf = "", wpsMaker = "", wpsModel = "", wpsName = "";
        bool k = false, v = false, r = false;

        var pos = 0;
        while (pos + 2 <= elements.Length)
        {
            var id = elements[pos];
            var length = elements[pos + 1];
            if (pos + 2 + length > elements.Length)
            {
                break;   // abgeschnittenes Element: Rest ignorieren
            }
            var d = elements.Slice(pos + 2, length);
            pos += 2 + length;

            switch (id)
            {
                case IdCountry when d.Length >= 2:
                    country = Encoding.ASCII.GetString(d[..2]).Trim();
                    break;
                case IdQbssLoad when d.Length >= 3:
                    stations = d[0] | (d[1] << 8);
                    utilization = d[2] * 100 / 255;
                    break;
                case IdHtOperation when d.Length >= 2:
                    htWidth = (d[1] & 0x04) != 0 ? 40 : 20;
                    break;
                case IdVhtOperation when d.Length >= 3:
                    vhtWidth = VhtWidth(d[0], d[1], d[2]);
                    break;
                case IdExtension when d.Length >= 5 && d[0] == ExtHeOperation:
                    heWidth = HeWidth(d);
                    break;
                case IdMobilityDomain:
                    r = true;
                    break;
                case IdRmCapabilities:
                    k = true;
                    break;
                case IdExtendedCapabilities when d.Length >= 3:
                    v = (d[2] & 0x08) != 0;   // Bit 19: BSS-Wechsel-Management
                    break;
                case IdHtCapabilities when d.Length >= 7:
                    streams = Math.Max(streams, HtStreams(d));
                    break;
                case IdVhtCapabilities when d.Length >= 8:
                    streams = Math.Max(streams, VhtStreams(d[4] | (d[5] << 8)));
                    break;
                case IdRsn:
                    ParseRsn(d, ref keyManagement, ref cipher, ref pmf);
                    break;
                case IdVendor when d.Length >= 4 && d[0] == 0x00 && d[1] == 0x50 && d[2] == 0xF2 && d[3] == 0x04:
                    ParseWps(d[4..], ref wpsMaker, ref wpsModel, ref wpsName);
                    break;
            }
        }

        var width = Math.Max(Math.Max(htWidth, vhtWidth), heWidth);
        return new WifiExtras(width, stations, utilization, country, k, v, r, keyManagement, cipher, pmf, wpsMaker, wpsModel, wpsName, streams);
    }

    /// <summary>Breite aus dem VHT-Element (802.11ac): 0 = 20/40 (HT entscheidet), 1 = 80 oder 160, 2/3 = 160.</summary>
    private static int VhtWidth(int width, int center0, int center1) => width switch
    {
        1 when center1 != 0 => 160,
        1 => 80,
        2 or 3 => 160,
        _ => 0
    };

    /// <summary>Breite aus dem 6-GHz-Teil des HE-Elements (802.11ax); 0, wenn er fehlt.</summary>
    private static int HeWidth(ReadOnlySpan<byte> d)
    {
        // d[0] = Erweiterungskennung, d[1..3] = Parameter, d[4] = BSS-Farbe, d[5..6] = MCS-Menge; danach optionale Blöcke.
        var parameters = d[1] | (d[2] << 8) | (d[3] << 16);
        var offset = 7;
        if ((parameters & (1 << 14)) != 0)
        {
            offset += 3;   // VHT-Betriebsangabe
        }
        if ((parameters & (1 << 15)) != 0)
        {
            offset += 1;   // gemeinsam betriebene BSSID
        }
        if ((parameters & (1 << 17)) == 0 || d.Length <= offset)
        {
            return 0;
        }
        return (d[offset] & 0x03) switch { 0 => 20, 1 => 40, 2 => 80, _ => 160 };
    }

    /// <summary>Datenströme aus der HT-Fähigkeitsliste: ein Byte der Empfangsmaske je Strom (Bytes 3 bis 6 des Elements).</summary>
    private static int HtStreams(ReadOnlySpan<byte> d)
    {
        var count = 0;
        for (var i = 3; i < 7; i++)
        {
            if (d[i] != 0)
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>Datenströme aus der VHT-Empfangsliste: je Strom 2 Bit, der Wert 3 heißt „nicht unterstützt“.</summary>
    private static int VhtStreams(int rxMap)
    {
        var count = 0;
        for (var stream = 0; stream < 8; stream++)
        {
            if (((rxMap >> (2 * stream)) & 3) != 3)
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>Liest Anmeldeverfahren, Verschlüsselung und PMF aus dem RSN-Element (WPA2/WPA3).</summary>
    private static void ParseRsn(ReadOnlySpan<byte> d, ref string keyManagement, ref string cipher, ref string pmf)
    {
        // Aufbau: Version(2), Gruppenverfahren(4), Anzahl(2) + Paarverfahren(4 je), Anzahl(2) + Anmeldeverfahren(4 je), Fähigkeiten(2).
        if (d.Length < 8)
        {
            return;
        }
        var pos = 6;
        var pairwiseCount = d[pos] | (d[pos + 1] << 8);
        pos += 2;
        var ciphers = new List<string>();
        for (var i = 0; i < pairwiseCount && pos + 4 <= d.Length; i++, pos += 4)
        {
            ciphers.Add(CipherName(d[pos..(pos + 4)]));
        }
        if (pos + 2 > d.Length)
        {
            cipher = string.Join(", ", ciphers.Distinct());
            return;
        }
        var akmCount = d[pos] | (d[pos + 1] << 8);
        pos += 2;
        var akms = new List<string>();
        for (var i = 0; i < akmCount && pos + 4 <= d.Length; i++, pos += 4)
        {
            akms.Add(AkmName(d[pos..(pos + 4)]));
        }
        cipher = string.Join(", ", ciphers.Distinct());
        keyManagement = string.Join(", ", akms.Distinct());
        if (pos + 2 <= d.Length)
        {
            var capabilities = d[pos] | (d[pos + 1] << 8);
            pmf = (capabilities & 0x40) != 0 ? "erforderlich" : (capabilities & 0x80) != 0 ? "möglich" : "nein";
        }
    }

    private static bool IsStandardOui(ReadOnlySpan<byte> suite) => suite[0] == 0x00 && suite[1] == 0x0F && suite[2] == 0xAC;

    private static string CipherName(ReadOnlySpan<byte> suite) => !IsStandardOui(suite) ? "herstellerspezifisch" : suite[3] switch
    {
        1 => "WEP-40",
        2 => "TKIP",
        4 => "CCMP (AES)",
        5 => "WEP-104",
        8 => "GCMP-128",
        9 => "GCMP-256",
        10 => "CCMP-256",
        _ => $"Typ {suite[3]}"
    };

    private static string AkmName(ReadOnlySpan<byte> suite) => !IsStandardOui(suite) ? "herstellerspezifisch" : suite[3] switch
    {
        1 => "802.1X (Enterprise)",
        2 => "PSK",
        3 => "FT-802.1X",
        4 => "FT-PSK",
        5 => "802.1X-SHA256",
        6 => "PSK-SHA256",
        8 => "SAE (WPA3)",
        9 => "FT-SAE",
        11 or 12 => "Enterprise Suite-B",
        18 => "OWE",
        _ => $"Typ {suite[3]}"
    };

    /// <summary>Liest Hersteller, Modell und Gerätename aus den WPS-Angaben (Kennung, Länge je 2 Byte, Datenende gross).</summary>
    private static void ParseWps(ReadOnlySpan<byte> d, ref string maker, ref string model, ref string name)
    {
        var pos = 0;
        while (pos + 4 <= d.Length)
        {
            var type = (d[pos] << 8) | d[pos + 1];
            var length = (d[pos + 2] << 8) | d[pos + 3];
            pos += 4;
            if (pos + length > d.Length)
            {
                return;
            }
            var text = Encoding.UTF8.GetString(d.Slice(pos, length)).Trim('\0', ' ');
            switch (type)
            {
                case 0x1021:
                    maker = text;
                    break;
                case 0x1023:
                    model = text;
                    break;
                case 0x1011:
                    name = text;
                    break;
            }
            pos += length;
        }
    }
}
