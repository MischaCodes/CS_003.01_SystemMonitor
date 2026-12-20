using SystemMonitor.Domain;
using SystemMonitor.Presentation;
using Xunit;

namespace SystemMonitor.Tests;

/// <summary>Prüft die natürliche Sortierung („Core #2“ vor „Core #10“) und die Texte zu Datenträgern.</summary>
public class NaturalOrderTests
{
    [Fact]
    public void Numbers_are_ordered_by_value()
    {
        var names = new[] { "Core #10", "Core #2", "Core #1", "Core #11", "Core #3" };
        var sorted = names.OrderBy(n => n, NaturalComparer.Instance).ToArray();
        Assert.Equal(new[] { "Core #1", "Core #2", "Core #3", "Core #10", "Core #11" }, sorted);
    }

    [Fact]
    public void Device_ids_are_ordered_by_number() =>
        Assert.Equal(new[] { "/nvme/0", "/nvme/3", "/nvme/9", "/nvme/10", "/nvme/11" },
            new[] { "/nvme/10", "/nvme/0", "/nvme/11", "/nvme/9", "/nvme/3" }.OrderBy(n => n, NaturalComparer.Instance));

    [Theory]
    [InlineData("a", "b", -1)]
    [InlineData("B", "a", 1)]
    [InlineData("core 1", "CORE 1", 0)]
    [InlineData("Core #002", "Core #2", 0)]       // führende Nullen zählen nicht
    [InlineData("Core", "Core #1", -1)]            // Anfang eines Textes kommt zuerst
    [InlineData("99999999999999999999", "100000000000000000000", -1)]   // kein Überlauf bei sehr langen Zahlen
    public void Compare_gives_expected_sign(string a, string b, int sign) =>
        Assert.Equal(sign, Math.Sign(NaturalComparer.Instance.Compare(a, b)));

    [Fact]
    public void Null_counts_as_empty() => Assert.True(NaturalComparer.Instance.Compare(null, "a") < 0);

    [Fact]
    public void Rows_are_grouped_by_kind_then_naturally_by_name()
    {
        var comparer = new SensorRowComparer(byKindFirst: true);
        var temp10 = new SensorRow { Name = "Core #10", KindText = "Temperatur" };
        var temp2 = new SensorRow { Name = "Core #2", KindText = "Temperatur" };
        var load1 = new SensorRow { Name = "Core #1", KindText = "Auslastung" };
        Assert.True(comparer.Compare(temp2, temp10) < 0);
        Assert.True(comparer.Compare(load1, temp2) < 0);    // „Auslastung“ vor „Temperatur“
        Assert.True(new SensorRowComparer(false).Compare(load1, temp2) < 0);   // ohne Art: Core #1 vor Core #2
    }

    [Fact]
    public void Voltages_are_ordered_total_then_performance_cores_then_efficiency_cores()
    {
        var names = new[] { "E-Core #10", "P-Core #8", "E-Core #2", "CPU Core", "P-Core #2", "E-Core #1", "P-Core #1" };
        var rows = names.Select(n => new SensorRow { Name = n, KindText = "Spannung" }).ToList();
        rows.Sort((x, y) => new SensorRowComparer(false).Compare(x, y));
        Assert.Equal(
            new[] { "CPU Core", "P-Core #1", "P-Core #2", "P-Core #8", "E-Core #1", "E-Core #2", "E-Core #10" },
            rows.Select(r => r.Name));
    }

    [Fact]
    public void Disk_summary_shows_letters_size_and_usage()
    {
        var disk = new DiskDetails("Test", "NVMe", 4L << 40,
            new[] { new VolumeInfo("C:", 1L << 40, 1L << 39), new VolumeInfo("D:", 0, 0) });
        var text = Formatter.DiskSummary(disk, true);
        Assert.Contains("NVMe", text);
        Assert.Contains("SSD", text);
        Assert.Contains("4 TB", text);
        Assert.Contains("C: (1 TB, 50 % belegt)", text);
        Assert.Contains("D:", text);
        Assert.Equal("C:, D:", Formatter.Letters(disk));
    }

    [Fact]
    public void Volume_names_appear_next_to_the_letters()
    {
        var disk = new DiskDetails("Test", "NVMe", 4L << 40, new[]
        {
            new VolumeInfo("C:", 1L << 40, 1L << 39, "Windows11"),
            new VolumeInfo("D:", 2L << 40, 2L << 40, "Workspace"),
            new VolumeInfo("E:", 0, 0)   // ohne Namen: nur der Buchstabe
        });
        Assert.Equal("C: Windows11, D: Workspace, E:", Formatter.Letters(disk));
        var text = Formatter.DiskSummary(disk, true);
        Assert.Contains("C: Windows11 (1 TB, 50 % belegt)", text);
        Assert.Contains("D: Workspace (2 TB, 0 % belegt)", text);
    }

    [Fact]
    public void Disk_without_letter_says_so()
    {
        var disk = new DiskDetails("Test", "USB", 2L << 40, Array.Empty<VolumeInfo>());
        Assert.Contains("kein Laufwerksbuchstabe", Formatter.DiskSummary(disk, false));
        Assert.Contains("Festplatte", Formatter.DiskSummary(disk, false));
        Assert.Equal("", Formatter.Letters(disk));
    }

    [Fact]
    public void Level_sensors_are_called_belegung() => Assert.Equal("Belegung", Formatter.KindText(SensorKind.Level));
}
