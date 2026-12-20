using SystemMonitor.Domain;
using Xunit;

namespace SystemMonitor.Tests;

// Tests für das Ausblenden von Hubs und Teilfunktionen in der USB-Geräteliste.

/// <summary>Tests für <see cref="UsbFilter"/>.</summary>
public class UsbFilterTests
{
    private static UsbDevice Dev(string id, string cls, string service = "") => new(id, id, "", "OK", cls, service);

    // Hubs, Verbundgeräte und die Adapter-Schicht verschwinden; Stick und Kamera bleiben.
    [Fact]
    public void Hubs_Verbundgeraete_Adapter_WerdenAusgeblendet()
    {
        var all = new[]
        {
            Dev(@"USB\ROOT_HUB30\1", "USB"),
            Dev(@"USB\VID_1&PID_1\A", "USB"),                       // Verbundgerät der Kamera
            Dev(@"USB\VID_1&PID_1&MI_00\B", "Camera"),
            Dev(@"USB\VID_2&PID_2\C", "SCSIAdapter"),
            Dev(@"USBSTOR\DISK&VEN_X\D", "DiskDrive"),
            Dev(@"USB4\VIRTUAL_POWER_PDO\7", "")                    // Eintrag des USB4-Controllers
        };
        var shown = UsbFilter.RealDevices(all).Select(d => d.Class).OrderBy(c => c).ToArray();
        Assert.Equal(new[] { "Camera", "DiskDrive" }, shown);
    }

    // Hat ein Gerät nur generische Eingabe-Teilfunktionen (einfache Maus), bleibt genau eine stehen – die mit der kleinsten Nummer.
    [Fact]
    public void NurGenerischeEingabe_BehaeltEineTeilfunktion()
    {
        var all = new[]
        {
            Dev(@"USB\VID_3&PID_3&MI_01\X", "HIDClass", "HidUsb"),
            Dev(@"USB\VID_3&PID_3&MI_00\X", "HIDClass", "HidUsb"),
            Dev(@"USB\VID_3&PID_3\Y", "USB")
        };
        var shown = UsbFilter.RealDevices(all);
        Assert.Single(shown);
        Assert.Contains("MI_00", shown[0].Id);
    }

    // Hat das Gerät daneben eine eigene Funktion (Tastatur mit eigenem Treiber), entfallen die generischen Teilfunktionen ganz.
    [Fact]
    public void GenerischeEingabe_EntfaelltWennGeraetSonstSichtbarIst()
    {
        var all = new[]
        {
            Dev(@"USB\VID_4&PID_4&MI_00\X", "HIDClass", "HidUsb"),
            Dev(@"USB\VID_4&PID_4&MI_01\X", "HIDClass", "mshidkmdf")
        };
        var shown = UsbFilter.RealDevices(all);
        Assert.Single(shown);
        Assert.Contains("MI_01", shown[0].Id);
    }
}
