using SystemMonitor.Infrastructure;
using Xunit;

namespace SystemMonitor.Tests;

/// <summary>Prüft das Auswerten der NVMe-SMART-Seite und die Zuordnung der Sensornamen (ohne Hardwarezugriff).</summary>
public class NvmeSmartTests
{
    /// <summary>Baut eine künstliche Health-Seite mit den angegebenen Temperaturen (°C; 0 = Sensor fehlt).</summary>
    private static byte[] Log(int compositeCelsius, params int[] sensorCelsius)
    {
        var log = new byte[512];
        BitConverter.GetBytes((ushort)(compositeCelsius + 273)).CopyTo(log, 1);
        for (var i = 0; i < sensorCelsius.Length; i++)
        {
            BitConverter.GetBytes((ushort)(sensorCelsius[i] == 0 ? 0 : sensorCelsius[i] + 273)).CopyTo(log, 200 + 2 * i);
        }
        return log;
    }

    [Fact]
    public void Composite_and_sensors_are_converted_from_kelvin()
    {
        var t = NvmeSmart.ParseHealthLog(Log(43, 34, 40, 0, 51));
        Assert.NotNull(t);
        Assert.Equal(43, t!.Composite);
        Assert.Equal(new int?[] { 34, 40, null, 51, null, null, null, null }, t.Sensors);
    }

    [Fact]
    public void Zero_kelvin_means_not_available() => Assert.Null(NvmeSmart.ParseHealthLog(new byte[512]));

    [Fact]
    public void Absurd_temperature_is_rejected() => Assert.Null(NvmeSmart.ParseHealthLog(Log(400)));

    [Fact]
    public void Short_log_is_rejected() => Assert.Null(NvmeSmart.ParseHealthLog(new byte[100]));

    [Theory]
    [InlineData("Composite Temperature", 0)]
    [InlineData("composite temperature", 0)]
    [InlineData("Temperature #1", 1)]
    [InlineData("Temperature #8", 8)]
    public void Sensor_names_map_to_smart_slots(string name, int slot) => Assert.Equal(slot, SensorService.SmartSlot(name));

    [Theory]
    [InlineData("Warning Temperature")]
    [InlineData("Critical Temperature")]
    [InlineData("Temperature #9")]
    [InlineData("Temperature #0")]
    [InlineData("Temperature")]
    [InlineData("CPU Package")]
    public void Other_names_have_no_slot(string name) => Assert.Null(SensorService.SmartSlot(name));
}
