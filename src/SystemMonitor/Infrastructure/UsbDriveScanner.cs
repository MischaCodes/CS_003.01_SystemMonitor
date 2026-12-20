using System.Management;
using SystemMonitor.Domain;

namespace SystemMonitor.Infrastructure;

/// <summary>Listet die Laufwerke (Buchstaben) aller per USB angeschlossenen Datenträger per WMI.</summary>
public sealed class UsbDriveScanner
{
    /// <summary>
    /// Folgt der Kette Datenträger → Partition → Laufwerk für alle Datenträger mit USB-Anschluss
    /// (Sticks, externe Platten, Kartenleser mit Karte). Nicht in den Oberflächen-Thread legen.
    /// </summary>
    public List<UsbDrive> Scan()
    {
        var drives = new List<UsbDrive>();
        try
        {
            using var disks = new ManagementObjectSearcher(
                "SELECT * FROM Win32_DiskDrive WHERE InterfaceType = 'USB'");
            foreach (ManagementObject disk in disks.Get())
            {
                using (disk)
                {
                    try
                    {
                        AddDrivesOf(disk, drives);
                    }
                    catch (ManagementException)
                    {
                        // Kartenleser ohne Karte: WMI meldet „Nicht gefunden“. Dieser Datenträger hat kein Laufwerk, die anderen schon.
                    }
                }
            }
        }
        catch (ManagementException)
        {
            // WMI nicht erreichbar: leere Liste. Der nächste Durchlauf versucht es erneut.
        }
        return drives.OrderBy(d => d.Letter, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Hängt die Laufwerke aller Partitionen eines Datenträgers an (Zuordnung über WMI, ohne selbst Kennungen zu maskieren).</summary>
    private static void AddDrivesOf(ManagementObject disk, List<UsbDrive> drives)
    {
        var model = disk["Model"]?.ToString()?.Trim() ?? "";
        foreach (ManagementObject partition in disk.GetRelated("Win32_DiskPartition"))
        {
            using (partition)
            {
                foreach (ManagementObject logical in partition.GetRelated("Win32_LogicalDisk"))
                {
                    using (logical)
                    {
                        drives.Add(new UsbDrive(
                            logical["DeviceID"]?.ToString() ?? "",
                            logical["VolumeName"]?.ToString()?.Trim() ?? "",
                            model,
                            logical["FileSystem"]?.ToString() ?? "",
                            Convert.ToInt64(logical["Size"] ?? 0L),
                            Convert.ToInt64(logical["FreeSpace"] ?? 0L)));
                    }
                }
            }
        }
    }
}
