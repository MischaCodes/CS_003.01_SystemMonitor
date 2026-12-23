namespace SystemMonitor.Domain;

/// <summary>
/// Auswahl und Umrechnung für die Grafik „Signalstärke je Gerät“ im Bluetooth-Scanner (Gegenstück zur Kanalbelegung beim WLAN-Scanner):
/// Jedes gefundene Gerät ist eine Fläche, so hoch wie sein Signal. Ohne Oberfläche, daher testbar.
/// </summary>
public static class DeviceBars
{
    /// <summary>Die Einträge des Auswahlfelds über der Grafik; die Reihenfolge ist der Index für <see cref="Select"/>.</summary>
    public static readonly IReadOnlyList<string> Filters = ["Alle Geräte", "Nur mit Namen", "Nur gekoppelte"];

    /// <summary>Höchstzahl der Flächen; mehr würden sich nicht mehr beschriften lassen.</summary>
    public const int MaxDevices = 24;

    /// <summary>Schwächstes und stärkstes Signal der Höhenskala in dBm (unten = 0 %, oben = 100 %).</summary>
    public const int WeakDbm = -100, StrongDbm = -20;

    /// <summary>Signal in dBm als Höhe 0 bis 100 %; Werte außerhalb der Skala werden begrenzt.</summary>
    public static int Percent(int dbm) =>
        (int)Math.Round(100.0 * (Math.Clamp(dbm, WeakDbm, StrongDbm) - WeakDbm) / (StrongDbm - WeakDbm));

    /// <summary>
    /// Wählt die Geräte für die Grafik: nur solche mit gültigem Signal (unter 0 dBm), nach Auswahlfeld gefiltert, stärkstes zuerst
    /// (bei gleichem Signal nach Name), höchstens <see cref="MaxDevices"/>.
    /// </summary>
    /// <param name="devices">Ergebnis der letzten Suche.</param>
    /// <param name="filterIndex">Index in <see cref="Filters"/>: 0 alle, 1 nur mit Namen, 2 nur gekoppelte (oder verbundene).</param>
    public static IReadOnlyList<BluetoothDevice> Select(IEnumerable<BluetoothDevice> devices, int filterIndex) =>
        devices
            // Windows meldet bei manchen klassischen Geräten einen Wert ab 0 dBm (z. B. 3): kein echter Empfangspegel, also wie unbekannt.
            .Where(d => d.SignalDbm is < 0)
            .Where(d => filterIndex switch
            {
                1 => d.Name.Length > 0,
                2 => d.Paired || d.Connected,
                _ => true
            })
            .OrderByDescending(d => d.SignalDbm)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(MaxDevices)
            .ToList();
}
