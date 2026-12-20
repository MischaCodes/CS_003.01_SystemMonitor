namespace SystemMonitor.Domain;

/// <summary>
/// Vergleicht zwei Suchläufe der Scanner und beschreibt, was neu gefunden wurde und was nicht mehr da ist –
/// die Texte landen im Ereignisprotokoll.
/// </summary>
public static class ScanChanges
{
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
