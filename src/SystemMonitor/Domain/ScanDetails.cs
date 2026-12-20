namespace SystemMonitor.Domain;

/// <summary>Stellt die Einzelheiten zu einem gefundenen WLAN-Zugangspunkt oder Bluetooth-Gerät als lesbaren Text zusammen.</summary>
public static class ScanDetails
{
    /// <summary>Einzelheiten zu einem Zugangspunkt samt Kanalbelegung und den übrigen Zugangspunkten desselben Netzes.</summary>
    /// <param name="network">Der gewählte Zugangspunkt.</param>
    /// <param name="all">Alle bei der Suche gefundenen Zugangspunkte.</param>
    /// <param name="connectedSsid">Netz, mit dem dieser PC gerade verbunden ist; leer, wenn keines.</param>
    /// <param name="sighting">Wie lange und wie oft der Zugangspunkt bei den bisherigen Suchläufen zu sehen war; null, wenn unbekannt.</param>
    /// <param name="connectedBssid">Zugangspunkt, mit dem dieser PC gerade verbunden ist; leer, wenn keiner.</param>
    /// <param name="vendors">Herstellerliste für die Adresse; null ohne Herstellerangabe.</param>
    public static string Wifi(WifiNetwork network, IReadOnlyList<WifiNetwork> all, string connectedSsid,
        Sighting? sighting = null, string connectedBssid = "", OuiTable? vendors = null)
    {
        var maker = vendors?.Lookup(network.Bssid) ?? "";
        var thisAp = connectedBssid.Length > 0 && string.Equals(network.Bssid, connectedBssid, StringComparison.OrdinalIgnoreCase);
        var lines = new List<string>
        {
            "Netzwerk: " + (network.Ssid.Length > 0 ? network.Ssid : "(versteckt – sendet seinen Namen nicht)")
                + (thisAp ? "  –  mit DIESEM Zugangspunkt ist der PC verbunden"
                    : network.Ssid.Length > 0 && network.Ssid == connectedSsid
                        ? (connectedBssid.Length > 0 ? "  –  mit diesem Netz verbunden, aber über einen anderen Zugangspunkt" : "  –  mit diesem PC verbunden")
                        : ""),
            $"Zugangspunkt (BSSID): {network.Bssid}" + (maker.Length > 0 ? $"  –  Hersteller laut Adresse: {maker}"
                : OuiTable.IsLocallyAdministered(network.Bssid) ? "  –  zufällig vergebene Adresse (kein Hersteller ablesbar)" : ""),
            $"Signal: {network.SignalDbm} dBm ({network.SignalPercent} %) – {Wireless.SignalQuality(network.SignalDbm)}",
            $"Funk: {network.Band}, Kanal {network.Channel}"
                + (network.FrequencyMhz > 0 ? $" ({network.FrequencyMhz} MHz)" : "") + $", {network.Standard}",
            $"Sicherheit: {network.Security}" + (network.Security == "Offen" ? " – ohne Passwort, jeder kann mitlesen" : "")
        };
        if (network.Extra is { } x)
        {
            AddWifiExtras(lines, x);
        }
        if (network.BeaconMs > 0)
        {
            lines.Add($"Kennungssignal alle {network.BeaconMs} ms");
        }
        if (network.Uptime is { } uptime)
        {
            lines.Add($"Zugangspunkt läuft seit: {Wireless.Duration(uptime)} (laut seinem Zeitzähler)");
        }

        if (sighting is not null)
        {
            lines.Add(sighting.IsNew
                ? "Sichtbar: neu, im letzten Lauf zum ersten Mal gesehen"
                : $"Sichtbar: seit {sighting.FirstSeen:HH:mm:ss} in {sighting.SeenRuns} von {sighting.RunsSinceFirst} Läufen"
                    + (sighting.Present ? "" : $", zuletzt um {sighting.LastSeen:HH:mm:ss}"));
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

    /// <summary>Hängt die Angaben aus den Kennungsdaten des Zugangspunkts an; nicht gesendete Angaben entfallen.</summary>
    private static void AddWifiExtras(List<string> lines, WifiExtras x)
    {
        if (x.ChannelWidthMhz > 0)
        {
            lines.Add($"Kanalbreite: {x.ChannelWidthMhz} MHz" + (x.Streams > 0 ? $", {x.Streams} Datenströme (MIMO)" : ""));
        }
        else if (x.Streams > 0)
        {
            lines.Add($"Datenströme (MIMO): {x.Streams}");
        }
        if (x.KeyManagement.Length > 0 || x.Cipher.Length > 0)
        {
            lines.Add("Anmeldung: " + (x.KeyManagement.Length > 0 ? x.KeyManagement : "?")
                + (x.Cipher.Length > 0 ? $", Verschlüsselung: {x.Cipher}" : "")
                + (x.Pmf.Length > 0 ? $", geschützte Verwaltungsrahmen (PMF): {x.Pmf}" : ""));
        }
        if (x.Stations is { } stations)
        {
            lines.Add($"Auslastung: {(stations == 1 ? "1 verbundenes Gerät" : $"{stations} verbundene Geräte")}" + (x.UtilizationPercent is { } u ? $", Kanal zu {u} % ausgelastet" : ""));
        }
        var roaming = new List<string>();
        if (x.Roaming11k)
        {
            roaming.Add("802.11k");
        }
        if (x.Roaming11v)
        {
            roaming.Add("802.11v");
        }
        if (x.Roaming11r)
        {
            roaming.Add("802.11r");
        }
        if (roaming.Count > 0)
        {
            lines.Add("Schneller Wechsel zwischen Zugangspunkten (Roaming): " + string.Join(", ", roaming));
        }
        if (x.Country.Length > 0)
        {
            lines.Add($"Ländereinstellung: {x.Country}");
        }
        var device = string.Join(" ", new[] { x.WpsMaker, x.WpsModel }.Where(t => t.Length > 0));
        var wpsName = x.WpsName == x.WpsModel ? "" : x.WpsName;   // oft derselbe Text wie das Modell
        if (device.Length > 0 || wpsName.Length > 0)
        {
            lines.Add("Gerät laut WPS: " + string.Join(", ", new[] { device, wpsName }.Where(t => t.Length > 0)));
        }
    }

    /// <summary>Hängt die Angaben aus den Sendepaketen eines Low-Energy-Geräts an; nicht gesendete Angaben entfallen.</summary>
    private static void AddAdvert(List<string> lines, BluetoothAdvert a)
    {
        if (a.CompanyId is { } company)
        {
            lines.Add("Hersteller-Kennung: " + BluetoothNames.CompanyHex(company)
                + (a.Maker.Length > 0 ? $" ({a.Maker})" : " (nicht in der Liste)"));
        }
        if (a.Beacon.Length > 0)
        {
            lines.Add($"Sendet als Bake: {a.Beacon}");
        }
        if (a.Services.Count > 0)
        {
            lines.Add("Dienste: " + string.Join(", ", a.Services));
        }
        if (a.AddressType.Length > 0)
        {
            lines.Add("Adressart: " + a.AddressType + (a.AddressType == "Zufällig" ? " – kann wechseln, dasselbe Gerät erscheint dann später unter anderer Adresse" : ""));
        }
        if (a.AdvertType.Length > 0)
        {
            lines.Add($"Sendeart: {a.AdvertType}");
        }
        if (a.TxPowerDbm is { } tx)
        {
            lines.Add($"Sendeleistung laut Gerät: {tx} dBm");
        }
        lines.Add($"Empfang: {a.Packets} Sendepakete, Signal {a.RssiMin} bis {a.RssiMax} dBm");
        if (a.ManufacturerData.Length > 0)
        {
            lines.Add($"Herstellerdaten: {a.ManufacturerData}");
        }
    }

    /// <summary>Einzelheiten zu einem gefundenen Bluetooth-Gerät.</summary>
    /// <param name="device">Das gewählte Gerät.</param>
    /// <param name="device">Das gewählte Gerät.</param>
    /// <param name="sighting">Wie lange und wie oft es bei den bisherigen Läufen zu sehen war; null, wenn unbekannt.</param>
    /// <param name="vendors">Herstellerliste für öffentliche Adressen; null ohne Angabe.</param>
    public static string Bluetooth(BluetoothDevice device, Sighting? sighting = null, OuiTable? vendors = null)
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
        if (device.BatteryPercent is { } battery)
        {
            lines.Add($"Akku: {battery} %");
        }
        if (sighting is not null)
        {
            lines.Add(sighting.IsNew
                ? "Gesehen: neu, im letzten Lauf zum ersten Mal"
                : $"Gesehen: seit {sighting.FirstSeen:HH:mm:ss} in {sighting.SeenRuns} von {sighting.RunsSinceFirst} Läufen"
                    + (sighting.Present ? "" : $", zuletzt um {sighting.LastSeen:HH:mm:ss}"));
        }
        // Öffentliche Adressen (klassisch, manche Low-Energy-Geräte) verraten den Hersteller des Funkchips; zufällige nicht.
        if (vendors is not null && device.Maker.Length == 0 && device.Advert?.Maker is not { Length: > 0 }
            && (device.Kind == "Klassisch" || device.Advert?.AddressType == "Öffentlich")
            && vendors.Lookup(device.Address) is { Length: > 0 } byAddress)
        {
            lines.Add($"Hersteller des Funkchips laut Adresse: {byAddress}");
        }
        if (device.DeviceClass.Length > 0)
        {
            lines.Add($"Geräteklasse: {device.DeviceClass}");
        }
        // Stammt der Hersteller aus der Hersteller-Kennung der Sendepakete, steht er unten schon dabei.
        if (device.Maker.Length > 0 && device.Maker != device.Advert?.Maker)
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
        if (device.Advert is { } a)
        {
            AddAdvert(lines, a);
        }
        if (device.Name.Length == 0)
        {
            lines.Add("Hinweis: Viele Geräte senden keinen Namen oder wechseln ihre Adresse regelmäßig; dann bleibt nur die Adresse.");
        }
        return string.Join(Environment.NewLine, lines);
    }
}
