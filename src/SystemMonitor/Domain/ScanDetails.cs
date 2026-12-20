namespace SystemMonitor.Domain;

/// <summary>Stellt die Einzelheiten zu einem gefundenen WLAN-Zugangspunkt oder Bluetooth-Gerät als lesbaren Text zusammen.</summary>
public static class ScanDetails
{
    /// <summary>Einzelheiten zu einem Zugangspunkt samt Kanalbelegung und den übrigen Zugangspunkten desselben Netzes.</summary>
    /// <param name="network">Der gewählte Zugangspunkt.</param>
    /// <param name="all">Alle bei der Suche gefundenen Zugangspunkte.</param>
    /// <param name="connectedSsid">Netz, mit dem dieser PC gerade verbunden ist; leer, wenn keines.</param>
    public static string Wifi(WifiNetwork network, IReadOnlyList<WifiNetwork> all, string connectedSsid)
    {
        var lines = new List<string>
        {
            "Netzwerk: " + (network.Ssid.Length > 0 ? network.Ssid : "(versteckt – sendet seinen Namen nicht)")
                + (network.Ssid.Length > 0 && network.Ssid == connectedSsid ? "  –  mit diesem PC verbunden" : ""),
            $"Zugangspunkt (BSSID): {network.Bssid}",
            $"Signal: {network.SignalDbm} dBm ({network.SignalPercent} %) – {Wireless.SignalQuality(network.SignalDbm)}",
            $"Funk: {network.Band}, Kanal {network.Channel}"
                + (network.FrequencyMhz > 0 ? $" ({network.FrequencyMhz} MHz)" : "") + $", {network.Standard}",
            $"Sicherheit: {network.Security}" + (network.Security == "Offen" ? " – ohne Passwort, jeder kann mitlesen" : "")
        };
        if (network.BeaconMs > 0)
        {
            lines.Add($"Kennungssignal alle {network.BeaconMs} ms");
        }
        if (network.Uptime is { } uptime)
        {
            lines.Add($"Zugangspunkt läuft seit: {Wireless.Duration(uptime)} (laut seinem Zeitzähler)");
        }

        var (same, overlap) = Wireless.ChannelLoad(network, all);
        var load = $"Kanalbelegung: {same} weitere{(same == 1 ? "r" : "")} Zugangspunkt{(same == 1 ? "" : "e")} auf demselben Kanal";
        if (network.Band == "2,4 GHz")
        {
            load += $", {overlap} auf überlappenden Nachbarkanälen";
        }
        lines.Add(load);

        var siblings = all.Where(o => o.Ssid == network.Ssid && o.Bssid != network.Bssid && network.Ssid.Length > 0).ToList();
        if (siblings.Count > 0)
        {
            lines.Add("Weitere Zugangspunkte dieses Netzes: "
                + string.Join("; ", siblings.Select(s => $"{s.Band} Kanal {s.Channel}, {s.SignalDbm} dBm")));
        }
        if (network.SignalDbm < -75)
        {
            lines.Add("Hinweis: Das Signal ist schwach. Näher an den Router gehen oder ein anderes Band bzw. einen anderen Zugangspunkt wählen.");
        }
        else if (same + overlap >= 3)
        {
            lines.Add("Hinweis: Dieser Kanal ist stark belegt. Im Router einen weniger genutzten Kanal einstellen kann die Verbindung verbessern.");
        }
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Einzelheiten zu einem gefundenen Bluetooth-Gerät.</summary>
    /// <param name="device">Das gewählte Gerät.</param>
    public static string Bluetooth(BluetoothDevice device)
    {
        var lines = new List<string>
        {
            "Name: " + (device.Name.Length > 0 ? device.Name : "(sendet keinen Namen)"),
            $"Adresse: {device.Address}",
            $"Art: {device.Kind}",
            "Status: " + (device.Connected ? "mit diesem PC verbunden" : device.Paired ? "mit diesem PC gekoppelt, nicht verbunden" : "nicht gekoppelt (fremdes Gerät)")
        };
        if (device.SignalDbm is { } dbm)
        {
            lines.Add($"Signal: {dbm} dBm – grobe Einschätzung: {Wireless.DistanceHint(dbm)}");
        }
        if (device.DeviceClass.Length > 0)
        {
            lines.Add($"Geräteklasse: {device.DeviceClass}");
        }
        if (device.Maker.Length > 0)
        {
            lines.Add($"Hersteller: {device.Maker}");
        }
        if (device.Model.Length > 0)
        {
            lines.Add($"Modell: {device.Model}");
        }
        if (device.CanPair is { } canPair)
        {
            lines.Add("Koppelbar: " + (canPair ? "ja" : "nein"));
        }
        if (device.Kind == "Low Energy" && device.Connectable is { } connectable)
        {
            lines.Add("Nimmt Verbindungen an: " + (connectable ? "ja" : "nein"));
        }
        if (device.Name.Length == 0)
        {
            lines.Add("Hinweis: Viele Geräte senden keinen Namen oder wechseln ihre Adresse regelmäßig; dann bleibt nur die Adresse.");
        }
        return string.Join(Environment.NewLine, lines);
    }
}
