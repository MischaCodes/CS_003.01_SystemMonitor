using SystemMonitor.Domain;
using Xunit;

namespace SystemMonitor.Tests;

public class VendorTableTests
{
    [Fact]
    public void Lookup_findet_24_28_und_36_Bit_Eintraege_und_nimmt_den_laengsten()
    {
        var table = new OuiTable(new[] { "3CBBCC\tGrob", "3CBBCCD\tMittel", "3CBBCCDEF\tFein", "kaputt" });
        Assert.Equal("Grob", table.Lookup("3C:BB:CC:00:00:01"));
        Assert.Equal("Mittel", table.Lookup("3C-BB-CC-D0-00-01"));
        Assert.Equal("Fein", table.Lookup("3cbbccdef123"));
        Assert.Equal(3, table.Count);
    }

    [Fact]
    public void Lokal_administrierte_Adressen_haben_keinen_Hersteller()
    {
        var table = new OuiTable(new[] { "3CBBCC\tHersteller", "A2BBCC\tFalsch" });
        Assert.Equal("", table.Lookup("A2:BB:CC:00:00:01"));
        Assert.True(OuiTable.IsLocallyAdministered("A2:BB:CC:00:00:01"));
        Assert.False(OuiTable.IsLocallyAdministered("3C:BB:CC:00:00:01"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12:34")]
    [InlineData("ZZ:ZZ:ZZ:00:00:00")]
    public void Ungueltige_Adressen_liefern_leer(string mac) =>
        Assert.Equal("", new OuiTable(new[] { "3CBBCC\tX" }).Lookup(mac));

    [Fact]
    public void Eingebettete_IEEE_Liste_ist_geladen()
    {
        Assert.True(OuiTable.Default.Count > 30000);
        Assert.Contains("Apple", OuiTable.Default.Lookup("3C:22:FB:00:00:00"));
    }

    [Fact]
    public void Eingebettete_Bluetooth_Listen_sind_geladen()
    {
        Assert.Equal("Apple, Inc.", BluetoothTables.Company(0x004C));
        Assert.NotEqual("", BluetoothTables.Service(0x180F));
        Assert.Equal("", BluetoothTables.Company(65000));
    }
}
