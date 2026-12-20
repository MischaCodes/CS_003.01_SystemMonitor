using System.Management;
using SystemMonitor.Domain;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Liest die Angaben, die das BIOS in den SMBIOS-Tabellen hinterlegt hat (über WMI): BIOS-Version und -Datum, Mainboard,
/// Gerät, Speichermodule und Prozessor. Diese Werte stammen aus dem BIOS, nicht aus Windows-Schätzungen.
/// </summary>
public static class BiosInfo
{
    /// <summary>Abschnittsname für BIOS und Gerät.</summary>
    public const string BiosSection = "BIOS und Gerät";

    /// <summary>Abschnittsname für die Speichermodule.</summary>
    public const string MemorySection = "Arbeitsspeicher-Module (BIOS)";

    /// <summary>Abschnittsname für den Prozessor.</summary>
    public const string CpuSection = "Prozessor (BIOS)";

    /// <summary>Liest alle Angaben. Eine nicht lesbare Tabelle wird übersprungen. Dauert einige hundert Millisekunden.</summary>
    public static List<InfoItem> Read()
    {
        var items = new List<InfoItem>();

        Query("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate, SerialNumber, SMBIOSMajorVersion, SMBIOSMinorVersion FROM Win32_BIOS", bios =>
        {
            items.Add(new(BiosSection, "BIOS Hersteller", Text(bios["Manufacturer"])));
            items.Add(new(BiosSection, "BIOS Version", Text(bios["SMBIOSBIOSVersion"])));
            items.Add(new(BiosSection, "BIOS Datum", Date(bios["ReleaseDate"])));
            items.Add(new(BiosSection, "SMBIOS Version", $"{Text(bios["SMBIOSMajorVersion"])}.{Text(bios["SMBIOSMinorVersion"])}"));
            items.Add(new(BiosSection, "Seriennummer (BIOS)", Text(bios["SerialNumber"])));
        });
        Query("SELECT Manufacturer, Model, SystemSKUNumber FROM Win32_ComputerSystem", system =>
        {
            items.Add(new(BiosSection, "Gerät Hersteller", Text(system["Manufacturer"])));
            items.Add(new(BiosSection, "Gerät Modell", Text(system["Model"])));
            items.Add(new(BiosSection, "Gerät Artikelnummer", Text(system["SystemSKUNumber"])));
        });
        Query("SELECT Manufacturer, Product, Version FROM Win32_BaseBoard", board =>
        {
            items.Add(new(BiosSection, "Mainboard Hersteller", Text(board["Manufacturer"])));
            items.Add(new(BiosSection, "Mainboard Modell", Text(board["Product"])));
            items.Add(new(BiosSection, "Mainboard Version", Text(board["Version"])));
        });
        Query("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L3CacheSize, SocketDesignation FROM Win32_Processor", cpu =>
        {
            items.Add(new(CpuSection, "Name", Text(cpu["Name"])));
            items.Add(new(CpuSection, "Kerne / Threads", $"{Text(cpu["NumberOfCores"])} / {Text(cpu["NumberOfLogicalProcessors"])}"));
            items.Add(new(CpuSection, "Maximaler Takt", $"{Text(cpu["MaxClockSpeed"])} MHz"));
            items.Add(new(CpuSection, "L3-Cache", $"{Text(cpu["L3CacheSize"])} KB"));
            items.Add(new(CpuSection, "Sockel", Text(cpu["SocketDesignation"])));
        });

        var slot = 0;
        Query("SELECT DeviceLocator, Manufacturer, PartNumber, Capacity, Speed, ConfiguredClockSpeed, ConfiguredVoltage FROM Win32_PhysicalMemory", memory =>
        {
            slot++;
            var name = $"Modul {slot} ({Text(memory["DeviceLocator"])})";
            var size = memory["Capacity"] is { } capacity ? $"{Convert.ToInt64(capacity) / (1L << 30)} GB" : "?";
            var volt = memory["ConfiguredVoltage"] is { } mv && Convert.ToInt32(mv) > 0 ? $", {Convert.ToInt32(mv) / 1000.0:0.00} V" : "";
            items.Add(new(MemorySection, name,
                $"{size}, {Text(memory["ConfiguredClockSpeed"])} MT/s (Modul bis {Text(memory["Speed"])}){volt} · {Text(memory["Manufacturer"])} {Text(memory["PartNumber"])}"));
        });
        return items;
    }

    /// <summary>Führt eine WMI-Abfrage aus und ruft für jede Zeile die Auswertung auf; Fehler werden verschluckt.</summary>
    private static void Query(string wql, Action<ManagementObject> each)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(wql);
            foreach (ManagementObject item in searcher.Get())
            {
                using (item)
                {
                    each(item);
                }
            }
        }
        catch
        {
            // Diese Tabelle ist nicht lesbar; die übrigen Abschnitte werden trotzdem angezeigt.
        }
    }

    /// <summary>Wandelt einen WMI-Wert in bereinigten Text um; „–“ bei leeren Werten.</summary>
    private static string Text(object? value)
    {
        var text = SensorService.CleanName(value?.ToString());
        return text.Length > 0 ? text : "–";
    }

    /// <summary>Wandelt ein WMI-Datum („20250114000000.000000+000“) in „14.01.2025“ um.</summary>
    private static string Date(object? value)
    {
        try
        {
            return value is string s && s.Length >= 8
                ? ManagementDateTimeConverter.ToDateTime(s).ToString("dd.MM.yyyy")
                : "–";
        }
        catch
        {
            return "–";
        }
    }
}
