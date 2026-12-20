namespace SystemMonitor.Domain;

/// <summary>Namen zu Bluetooth-Kennungen: Hersteller, Dienste und Erscheinungsbild – rein rechnerisch, ohne Zugriff auf Windows.</summary>
public static class BluetoothNames
{
    /// <summary>Häufige Hersteller-Kennungen laut Bluetooth SIG (Company Identifier).</summary>
    private static readonly Dictionary<int, string> Companies = new()
    {
        [0x0002] = "Intel",
        [0x0006] = "Microsoft",
        [0x000A] = "Qualcomm (CSR)",
        [0x000D] = "Texas Instruments",
        [0x000F] = "Broadcom",
        [0x001D] = "Qualcomm",
        [0x0046] = "MediaTek",
        [0x004C] = "Apple",
        [0x0057] = "Harman International (JBL)",
        [0x0059] = "Nordic Semiconductor",
        [0x005D] = "Realtek",
        [0x0075] = "Samsung",
        [0x0087] = "Garmin",
        [0x009E] = "Bose",
        [0x00C4] = "LG Electronics",
        [0x00E0] = "Google",
        [0x012D] = "Sony",
        [0x0171] = "Amazon",
        [0x027D] = "Huawei",
        [0x02E5] = "Espressif",
        [0x038F] = "Xiaomi"
    };

    /// <summary>Gängige 16-Bit-Dienste (GATT-Services) mit deutschen Namen.</summary>
    private static readonly Dictionary<int, string> Services = new()
    {
        [0x1800] = "Allgemeiner Zugriff",
        [0x1801] = "Allgemeine Attribute",
        [0x1802] = "Sofortige Warnung",
        [0x1803] = "Verbindungsverlust",
        [0x1804] = "Sendeleistung",
        [0x1805] = "Aktuelle Zeit",
        [0x1808] = "Blutzucker",
        [0x1809] = "Thermometer",
        [0x180A] = "Geräteinformation",
        [0x180D] = "Herzfrequenz",
        [0x180F] = "Akku",
        [0x1810] = "Blutdruck",
        [0x1812] = "Eingabegerät (HID)",
        [0x1816] = "Radfahren (Tempo/Trittfrequenz)",
        [0x1818] = "Radfahren (Leistung)",
        [0x181A] = "Umweltsensor",
        [0x181D] = "Waage",
        [0xFD6F] = "Kontaktverfolgung (Exposure Notification)",
        [0xFEAA] = "Eddystone-Bake",
        [0xFE2C] = "Google Fast Pair",
        [0xFEF3] = "Google"
    };

    /// <summary>Name des Herstellers zur Kennung: erst die kurzen deutschen Namen, dann die vollständige Liste der Bluetooth SIG; leer, wenn unbekannt.</summary>
    /// <param name="companyId">Hersteller-Kennung (16 Bit).</param>
    public static string Company(int companyId) =>
        Companies.TryGetValue(companyId, out var shortName) ? shortName : BluetoothTables.Company(companyId);

    /// <summary>Kennung als Text, z. B. „0x004C“.</summary>
    /// <param name="companyId">Hersteller-Kennung.</param>
    public static string CompanyHex(int companyId) => $"0x{companyId:X4}";

    /// <summary>
    /// Name eines Dienstes. 16-Bit-Dienste stehen als „0000xxxx-0000-1000-8000-00805f9b34fb“; sie bekommen den Klarnamen
    /// oder, wenn unbekannt, ihre Kurzform („0xFEE0“). Eigene 128-Bit-Kennungen bleiben unverändert.
    /// </summary>
    /// <param name="uuid">Dienstkennung.</param>
    public static string Service(Guid uuid)
    {
        var text = uuid.ToString();
        if (text.StartsWith("0000", StringComparison.Ordinal) && text.EndsWith("-0000-1000-8000-00805f9b34fb", StringComparison.Ordinal))
        {
            var id = Convert.ToInt32(text.Substring(4, 4), 16);
            if (Services.TryGetValue(id, out var name))
            {
                return name;
            }
            var listed = BluetoothTables.Service(id);
            return listed.Length > 0 ? listed : $"0x{id:X4}";
        }
        return text;
    }

    /// <summary>Erscheinungsbild eines Low-Energy-Geräts (Kategorie aus dem Appearance-Wert, Wert ÷ 64) als Text.</summary>
    /// <param name="category">Kategorie laut Bluetooth-Spezifikation.</param>
    public static string Appearance(int category) => category switch
    {
        1 => "Telefon",
        2 => "Computer",
        3 => "Uhr",
        4 => "Wecker",
        5 => "Anzeige",
        6 => "Fernbedienung",
        8 => "Anhänger/Tag",
        9 => "Schlüsselanhänger",
        10 => "Mediaplayer",
        12 => "Thermometer",
        13 => "Herzfrequenzsensor",
        14 => "Blutdruckmessgerät",
        15 => "Eingabegerät (Maus, Tastatur, Controller)",
        16 => "Blutzuckermessgerät",
        17 => "Lauf-/Gehsensor",
        18 => "Radsensor",
        51 => "Elektrisches Fortbewegungsmittel",
        _ => ""
    };
}
