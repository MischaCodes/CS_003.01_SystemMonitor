using System.Management;
using SystemMonitor.Domain;

namespace SystemMonitor.Infrastructure;

/// <summary>Listet die aktuell angeschlossenen USB-Geräte per WMI (Windows Management Instrumentation).</summary>
public sealed class UsbScanner
{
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
                    devices.Add(new UsbDevice(
                        item["PNPDeviceID"]?.ToString() ?? "",
                        item["Name"]?.ToString() ?? "(unbekannt)",
                        item["Manufacturer"]?.ToString() ?? "",
                        item["Status"]?.ToString() ?? "",
                        item["PNPClass"]?.ToString() ?? "",
                        item["Service"]?.ToString() ?? "",
                        Convert.ToInt32(item["ConfigManagerErrorCode"] ?? 0),
                        (item["HardwareID"] as string[])?.FirstOrDefault() ?? ""));
                }
            }
        }
        catch (ManagementException)
        {
            // WMI nicht erreichbar: leere Liste. Der nächste Durchlauf versucht es erneut.
        }
        return devices;
    }
}
