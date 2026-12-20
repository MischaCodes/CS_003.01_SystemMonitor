using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Liest die Temperaturen einer NVMe-SSD direkt aus ihrer SMART-/Health-Seite (NVMe-Log-Page 2) über
/// IOCTL_STORAGE_QUERY_PROPERTY. Das ist der Rückfall für SSDs, bei denen die Sensor-Bibliothek nur 0 °C liefert
/// (z. B. Crucial T705); die Windows-Speicherzähler sind hier unbrauchbar (alle Laufwerke melden dieselben 60 °C).
/// Nur lesend; braucht Administratorrechte.
/// </summary>
public static class NvmeSmart
{
    /// <summary>Temperaturen einer SSD in °C.</summary>
    /// <param name="Composite">Gesamttemperatur laut Controller (Composite Temperature).</param>
    /// <param name="Sensors">Die Temperatursensoren 1–8; null, wo ein Sensor nicht vorhanden ist.</param>
    public sealed record Temperatures(int Composite, IReadOnlyList<int?> Sensors);

    /// <summary>Größe der SMART-/Health-Seite in Byte.</summary>
    private const int LogSize = 512;

    /// <summary>Größe der Struktur STORAGE_PROTOCOL_SPECIFIC_DATA in Byte.</summary>
    private const int SpecificDataSize = 40;

    /// <summary>Liest die Temperaturen von Laufwerk <paramref name="driveNumber"/> („\\.\PhysicalDriveN“).</summary>
    /// <param name="driveNumber">Windows-Laufwerksnummer; entspricht dem Endteil der Geräte-Kennung („/nvme/3“ = 3).</param>
    /// <returns>Die Temperaturen oder null, wenn das Laufwerk sie nicht liefert (kein NVMe, kein Zugriff).</returns>
    public static Temperatures? Read(int driveNumber)
    {
        try
        {
            // Zugriffsrecht 0 genügt für Abfragen und stört andere Programme nicht; Freigabe: lesen und schreiben.
            using var handle = CreateFile($@"\\.\PhysicalDrive{driveNumber}", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                return null;
            }
            return ParseHealthLog(Query(handle) ?? Array.Empty<byte>());
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Wertet die 512 Byte der Health-Seite aus: Bytes 1–2 sind die Gesamttemperatur in Kelvin, ab Byte 200 folgen acht
    /// Sensoren zu je 2 Byte (0 = nicht vorhanden).
    /// </summary>
    /// <param name="log">Inhalt der Health-Seite.</param>
    /// <returns>Die Temperaturen in °C oder null, wenn die Seite zu kurz ist oder keine sinnvolle Temperatur enthält.</returns>
    public static Temperatures? ParseHealthLog(byte[] log)
    {
        if (log.Length < LogSize)
        {
            return null;
        }
        var composite = BitConverter.ToUInt16(log, 1) - 273;
        if (composite is < 1 or > 150)
        {
            return null;   // 0 K oder Unsinn: das Laufwerk liefert die Temperatur nicht.
        }
        var sensors = new List<int?>();
        for (var i = 0; i < 8; i++)
        {
            var kelvin = BitConverter.ToUInt16(log, 200 + 2 * i);
            sensors.Add(kelvin == 0 ? null : kelvin - 273);
        }
        return new Temperatures(composite, sensors);
    }

    /// <summary>Schickt die Abfrage „NVMe-Log-Page 2“ an das Laufwerk und liefert die 512 Byte der Antwort.</summary>
    private static byte[]? Query(SafeFileHandle handle)
    {
        // Aufbau laut Windows-Treiberdokumentation: STORAGE_PROPERTY_QUERY (PropertyId, QueryType) gefolgt von
        // STORAGE_PROTOCOL_SPECIFIC_DATA und Platz für die Antwort; dieselbe Struktur kommt als Antwort zurück.
        var size = 8 + SpecificDataSize + LogSize;
        var buffer = new byte[size];
        BitConverter.GetBytes(50).CopyTo(buffer, 0);                  // StorageDeviceProtocolSpecificProperty
        BitConverter.GetBytes(0).CopyTo(buffer, 4);                   // PropertyStandardQuery
        BitConverter.GetBytes(3).CopyTo(buffer, 8);                   // ProtocolTypeNvme
        BitConverter.GetBytes(2).CopyTo(buffer, 12);                  // NVMeDataTypeLogPage
        BitConverter.GetBytes(2).CopyTo(buffer, 16);                  // Log-Page 2 = SMART / Health Information
        BitConverter.GetBytes(0xFFFFFFFFu).CopyTo(buffer, 20);        // alle Namensräume
        BitConverter.GetBytes(SpecificDataSize).CopyTo(buffer, 24);   // Daten beginnen hinter der Struktur
        BitConverter.GetBytes(LogSize).CopyTo(buffer, 28);            // erwartete Antwortlänge

        if (!DeviceIoControl(handle, IoctlStorageQueryProperty, buffer, (uint)size, buffer, (uint)size, out _, IntPtr.Zero))
        {
            return null;
        }
        var log = new byte[LogSize];
        Array.Copy(buffer, 8 + SpecificDataSize, log, 0, LogSize);
        return log;
    }

    /// <summary>Steuercode IOCTL_STORAGE_QUERY_PROPERTY.</summary>
    private const uint IoctlStorageQueryProperty = 0x002D1400;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(
        string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        SafeFileHandle handle, uint code, byte[] input, uint inputSize, byte[] output, uint outputSize,
        out uint returned, IntPtr overlapped);
}
