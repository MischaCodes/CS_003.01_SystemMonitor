using SystemMonitor.Infrastructure;
using SystemMonitor.Presentation;
using Xunit;

namespace SystemMonitor.Tests;

/// <summary>Prüft die Einteilung der Datenträger in „SSD“ und „Festplatten“ und die Kennungs-Auswertung.</summary>
public class DiskGroupTests
{
    private static string Title(string id, bool? solid) => Descriptions.DeviceGroups[Descriptions.GroupOf(id, solid)].Title;

    [Theory]
    [InlineData("/nvme/0", true, "SSD")]
    [InlineData("/hdd/6", false, "Festplatten")]
    [InlineData("/hdd/7", true, "SSD")]          // Windows erkennt eine SSD, die die Bibliothek „hdd“ nennt.
    [InlineData("/nvme/9", null, "SSD")]         // Typ unbekannt: Standard ist SSD.
    public void Drives_go_to_ssd_or_hdd(string id, bool? solid, string expected) =>
        Assert.Equal(expected, Title(id, solid));

    [Theory]
    [InlineData("/intelcpu/0", "Prozessor")]
    [InlineData("/ram", "Memory")]
    [InlineData("/vram", "Memory")]
    [InlineData("/battery/BIF0_9_1", "Akku")]
    public void Other_devices_keep_their_group(string id, string expected) =>
        Assert.Equal(expected, Title(id, null));

    [Fact]
    public void Every_group_index_exists()
    {
        foreach (var id in new[] { "/intelcpu/0", "/gpu-nvidia/0", "/ram", "/nvme/1", "/hdd/2", "/battery/x", "/lpc/it8613e", "/etwas" })
        {
            foreach (var solid in new bool?[] { null, true, false })
            {
                Assert.InRange(Descriptions.GroupOf(id, solid), 0, Descriptions.DeviceGroups.Count - 1);
            }
        }
    }

    [Fact]
    public void Id_without_number_is_unknown() => Assert.Null(new DiskCatalog().Find("/ram"));
}
