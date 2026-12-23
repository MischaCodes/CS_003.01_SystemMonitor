namespace SystemMonitor.Presentation;

/// <summary>
/// Inhalt des Infofensters (Knopf „Info“ in der Kopfzeile): Erklärung der Reiter, der Gerätegruppen und der Sensorarten
/// (alle aus <see cref="Descriptions"/>, damit Tooltip und Info nie auseinanderlaufen) plus ein kleines Glossar.
/// </summary>
public static class InfoTexts
{
    /// <summary>Die Abschnitte in Anzeigereihenfolge: Überschrift und Text.</summary>
    public static IReadOnlyList<(string Heading, string Text)> Sections() =>
    [
        ("Überblick", "SystemMonitor zeigt Sensoren und Zustand des PCs. Für jedes Gerät mit Sensoren (Prozessor, Grafik, Speicher, SSD, Akku, Mainboard …) gibt es einen eigenen Reiter, dazu die festen Reiter unten. " +
            "Mit der Maus auf einem Reiter oder einer Spaltenüberschrift erscheint ein Tooltip mit der Erklärung. Für die Lüfter und den Controller sind Administratorrechte nötig („Als Administrator neu starten“)."),
        ("Reiter „Lüfter“", Descriptions.FanTab),
        ("Reiter „BIOS / Controller“", Descriptions.BiosTab),
        ("Reiter „Netzwerk / WLAN“", Descriptions.NetworkTab),
        ("Router und Internet", "Die Linien zeigen die Antwortzeit (Ping) in Millisekunden, etwa alle zwei Sekunden gemessen. Router ist das Standardgateway im eigenen Netz, Internet ist 1.1.1.1 (öffentlicher DNS-Server von Cloudflare). " +
            "Ist schon der Router langsam, liegt es am Funk oder am Router; ist nur das Internet langsam, am Anschluss oder Anbieter. Eine Lücke in der Linie heißt: keine Antwort, das Paket ging verloren. Paketverlust ist der Anteil verlorener Pings in Prozent."),
        ("Diagnose „Ursache“", "Die Diagnose oben im Reiter prüft von unten nach oben: Funk (Verbindung zum Router), Netz (IP-Erreichbarkeit von Router und Internet) und Anwendung (Namensauflösung, DNS). Die unterste fehlerhafte Ebene gilt als Ursache."),
        ("Reiter „USB“", Descriptions.UsbTab),
        ("Reiter „Bluetooth“", Descriptions.BluetoothTab),
        ("Reiter „WLAN-Scanner“", Descriptions.WifiScannerTab),
        ("Reiter „Bluetooth-Scanner“", Descriptions.BluetoothScannerTab),
        ("Reiter „Ereignisse“", Descriptions.EventsTab),
        ("Signalstärke (dBm)", "Empfangsstärke bei WLAN und Bluetooth in dBm. Je näher an 0, desto stärker: bei WLAN gilt ab etwa −67 dBm als gut, unter −75 dBm als schwach. Bei Bluetooth bedeuten etwa −50 dBm sehr nah und −90 dBm sehr weit weg oder durch Wände gedämpft."),
        .. Descriptions.DeviceGroups.Select(g => ($"Gerätegruppe „{g.Title}“", g.Text)),
        .. Descriptions.Kinds.Select(k => ($"Sensorart „{k.Key}“", k.Value)),
    ];
}
