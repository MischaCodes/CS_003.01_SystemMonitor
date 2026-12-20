namespace SystemMonitor.Domain;

/// <summary>Geschwindigkeit, mit der ein USB-Gerät gerade am Anschluss läuft.</summary>
/// <param name="Short">Kurztext für die Tabelle, z. B. „USB 2.0 · 480 Mbit/s“.</param>
/// <param name="Name">Ausführlicher Name, z. B. „High Speed (USB 2.0, 480 Mbit/s)“.</param>
/// <param name="Hint">Hinweis, wenn das Gerät schneller könnte als es läuft; sonst leer.</param>
public sealed record UsbSpeed(string Short, string Name, string Hint);

/// <summary>Übersetzt die Geschwindigkeitsangaben des USB-Hubs in lesbare Texte – rein rechnerisch.</summary>
public static class UsbSpeeds
{
    // Bits der Zusatzangabe „USB_NODE_CONNECTION_INFORMATION_EX_V2“ (Flags).
    private const uint OperatingAtSuperSpeedOrHigher = 1u << 0;
    private const uint CapableOfSuperSpeedOrHigher = 1u << 1;
    private const uint OperatingAtSuperSpeedPlusOrHigher = 1u << 2;
    private const uint CapableOfSuperSpeedPlusOrHigher = 1u << 3;

    /// <summary>
    /// Beschreibt die Geschwindigkeit. Ohne die Zusatzangabe (null) wird nur nach der Grundangabe unterschieden;
    /// SuperSpeed+ (10 Gbit/s und mehr) lässt sich dann nicht von SuperSpeed (5 Gbit/s) trennen.
    /// </summary>
    /// <param name="speed">Grundangabe des Hubs: 0 = Low, 1 = Full, 2 = High, 3 = SuperSpeed oder schneller.</param>
    /// <param name="flags">Zusatzangabe des Hubs (V2); null, wenn der Hub sie nicht liefert.</param>
    /// <param name="isHub">Wahr bei Hubs: ein USB-3-Hub erscheint auch mit seiner USB-2-Seite, dort entfällt der Hinweis „könnte schneller“.</param>
    /// <returns>Die Beschreibung; null bei einer unbekannten Grundangabe.</returns>
    public static UsbSpeed? Describe(int speed, uint? flags, bool isHub = false)
    {
        // Der Hub meldet SuperSpeed-Geräte in der Grundangabe nur als „High Speed“; erst die Zusatzangabe verrät, dass sie SuperSpeed laufen.
        if (flags is { } fl && (fl & OperatingAtSuperSpeedOrHigher) != 0)
        {
            speed = 3;
        }
        var plus = flags is { } f1 && (f1 & OperatingAtSuperSpeedPlusOrHigher) != 0;
        var (shortText, name) = speed switch
        {
            0 => ("USB 1.x · 1,5 Mbit/s", "Low Speed (USB 1.x, 1,5 Mbit/s)"),
            1 => ("USB 1.1 · 12 Mbit/s", "Full Speed (USB 1.1, 12 Mbit/s)"),
            2 => ("USB 2.0 · 480 Mbit/s", "High Speed (USB 2.0, 480 Mbit/s)"),
            3 when plus => ("USB 3.1+ · ab 10 Gbit/s", "SuperSpeed+ (USB 3.1 Gen 2 oder schneller, ab 10 Gbit/s)"),
            3 => ("USB 3.0 · 5 Gbit/s", "SuperSpeed (USB 3.x, 5 Gbit/s)"),
            _ => ("", "")
        };
        if (shortText.Length == 0)
        {
            return null;
        }

        var hint = "";
        if (flags is { } f)
        {
            var runsSuper = (f & OperatingAtSuperSpeedOrHigher) != 0;
            if (isHub)
            {
                // keine Bewertung
            }
            else if ((f & CapableOfSuperSpeedOrHigher) != 0 && !runsSuper)
            {
                hint = "Das Gerät kann USB 3 (SuperSpeed), läuft aber nur mit USB-2-Geschwindigkeit: an einen USB-3-Anschluss ohne dazwischenliegenden USB-2-Hub stecken, anderes Kabel prüfen.";
            }
            else if ((f & CapableOfSuperSpeedPlusOrHigher) != 0 && !plus && runsSuper)
            {
                hint = "Das Gerät kann 10 Gbit/s, läuft aber nur mit 5 Gbit/s: Anschluss oder Kabel unterstützen SuperSpeed+ nicht.";
            }
        }
        return new UsbSpeed(shortText, name, hint);
    }
}
