using SystemMonitor.Presentation;
using Xunit;

namespace SystemMonitor.Tests;

// Tests für die lesbare Darstellung von USB-Geräten (Art und Zustand).

/// <summary>Tests für <see cref="Formatter.UsbKind"/> und <see cref="Formatter.UsbState"/>.</summary>
public class UsbFormatTests
{
    // Bekannte Windows-Klassen erhalten deutsche Namen; unbekannte bleiben sichtbar, leere heißen „Unbekannt“.
    [Theory]
    [InlineData("Mouse", "Maus")]
    [InlineData("DiskDrive", "Datenträger")]
    [InlineData("USB", "USB-Hub / Controller")]
    [InlineData("", "Unbekannt")]
    [InlineData("Fantasie", "Fantasie")]
    public void Art_WirdUebersetzt(string deviceClass, string expected) =>
        Assert.Equal(expected, Formatter.UsbKind(deviceClass));

    // Ohne Fehlercode zählt der Status; mit Fehlercode erscheint eine Erklärung statt der nackten Zahl.
    [Theory]
    [InlineData("OK", 0, "OK")]
    [InlineData("", 0, "OK")]
    [InlineData("Degraded", 0, "Degraded")]
    [InlineData("Error", 28, "Treiber fehlt (Code 28)")]
    [InlineData("Error", 99, "Problem (Code 99)")]
    public void Zustand_WirdErklaert(string status, int code, string expected) =>
        Assert.Equal(expected, Formatter.UsbState(status, code));
}
