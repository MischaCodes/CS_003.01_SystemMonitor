using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;

namespace SystemMonitor.Domain;

/// <summary>
/// Hersteller-Tabelle zu Funk-Adressen (OUI, die ersten 24, 28 oder 36 Bit einer MAC-Adresse laut IEEE).
/// Die Daten liegen als eingebettete Ressource im Programm; die Suche selbst ist rein rechnerisch und testbar.
/// </summary>
public sealed class OuiTable
{
    private readonly Dictionary<string, string> _entries;

    /// <summary>Baut die Tabelle aus Zeilen der Form „Präfix (Hex, ohne Trennzeichen)⇥Name“.</summary>
    /// <param name="lines">Zeilen der Datei; Leerzeilen und fehlerhafte Zeilen werden übersprungen.</param>
    public OuiTable(IEnumerable<string> lines)
    {
        _entries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var tab = line.IndexOf('\t');
            if (tab < 6)
            {
                continue;
            }
            _entries[line[..tab]] = line[(tab + 1)..].Trim();
        }
    }

    /// <summary>Anzahl der Einträge.</summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Hersteller zu einer MAC-Adresse („AA:BB:CC:DD:EE:FF“, mit beliebigen Trennzeichen oder ohne). Leer, wenn die Adresse
    /// unbekannt, ungültig oder „lokal administriert“ ist: Solche Adressen (Bit 1 des ersten Bytes) werden zufällig vergeben,
    /// z. B. von Telefonen, die sich nicht verfolgen lassen wollen, und gehören keinem Hersteller.
    /// </summary>
    /// <param name="mac">Die Adresse.</param>
    public string Lookup(string mac)
    {
        var hex = new string(mac.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        if (hex.Length < 6 || !int.TryParse(hex.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var first))
        {
            return "";
        }
        if ((first & 0x02) != 0)
        {
            return "";   // lokal administriert: kein Hersteller
        }
        // Längster Treffer zuerst: 36 Bit, 28 Bit, dann 24 Bit.
        foreach (var digits in new[] { 9, 7, 6 })
        {
            if (hex.Length >= digits && _entries.TryGetValue(hex[..digits], out var name))
            {
                return name;
            }
        }
        return "";
    }

    /// <summary>True, wenn die Adresse zufällig/lokal vergeben ist (und damit keinen Hersteller verrät).</summary>
    /// <param name="mac">Die Adresse.</param>
    public static bool IsLocallyAdministered(string mac)
    {
        var hex = new string(mac.Where(Uri.IsHexDigit).ToArray());
        return hex.Length >= 2
            && int.TryParse(hex.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var first)
            && (first & 0x02) != 0;
    }

    private static readonly Lazy<OuiTable> Shared = new(() =>
        new OuiTable(VendorResources.ReadLines("SystemMonitor.oui.tsv.gz", gzip: true)));

    /// <summary>Die mit dem Programm gelieferte IEEE-Tabelle (wird beim ersten Zugriff geladen).</summary>
    public static OuiTable Default => Shared.Value;
}

/// <summary>Liest die eingebetteten Listen (Text, optional mit gzip gepackt).</summary>
internal static class VendorResources
{
    /// <summary>Alle Zeilen einer eingebetteten Datei; fehlt sie, kommt eine leere Liste.</summary>
    /// <param name="name">Logischer Name der Ressource.</param>
    /// <param name="gzip">Wahr, wenn die Datei mit gzip gepackt ist.</param>
    public static List<string> ReadLines(string name, bool gzip)
    {
        var lines = new List<string>();
        using var raw = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (raw is null)
        {
            return lines;
        }
        using Stream stream = gzip ? new GZipStream(raw, CompressionMode.Decompress) : raw;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }
        return lines;
    }
}

/// <summary>Bluetooth-Hersteller (Company Identifier) und Dienste (16-Bit-UUIDs) aus den eingebetteten Listen.</summary>
public static class BluetoothTables
{
    private static readonly Lazy<Dictionary<int, string>> CompanyList = new(() =>
    {
        var map = new Dictionary<int, string>();
        foreach (var line in VendorResources.ReadLines("SystemMonitor.bt_companies.tsv", gzip: false))
        {
            var tab = line.IndexOf('\t');
            if (tab > 0 && int.TryParse(line.AsSpan(0, tab), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            {
                map[id] = line[(tab + 1)..].Trim();
            }
        }
        return map;
    });

    private static readonly Lazy<Dictionary<int, string>> ServiceList = new(() =>
    {
        var map = new Dictionary<int, string>();
        foreach (var line in VendorResources.ReadLines("SystemMonitor.bt_services.tsv", gzip: false))
        {
            var tab = line.IndexOf('\t');
            if (tab > 0 && int.TryParse(line.AsSpan(0, tab), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id))
            {
                map[id] = line[(tab + 1)..].Trim();
            }
        }
        return map;
    });

    /// <summary>Hersteller zur Kennung; leer, wenn sie nicht vergeben ist.</summary>
    /// <param name="id">Company Identifier (16 Bit).</param>
    public static string Company(int id) =>
        id == 0xFFFF ? "" : CompanyList.Value.GetValueOrDefault(id, "");   // 0xFFFF ist nur ein Platzhalter für Tests.

    /// <summary>Name eines 16-Bit-Dienstes; leer, wenn unbekannt.</summary>
    /// <param name="id">16-Bit-UUID.</param>
    public static string Service(int id) => ServiceList.Value.GetValueOrDefault(id, "");
}
