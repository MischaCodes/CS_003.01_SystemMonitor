using SystemMonitor.Domain;
using SystemMonitor.Infrastructure;
using SystemMonitor.Presentation;
using Xunit;

namespace SystemMonitor.Tests;

// Tests für die Reiterüberschriften und Erklärtexte: Kein Reiter darf ohne Beschriftung bleiben,
// und jede Sensorart muss erklärt sein.

/// <summary>Tests für <see cref="Descriptions"/>.</summary>
public class DescriptionTests
{
    // Meldet ein Gerät einen Namen, wird er unverändert (ohne Leerzeichen am Rand) als Überschrift verwendet.
    [Fact]
    public void Name_WirdAlsUeberschriftVerwendet() =>
        Assert.Equal("Intel Core Ultra 9 285HX", Descriptions.TabTitle("/intelcpu/0", "  Intel Core Ultra 9 285HX "));

    // Fehlt der Name (leer oder nur Leerzeichen), entsteht ein Ersatzname aus Geräteart und Kennung – nie eine leere Überschrift.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void FehlenderName_ErgibtErsatzname(string name)
    {
        var title = Descriptions.TabTitle("/lpc/it8613e", name);
        Assert.False(string.IsNullOrWhiteSpace(title));
        Assert.Contains("Mainboard", title);
        Assert.Contains("lpc it8613e", title);
    }

    // Jede Geräteart bekommt eine nicht leere Erklärung, auch unbekannte Geräte.
    [Theory]
    [InlineData("/intelcpu/0", "Prozessor")]
    [InlineData("/gpu-nvidia/0", "Grafik")]
    [InlineData("/ram", "Arbeitsspeicher")]
    [InlineData("/vram", "Virtueller Speicher")]
    [InlineData("/nvme/0", "Datenträger")]
    [InlineData("/battery/0", "Akku")]
    [InlineData("/lpc/nct6798d", "Mainboard")]
    [InlineData("/irgendwas/0", "Gerät")]
    public void Geraeteart_WirdErklaert(string id, string expectedStart)
    {
        var text = Descriptions.DeviceTab(id, "Name");
        Assert.StartsWith(expectedStart, text);
        Assert.Contains(id, text);
    }

    // Jede Sensorart, die angezeigt werden kann, hat eine Erklärung für die Gruppenüberschrift.
    [Fact]
    public void JedeSensorart_HatEineErklaerung()
    {
        foreach (var kind in Enum.GetValues<SensorKind>())
        {
            Assert.True(Descriptions.Kinds.ContainsKey(Formatter.KindText(kind)), $"Keine Erklärung für {kind}");
        }
    }

    // Die Spalten der Sensortabelle sind erklärt (die Überschriften müssen mit den Schlüsseln übereinstimmen).
    [Theory]
    [InlineData("Sensor")]
    [InlineData("Wert")]
    [InlineData("Min")]
    [InlineData("Max")]
    public void SensorSpalten_SindErklaert(string header) =>
        Assert.NotNull(Descriptions.ForColumn(Descriptions.SensorColumns, header));

    // Eine Überschrift ohne Erklärung liefert null statt einer Ausnahme.
    [Fact]
    public void UnbekannteUeberschrift_ErgibtNull() =>
        Assert.Null(Descriptions.ForColumn(Descriptions.SensorColumns, "Unbekannt"));

    // NVMe-SSDs füllen ihren Modellnamen mit NUL-Zeichen und Leerzeichen auf: Das darf nicht als Name zählen.
    [Theory]
    [InlineData("\0\0\0\0", "")]
    [InlineData("   \0  ", "")]
    [InlineData("  Samsung 990 PRO\0\0  ", "Samsung 990 PRO")]
    [InlineData(null, "")]
    public void Namen_WerdenVonSteuerzeichenBereinigt(string? raw, string expected) =>
        Assert.Equal(expected, SensorService.CleanName(raw));

    // Ein bereinigter leerer Name führt zum Ersatznamen mit Kennung, damit gleichartige Geräte unterscheidbar sind.
    [Fact]
    public void LeererNamenGeraete_SindUnterscheidbar()
    {
        var a = Descriptions.TabTitle("/nvme/0", SensorService.CleanName("\0\0\0"));
        var b = Descriptions.TabTitle("/nvme/1", SensorService.CleanName("\0\0\0"));
        Assert.NotEqual(a, b);
        Assert.Contains("nvme 0", a);
    }
}
