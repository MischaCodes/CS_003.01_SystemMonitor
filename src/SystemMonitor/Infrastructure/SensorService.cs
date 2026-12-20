using System.Security.Principal;
using LibreHardwareMonitor.Hardware;
using SystemMonitor.Domain;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Liest alle Hardware-Sensoren über LibreHardwareMonitor (CPU, GPU, Mainboard, Speicher, SSD, Akku ...).
/// Für Lüfter, Spannungen und viele Temperaturen greift die Bibliothek auf Hardware-Register zu;
/// das klappt nur mit Administratorrechten (und für Mainboard-Chips mit dem PawnIO-Treiber).
/// </summary>
public sealed class SensorService : IDisposable
{
    private readonly Computer _computer;

    /// <summary>Namen und Typen der Datenträger laut Windows (ergänzt, was die Sensor-Bibliothek nicht liefert).</summary>
    private readonly DiskCatalog _disks = new();

    /// <summary>
    /// Kleinste und größte Temperatur seit Programmstart für Sensoren, deren Wert aus der SMART-Seite statt von der
    /// Bibliothek stammt (die Bibliothek liefert dort nur 0). Schlüssel = Sensorkennung.
    /// </summary>
    private readonly Dictionary<string, (float Min, float Max)> _smartRange = new();

    /// <summary>Wahr, wenn das Programm mit Administratorrechten läuft.</summary>
    public static bool IsAdministrator
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    /// <summary>Fehlertext, falls die Sensor-Bibliothek nicht gestartet werden konnte; sonst leer.</summary>
    public string Error { get; private set; } = "";

    /// <summary>Öffnet die Sensor-Bibliothek und schaltet alle für dieses Projekt relevanten Gerätegruppen ein.</summary>
    public SensorService()
    {
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = true,   // Lüfter und Spannungen kommen meist vom Super-I/O-Chip bzw. Embedded Controller.
            IsControllerEnabled = true,    // Lüfter-/Beleuchtungs-Controller (z. B. an USB).
            IsStorageEnabled = true,       // SSD-Temperaturen.
            IsBatteryEnabled = true,       // Akkuspannung, Ladezustand, Lade-/Entladeleistung.
            IsNetworkEnabled = false,      // Netzwerk erledigt NetworkService selbst.
            IsPsuEnabled = false           // Netzteile mit Datenschnittstelle gibt es im Laptop nicht.
        };

        try
        {
            _computer.Open();
        }
        catch (Exception ex)
        {
            // Ohne Rechte/Treiber bleibt die Liste leer; das Programm läuft trotzdem weiter.
            Error = ex.Message;
        }
    }

    /// <summary>
    /// Aktualisiert alle Geräte und liefert die aktuellen Messwerte aller Sensoren.
    /// Diese Methode dauert je nach Hardware einige hundert Millisekunden und
    /// gehört deshalb nicht in den Oberflächen-Thread.
    /// </summary>
    public List<SensorReading> Read()
    {
        var result = new List<SensorReading>();
        try
        {
            foreach (var hardware in _computer.Hardware)
            {
                Collect(hardware, result);
            }
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        return result;
    }

    /// <summary>
    /// Aktualisiert ein Gerät samt Untergeräten (z. B. Mainboard → Super-I/O-Chip) rekursiv
    /// und sammelt dessen Sensorwerte in die Ergebnisliste.
    /// </summary>
    private void Collect(IHardware hardware, List<SensorReading> result)
    {
        hardware.Update();

        // Gerätename und -typ: Bei Datenträgern ergänzt Windows einen fehlenden Namen und sagt, ob es eine SSD ist.
        var hardwareId = hardware.Identifier.ToString();
        var hardwareName = CleanName(hardware.Name);
        bool? solidState = null;
        DiskDetails? diskDetails = null;
        if (hardware.HardwareType == HardwareType.Storage)
        {
            var disk = _disks.Find(hardwareId);
            diskDetails = disk?.Details;
            if (hardwareName.Length == 0 && disk is { Name.Length: > 0 })
            {
                hardwareName = disk.Name;
            }
            // Windows kennt den Typ; sonst gelten NVMe- und als SSD erkannte Laufwerke als SSD, alles andere als „andere“.
            solidState = disk?.IsSolidState ?? (hardwareId.StartsWith("/nvme", StringComparison.OrdinalIgnoreCase)
                                                || hardwareId.StartsWith("/ssd", StringComparison.OrdinalIgnoreCase));
        }

        // Rückfall für NVMe-SSDs, bei denen die Bibliothek nur 0 °C liefert: Temperaturen direkt aus der SMART-Seite lesen.
        NvmeSmart.Temperatures? smart = null;
        var smartTried = false;

        foreach (var sensor in hardware.Sensors)
        {
            var name = CleanName(sensor.Name);
            float? value = sensor.Value, min = sensor.Min, max = sensor.Max;

            if (hardware.HardwareType == HardwareType.Storage && sensor.SensorType == SensorType.Temperature
                && value is null or <= 0 && SmartSlot(name) is { } slot)
            {
                if (!smartTried)
                {
                    smartTried = true;
                    smart = int.TryParse(hardwareId.TrimEnd('/').Split('/').Last(), out var number) && hardwareId.StartsWith("/nvme")
                        ? NvmeSmart.Read(number) : null;
                }
                var replacement = smart is null ? null : slot == 0 ? smart.Composite : slot <= smart.Sensors.Count ? smart.Sensors[slot - 1] : null;
                if (replacement is { } degrees)
                {
                    value = degrees;
                    var key = sensor.Identifier.ToString();
                    var range = _smartRange.TryGetValue(key, out var known) ? (Math.Min(known.Min, degrees), Math.Max(known.Max, degrees)) : (degrees, degrees);
                    _smartRange[key] = range;
                    (min, max) = (range.Item1, range.Item2);
                }
            }

            result.Add(new SensorReading(
                sensor.Identifier.ToString(), hardwareId, hardwareName, name, MapKind(sensor.SensorType),
                value, min, max, solidState, diskDetails));
        }
        foreach (var sub in hardware.SubHardware)
        {
            Collect(sub, result);
        }
    }

    /// <summary>
    /// Ordnet einen Temperatursensor einer NVMe-SSD seinem Platz in der SMART-Seite zu: 0 = „Composite Temperature“,
    /// 1–8 = „Temperature #1“ bis „#8“. Warn- und Grenzwerte und alle anderen Namen gehören nicht dazu (null).
    /// </summary>
    /// <param name="sensorName">Bereinigter Sensorname der Bibliothek.</param>
    public static int? SmartSlot(string sensorName)
    {
        if (sensorName.Equals("Composite Temperature", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }
        const string prefix = "Temperature #";
        return sensorName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
               && int.TryParse(sensorName[prefix.Length..], out var n) && n is >= 1 and <= 8 ? n : null;
    }

    /// <summary>Gibt Treiber und Hardwarezugriffe wieder frei.</summary>
    public void Dispose() => _computer.Close();

    /// <summary>
    /// Entfernt Steuerzeichen und Leerraum am Rand aus einem Namen. Manche Geräte (z. B. NVMe-SSDs) füllen ihren
    /// Modellnamen mit NUL-Zeichen oder Leerzeichen auf; ohne Bereinigung erschienen solche Namen als leer.
    /// </summary>
    /// <param name="name">Der gemeldete Name; null wird wie leer behandelt.</param>
    /// <returns>Der bereinigte Name, möglicherweise leer.</returns>
    public static string CleanName(string? name) =>
        string.IsNullOrEmpty(name) ? "" : new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();

    /// <summary>
    /// Übersetzt die Sensorart der Bibliothek in die eigene Domain-Sensorart.
    /// So kennt keine höhere Schicht LibreHardwareMonitor.
    /// </summary>
    private static SensorKind MapKind(SensorType type) => type switch
    {
        SensorType.Temperature => SensorKind.Temperature,
        SensorType.Fan => SensorKind.Fan,
        SensorType.Control => SensorKind.FanControl,
        SensorType.Voltage => SensorKind.Voltage,
        SensorType.Current => SensorKind.Current,
        SensorType.Power => SensorKind.Power,
        SensorType.Load => SensorKind.Load,
        SensorType.Clock => SensorKind.Clock,
        SensorType.Level => SensorKind.Level,
        SensorType.Data or SensorType.SmallData => SensorKind.Data,
        SensorType.Energy => SensorKind.Energy,
        _ => SensorKind.Other
    };
}
