using System.Management;
using SystemMonitor.Domain;

namespace SystemMonitor.Infrastructure;

/// <summary>Liest den Treiber eines einzelnen USB-Geräts (Anbieter, Version, Datum). Die Abfrage ist langsam und läuft nur auf Anforderung.</summary>
public sealed class UsbDriverReader
{
    /// <summary>Fragt den signierten Treiber des Geräts ab; null, wenn Windows keinen kennt oder WMI nicht antwortet.</summary>
    /// <param name="deviceId">Geräte-Kennung (PNPDeviceID).</param>
    public UsbDriverInfo? Read(string deviceId)
    {
        try
        {
            // In WQL-Zeichenketten müssen Rückwärtsstrich und Hochkomma maskiert werden.
            var escaped = deviceId.Replace("\\", "\\\\").Replace("'", "\\'");
            using var searcher = new ManagementObjectSearcher(
                $"SELECT DriverProviderName, DriverVersion, DriverDate, InfName FROM Win32_PnPSignedDriver WHERE DeviceID = '{escaped}'");
            foreach (var item in searcher.Get())
            {
                using (item)
                {
                    var date = item["DriverDate"]?.ToString();
                    var shown = !string.IsNullOrEmpty(date)
                        ? ManagementDateTimeConverter.ToDateTime(date).ToString("dd.MM.yyyy")
                        : "";
                    return new UsbDriverInfo(
                        item["DriverProviderName"]?.ToString() ?? "",
                        item["DriverVersion"]?.ToString() ?? "",
                        shown,
                        item["InfName"]?.ToString() ?? "");
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or ArgumentException or FormatException)
        {
            // Kein Treiber auffindbar: die Detailanzeige lässt die Zeilen dann weg.
        }
        return null;
    }
}
