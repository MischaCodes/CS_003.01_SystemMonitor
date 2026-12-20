using SystemMonitor.Domain;
using SystemMonitor.Presentation;
using Xunit;

namespace SystemMonitor.Tests;

// Tests für die festen Spaltenbreiten der Sensortabellen: Der breiteste mögliche Wert jeder Sensorart muss in die
// Spalte passen, damit sich die Breite beim Aktualisieren der Werte nie ändern muss (kein Springen).

/// <summary>Tests für <see cref="ColumnSizer"/> und <see cref="Formatter.WidestValue"/>.</summary>
public class ColumnTests
{
    /// <summary>WPF-Messungen brauchen einen STA-Thread.</summary>
    private static void OnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
        {
            throw new Xunit.Sdk.XunitException(error.ToString());
        }
    }

    private static ColumnSizer NewSizer() => new(new System.Windows.Controls.DataGrid(), 1.0);

    // Ein längerer Text ergibt eine breitere Spalte.
    [Fact]
    public void LaengererText_IstBreiter() => OnSta(() =>
    {
        var sizer = NewSizer();
        Assert.True(sizer.ColumnWidth(["99999 U/min"]) > sizer.ColumnWidth(["5 U/min"]));
    });

    // Die Spalte richtet sich nach dem breitesten von mehreren Texten, nicht nach dem ersten oder letzten.
    [Fact]
    public void Spalte_RichtetSichNachDemBreitestenText() => OnSta(() =>
    {
        var sizer = NewSizer();
        var wide = sizer.ColumnWidth(["1", "99999 U/min", "2"]);
        Assert.Equal(sizer.ColumnWidth(["99999 U/min"]), wide);
    });

    // Für jede Sensorart gilt: Der „breiteste Wert“ ist mindestens so breit wie jeder übliche formatierte Wert.
    [Theory]
    [InlineData(SensorKind.Temperature, 0f)]
    [InlineData(SensorKind.Temperature, 99.9f)]
    [InlineData(SensorKind.Fan, 8888f)]
    [InlineData(SensorKind.Fan, 0f)]
    [InlineData(SensorKind.FanControl, 100f)]
    [InlineData(SensorKind.Load, 100f)]
    [InlineData(SensorKind.Voltage, 1.234f)]
    [InlineData(SensorKind.Voltage, 19.456f)]
    [InlineData(SensorKind.Current, 3.2f)]
    [InlineData(SensorKind.Power, 250.5f)]
    [InlineData(SensorKind.Clock, 5700f)]
    [InlineData(SensorKind.Data, 64f)]
    [InlineData(SensorKind.Energy, 90000f)]
    public void BreitesterWert_PasstFuerUeblicheWerte(SensorKind kind, float value) => OnSta(() =>
    {
        var sizer = NewSizer();
        var actual = sizer.TextWidth(Formatter.Value(kind, value));
        var widest = sizer.TextWidth(Formatter.WidestValue(kind));
        Assert.True(widest >= actual, $"{kind}: '{Formatter.Value(kind, value)}' ist breiter als der Höchstwert '{Formatter.WidestValue(kind)}'");
    });

    // Fehlende Werte erscheinen als „–“ und dürfen die Spalte nicht verbreitern.
    [Fact]
    public void FehlenderWert_IstSchmalerAlsHoechstwert() => OnSta(() =>
    {
        var sizer = NewSizer();
        Assert.True(sizer.TextWidth(Formatter.Value(SensorKind.Fan, null)) < sizer.TextWidth(Formatter.WidestValue(SensorKind.Fan)));
    });
}
