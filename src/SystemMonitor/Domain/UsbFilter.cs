using System.Text.RegularExpressions;

namespace SystemMonitor.Domain;

/// <summary>
/// Trennt die „echten“ USB-Geräte (Stick, Maus, Kamera, Bluetooth ...) von der Technik dahinter
/// (Hubs, Controller, Verbundgeräte, Adapter-Schichten und generische Eingabe-Teilfunktionen).
/// </summary>
public static partial class UsbFilter
{
    /// <summary>Geräteklasse der Hubs, Root-Hubs, Controller und Verbundgeräte.</summary>
    private const string HubClass = "USB";

    /// <summary>Geräteklasse der Adapter-Schicht, über die Windows Massenspeicher (UAS) anspricht; die Platte selbst steht separat da.</summary>
    private const string StorageAdapterClass = "SCSIAdapter";

    /// <summary>Treiberdienst, der jede einzelne Eingabe-Teilfunktion (Schnittstelle) eines Geräts bedient.</summary>
    private const string GenericInputService = "HidUsb";

    /// <summary>Teilfunktionen tragen „&amp;MI_00“, „&amp;MI_01“ ... in der Kennung.</summary>
    [GeneratedRegex("&MI_[0-9A-Fa-f]{2}", RegexOptions.IgnoreCase)]
    private static partial Regex InterfaceSuffix();

    /// <summary>Technik hinter den Geräten: Hub-Klasse, Adapter-Schicht, USB4-Controller-Eintrag oder generische Eingabe-Teilfunktion.</summary>
    private static bool IsPlumbing(UsbDevice d) =>
        d.Class == HubClass || d.Class == StorageAdapterClass || d.Service == GenericInputService
        || d.Id.StartsWith(@"USB4\", StringComparison.OrdinalIgnoreCase);

    /// <summary>Kennung des physischen Geräts: Hersteller- und Produktnummer ohne Teilfunktions-Anhang.</summary>
    private static string DeviceKey(UsbDevice d)
    {
        var parts = d.Id.Split('\\');
        return InterfaceSuffix().Replace(string.Join('\\', parts.Take(2)), "");
    }

    /// <summary>
    /// Liefert die Geräte ohne Hubs, Controller, Verbundgeräte, Adapter-Schichten und Teilfunktionen. Hat ein Gerät
    /// ausschließlich generische Eingabe-Teilfunktionen (z. B. eine einfache Maus), bleibt eine davon stehen,
    /// damit es nicht ganz verschwindet.
    /// </summary>
    /// <param name="devices">Alle von Windows gemeldeten USB-Einträge.</param>
    public static IReadOnlyList<UsbDevice> RealDevices(IReadOnlyList<UsbDevice> devices)
    {
        var shown = devices.Where(d => !IsPlumbing(d)).ToList();
        var coveredKeys = shown.Select(DeviceKey).ToHashSet();
        var rescued = devices
            .Where(d => d.Service == GenericInputService && d.Class != HubClass && !coveredKeys.Contains(DeviceKey(d)))
            .GroupBy(DeviceKey)
            .Select(g => g.OrderBy(d => d.Id, StringComparer.OrdinalIgnoreCase).First());
        shown.AddRange(rescued);
        return shown;
    }
}
