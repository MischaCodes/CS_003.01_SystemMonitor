using System.IO;
using System.Management;
using SystemMonitor.Domain;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Kennt die physischen Datenträger laut Windows: Name, SSD oder Festplatte, Anschluss, Größe und die zugehörigen
/// Laufwerksbuchstaben. Die Sensor-Bibliothek meldet für manche Laufwerke keinen Namen (z. B. NVMe-SSDs) und kennt weder
/// Buchstaben noch den Typ zuverlässig; Windows weiß das alles und nummeriert die Laufwerke genauso wie die Bibliothek
/// (Laufwerksnummer = Endteil der Geräte-Kennung, z. B. „/nvme/3“ = Laufwerk 3).
/// </summary>
public sealed class DiskCatalog
{
    /// <summary>Angaben zu einem Datenträger.</summary>
    /// <param name="Details">Name, Anschluss, Größe und Laufwerke.</param>
    /// <param name="IsSolidState">Wahr = SSD, falsch = Festplatte, null = Windows weiß es nicht (Typ „Unspecified“).</param>
    public sealed record DiskInfo(DiskDetails Details, bool? IsSolidState)
    {
        /// <summary>Anzeigename laut Windows (z. B. „NVMe CT4000T705SSD3“).</summary>
        public string Name => Details.Name;
    }

    /// <summary>Zuordnung Laufwerksnummer → Angaben.</summary>
    private Dictionary<int, DiskInfo> _disks = new();

    /// <summary>Zeitpunkt der letzten Abfrage.</summary>
    private DateTime _lastQuery = DateTime.MinValue;

    /// <summary>
    /// Mindestabstand zwischen zwei Abfragen. Buchstaben und freier Platz ändern sich, wenn ein Laufwerk
    /// eingebunden oder gefüllt wird; so bleibt die Anzeige auf höchstens 30 Sekunden genau.
    /// </summary>
    private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Liefert die Angaben zu einem Laufwerk anhand der Geräte-Kennung der Sensor-Bibliothek. Ist der Stand älter als
    /// 30 Sekunden, wird zuvor neu bei Windows nachgefragt.
    /// </summary>
    /// <param name="hardwareId">Geräte-Kennung, z. B. „/nvme/3“ oder „/hdd/6“.</param>
    /// <returns>Die Angaben, oder null, wenn Windows das Laufwerk nicht kennt oder die Kennung keine Nummer enthält.</returns>
    public DiskInfo? Find(string hardwareId)
    {
        var tail = hardwareId.TrimEnd('/').Split('/').LastOrDefault();
        if (!int.TryParse(tail, out var number))
        {
            return null;
        }
        if (DateTime.UtcNow - _lastQuery >= MinInterval)
        {
            Refresh();
        }
        return _disks.GetValueOrDefault(number);
    }

    /// <summary>
    /// Fragt alle physischen Datenträger und ihre Partitionen bei Windows ab (Speicherverwaltung, Klassen
    /// MSFT_PhysicalDisk und MSFT_Partition). Schlägt die Abfrage fehl, bleibt der bisherige Stand erhalten.
    /// </summary>
    private void Refresh()
    {
        _lastQuery = DateTime.UtcNow;
        try
        {
            // Zuerst die Laufwerksbuchstaben je Datenträgernummer einsammeln.
            var lettersByDisk = new Dictionary<int, List<string>>();
            using (var partitions = new ManagementObjectSearcher(
                       @"root\Microsoft\Windows\Storage", "SELECT DiskNumber, DriveLetter FROM MSFT_Partition"))
            {
                foreach (var item in partitions.Get())
                {
                    using (item)
                    {
                        // DriveLetter ist der Zeichencode des Buchstabens; 0 = kein Buchstabe zugewiesen.
                        var code = Convert.ToInt32(item["DriveLetter"] ?? 0);
                        if (code > 0 && int.TryParse(item["DiskNumber"]?.ToString(), out var diskNumber))
                        {
                            if (!lettersByDisk.TryGetValue(diskNumber, out var list))
                            {
                                lettersByDisk[diskNumber] = list = new List<string>();
                            }
                            list.Add($"{(char)code}:");
                        }
                    }
                }
            }

            var found = new Dictionary<int, DiskInfo>();
            using var searcher = new ManagementObjectSearcher(
                @"root\Microsoft\Windows\Storage", "SELECT DeviceId, FriendlyName, MediaType, BusType, Size FROM MSFT_PhysicalDisk");
            foreach (var item in searcher.Get())
            {
                using (item)
                {
                    if (!int.TryParse(item["DeviceId"]?.ToString(), out var id))
                    {
                        continue;
                    }
                    // MediaType: 3 = Festplatte (HDD), 4 = SSD, 5 = SCM, 0 = nicht angegeben.
                    var media = Convert.ToInt32(item["MediaType"] ?? 0);
                    bool? solid = media switch { 4 or 5 => true, 3 => false, _ => null };
                    var volumes = (lettersByDisk.GetValueOrDefault(id) ?? new List<string>())
                        .OrderBy(l => l, StringComparer.OrdinalIgnoreCase)
                        .Select(ReadVolume)
                        .ToList();
                    var details = new DiskDetails(
                        SensorService.CleanName(item["FriendlyName"]?.ToString()),
                        BusName(Convert.ToInt32(item["BusType"] ?? 0)),
                        Convert.ToInt64(item["Size"] ?? 0L),
                        volumes);
                    found[id] = new DiskInfo(details, solid);
                }
            }
            _disks = found;
        }
        catch
        {
            // Ohne Speicherverwaltung (oder Rechte) bleibt es bei den Namen und Typen der Sensor-Bibliothek.
        }
    }

    /// <summary>Liest Größe und freien Platz eines Laufwerks; 0/0, wenn es nicht bereit ist (z. B. gesperrt oder leer).</summary>
    /// <param name="letter">Laufwerksbuchstabe mit Doppelpunkt, z. B. „C:“.</param>
    private static VolumeInfo ReadVolume(string letter)
    {
        try
        {
            var drive = new DriveInfo(letter);
            // Der Name des Laufwerks (Datenträgerbezeichnung, z. B. „Windows11“ oder „Workspace“) steht im Dateisystem.
            return drive.IsReady
                ? new VolumeInfo(letter, drive.TotalSize, drive.AvailableFreeSpace, drive.VolumeLabel.Trim())
                : new VolumeInfo(letter, 0, 0);
        }
        catch (IOException)
        {
            return new VolumeInfo(letter, 0, 0);
        }
    }

    /// <summary>Übersetzt den BusType-Code von Windows in einen lesbaren Anschlussnamen.</summary>
    /// <param name="busType">Code laut MSFT_PhysicalDisk.BusType.</param>
    public static string BusName(int busType) => busType switch
    {
        3 => "ATA",
        7 => "USB",
        8 => "RAID",
        10 => "SAS",
        11 => "SATA",
        17 => "NVMe",
        _ => ""
    };
}
