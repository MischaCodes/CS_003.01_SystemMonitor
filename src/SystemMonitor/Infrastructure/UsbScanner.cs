using System.Management;
using SystemMonitor.Domain;

namespace SystemMonitor.Infrastructure;

/// <summary>Listet die aktuell angeschlossenen USB-Geräte per WMI (Windows Management Instrumentation).</summary>
public sealed class UsbScanner
{
    private readonly UsbSpeedReader _speeds = new();

    /// <summary>Wahr bei USB-Hubs (Treiberdienst „usbhub“/„usbhub3“): sie melden sich bei USB 3 zusätzlich mit ihrer USB-2-Seite.</summary>
    private static bool IsHub(string service, string pnpClass) =>
        service.StartsWith("USBHUB", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Fragt alle vorhandenen Plug-and-Play-Geräte ab, deren ID mit „USB“ beginnt
    /// (Hubs, Controller, Sticks, Mäuse ...). Die Abfrage dauert ~100 ms und gehört nicht in den Oberflächen-Thread.
    /// </summary>
    public List<UsbDevice> Scan()
    {
        var devices = new List<UsbDevice>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT PNPDeviceID, Name, Manufacturer, Status, PNPClass, Service, ConfigManagerErrorCode, HardwareID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB%'");
            foreach (var item in searcher.Get())
            {
                using (item)
                {
                    var id = item["PNPDeviceID"]?.ToString() ?? "";
                    devices.Add(new UsbDevice(
                        id,
                        item["Name"]?.ToString() ?? "(unbekannt)",
                        item["Manufacturer"]?.ToString() ?? "",
                        item["Status"]?.ToString() ?? "",
                        item["PNPClass"]?.ToString() ?? "",
                        item["Service"]?.ToString() ?? "",
                        Convert.ToInt32(item["ConfigManagerErrorCode"] ?? 0),
                        (item["HardwareID"] as string[])?.FirstOrDefault() ?? "",
                        // Teilfunktionen („…&MI_00“) stecken nicht an einem Hub; Hubs selbst melden ihre Geschwindigkeit an ihrem Elternanschluss.
                        id.Contains("&MI_", StringComparison.OrdinalIgnoreCase) || !id.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase)
                            ? null : _speeds.Read(id, IsHub(item["Service"]?.ToString() ?? "", item["PNPClass"]?.ToString() ?? ""))));
                }
            }
        }
        catch (ManagementException)
        {
            // WMI nicht erreichbar: leere Liste. Der nächste Durchlauf versucht es erneut.
        }
        _speeds.Forget(devices.Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase));
        return devices;
    }
}
