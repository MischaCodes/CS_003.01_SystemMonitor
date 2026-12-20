namespace SystemMonitor.Domain;

/// <summary>
/// Vergleicht zwei Suchläufe der Scanner und beschreibt, was neu gefunden wurde und was nicht mehr da ist –
/// die Texte landen im Ereignisprotokoll.
/// </summary>
public static class ScanChanges
{
    /// <summary>
    /// Ereignistext, wenn der PC im selben Netz den Zugangspunkt wechselt (Roaming) oder das Netz wechselt; null, wenn sich
    /// nichts geändert hat oder eine der beiden Verbindungen fehlt. Band, Kanal und Hersteller werden aus der letzten Suche und der
    /// Herstellerliste ergänzt, soweit bekannt.
    /// </summary>
    /// <param name="before">Verbindung beim vorigen Messen.</param>
    /// <param name="after">Verbindung jetzt.</param>
    /// <param name="lastScan">Ergebnis der letzten WLAN-Suche (darf leer sein).</param>
    /// <param name="vendors">Herstellerliste, oder null ohne Herstellerangabe.</param>
    public static string? Roaming(WlanState? before, WlanState? after, IReadOnlyList<WifiNetwork> lastScan, OuiTable? vendors = null)
    {
        if (before is not { Connected: true } || after is not { Connected: true }
            || before.Bssid.Length == 0 || after.Bssid.Length == 0 || before.Bssid == after.Bssid)
        {
            return null;
        }
        var sameNetwork = before.Ssid == after.Ssid;
        return (sameNetwork
                ? $"Zugangspunkt gewechselt („{after.Ssid}“): {Ap(before.Bssid, lastScan, vendors)} → {Ap(after.Bssid, lastScan, vendors)}"
                : $"Netz gewechselt: „{before.Ssid}“ → „{after.Ssid}“ ({Ap(after.Bssid, lastScan, vendors)})")
            + $", Signal jetzt {after.SignalPercent} %";
    }

    /// <summary>Kurzbeschreibung eines Zugangspunkts: Adresse, falls bekannt Band und Kanal, sonst Hersteller.</summary>
    private static string Ap(string bssid, IReadOnlyList<WifiNetwork> scan, OuiTable? vendors)
    {
        var known = scan.FirstOrDefault(n => string.Equals(n.Bssid, bssid, StringComparison.OrdinalIgnoreCase));
        var vendor = vendors?.Lookup(bssid) ?? "";
        var parts = new List<string>();
        if (known is not null)
        {
            parts.Add($"{known.Band}, Kanal {known.Channel}");
        }
        if (vendor.Length > 0)
        {
            parts.Add(vendor);
        }
        return parts.Count == 0 ? bssid : $"{bssid} ({string.Join(", ", parts)})";
    }

    /// <summary>
    /// Vergleicht zwei WLAN-Suchläufe (je Zugangspunkt, erkannt an der BSSID). Der erste Lauf (<paramref name="previous"/> = null)
    /// meldet alles als gefunden.
    /// </summary>
    /// <param name="previous">Letzter Lauf; null, wenn es noch keinen gab.</param>
    /// <param name="current">Aktueller Lauf.</param>
    public static List<string> Wifi(IReadOnlyList<WifiNetwork>? previous, IReadOnlyList<WifiNetwork> current)
    {
        var texts = new List<string>
        {
            $"Suche abgeschlossen: {current.Count} Zugangspunkte in {current.Select(n => n.Ssid).Distinct().Count()} Netzen gefunden"
        };
        var before = (previous ?? []).Select(n => n.Bssid).ToHashSet();
        var now = current.Select(n => n.Bssid).ToHashSet();
        texts.AddRange(current.Where(n => !before.Contains(n.Bssid)).Select(n =>
            $"Netz gefunden: {Name(n)}, {n.Band} Kanal {n.Channel}, {n.SignalDbm} dBm, {n.Security} ({n.Bssid})"));
        texts.AddRange((previous ?? []).Where(n => !now.Contains(n.Bssid)).Select(n =>
            $"Netz nicht mehr gefunden: {Name(n)}, {n.Band} Kanal {n.Channel} ({n.Bssid})"));
        return texts;
    }

    /// <summary>
    /// Vergleicht zwei Bluetooth-Suchläufe (je Adresse und Art). Geräte ohne Namen werden nur gezählt, weil viele von ihnen
    /// ihre Adresse regelmäßig wechseln und sonst bei jeder Suche als „neu“ erschienen.
    /// </summary>
    /// <param name="previous">Letzter Lauf; null, wenn es noch keinen gab.</param>
    /// <param name="current">Aktueller Lauf.</param>
    public static List<string> Bluetooth(IReadOnlyList<BluetoothDevice>? previous, IReadOnlyList<BluetoothDevice> current)
    {
        var named = current.Count(d => d.Name.Length > 0);
        var texts = new List<string>
        {
            $"Suche abgeschlossen: {current.Count} Geräte gefunden, davon {named} mit Namen"
                + (current.Count > named ? $" und {current.Count - named} ohne Namen (nicht einzeln protokolliert)" : "")
        };
        var before = (previous ?? []).Select(d => (d.Address, d.Kind)).ToHashSet();
        var now = current.Select(d => (d.Address, d.Kind)).ToHashSet();
        texts.AddRange(current.Where(d => d.Name.Length > 0 && !before.Contains((d.Address, d.Kind))).Select(d =>
            $"Gerät gefunden: {d.Name} ({d.Kind}, {d.Address}), {(d.SignalDbm is { } s ? $"{s} dBm" : "ohne Signalwert")}, {Status(d)}"));
        texts.AddRange((previous ?? []).Where(d => d.Name.Length > 0 && !now.Contains((d.Address, d.Kind))).Select(d =>
            $"Gerät nicht mehr gefunden: {d.Name} ({d.Kind}, {d.Address})"));
        return texts;
    }

    private static string Name(WifiNetwork n) => n.Ssid.Length > 0 ? n.Ssid : "(versteckt)";

    private static string Status(BluetoothDevice d) => d.Connected ? "verbunden" : d.Paired ? "gekoppelt" : "nicht gekoppelt";
}
