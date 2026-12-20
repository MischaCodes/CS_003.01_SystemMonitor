using System.Diagnostics.Eventing.Reader;
using SystemMonitor.Domain;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Liest das Windows-Ereignisprotokoll „WLAN-AutoConfig“. Es enthält auch Verbindungsabbrüche
/// aus der Zeit, in der dieses Programm nicht lief – nützlich zur nachträglichen Ursachensuche.
/// </summary>
public static class WindowsWlanLog
{
    private const string LogName = "Microsoft-Windows-WLAN-AutoConfig/Operational";

    /// <summary>
    /// Ereignis-IDs: 8001 verbunden, 8002 Verbindung fehlgeschlagen, 8003 getrennt,
    /// 11004/11005 Sicherheitsanmeldung fehlgeschlagen bzw. erfolgreich.
    /// </summary>
    private const string Query = "*[System[(EventID=8001 or EventID=8002 or EventID=8003 or EventID=11004 or EventID=11005)]]";

    /// <summary>Lädt die letzten Einträge (neueste zuerst).</summary>
    /// <param name="max">Höchstzahl der Einträge.</param>
    public static List<MonitorEvent> Load(int max)
    {
        var result = new List<MonitorEvent>();
        try
        {
            // Reverse-Richtung: neueste Einträge zuerst, damit „max“ die jüngsten liefert.
            var query = new EventLogQuery(LogName, PathType.LogName, Query) { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            for (var record = reader.ReadEvent(); record is not null && result.Count < max; record = reader.ReadEvent())
            {
                using (record)
                {
                    // Nur die erste Zeile der Meldung anzeigen; der Rest sind Adapter- und GUID-Angaben.
                    var text = (record.FormatDescription() ?? $"Ereignis {record.Id}").Split('\n')[0].Trim();
                    result.Add(new MonitorEvent(record.TimeCreated ?? DateTime.MinValue, "Windows-Protokoll",
                        OsiLayer.PhysicalLink, $"[{record.Id}] {text}"));
                }
            }
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException)
        {
            result.Add(new MonitorEvent(DateTime.Now, "Windows-Protokoll", OsiLayer.None,
                $"Protokoll nicht lesbar: {ex.Message}"));
        }
        return result;
    }
}
