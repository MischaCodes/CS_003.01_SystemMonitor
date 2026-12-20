using System.Collections.Concurrent;
using SystemMonitor.Domain;
using WinAdv = Windows.Devices.Bluetooth.Advertisement;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Hört dauerhaft passiv die Sendepakete der Bluetooth-Low-Energy-Geräte in der Umgebung mit und merkt sich je Gerät
/// den letzten Pegel. Daraus entsteht der Signalverlauf, der ohne Suchknopf von selbst läuft. „Passiv“ heißt: Der PC sendet
/// nichts aus, er hört nur zu. Klassische Bluetooth-Geräte senden keine solchen Pakete und fehlen hier.
/// </summary>
public sealed class BluetoothLiveListener : IDisposable
{
    private sealed record Heard(int Dbm, DateTime At, string Name);

    private static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(15);

    private readonly ConcurrentDictionary<ulong, Heard> _heard = new();
    private WinAdv.BluetoothLEAdvertisementWatcher? _watcher;
    private DateTime _nextTry = DateTime.MinValue;

    /// <summary>Startet das Mithören, falls es nicht läuft (z. B. Bluetooth war aus). Ein Fehlversuch wird erst nach 15 Sekunden wiederholt.</summary>
    public void EnsureRunning()
    {
        if (_watcher?.Status == WinAdv.BluetoothLEAdvertisementWatcherStatus.Started)
        {
            return;
        }
        if (DateTime.Now < _nextTry)
        {
            return;
        }
        _nextTry = DateTime.Now + RetryEvery;
        try
        {
            DetachWatcher();
            var watcher = new WinAdv.BluetoothLEAdvertisementWatcher { ScanningMode = WinAdv.BluetoothLEScanningMode.Passive };
            watcher.Received += (_, e) =>
                _heard[e.BluetoothAddress] = new Heard(e.RawSignalStrengthInDBm, DateTime.Now, e.Advertisement.LocalName ?? "");
            watcher.Start();
            _watcher = watcher;
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            _watcher = null;   // Bluetooth aus oder kein Funkmodul: später erneut versuchen
        }
    }

    /// <summary>Geräte, die in den letzten Sekunden zu hören waren: Adresse („AA:BB:…“), Pegel in dBm und gesendeter Name.</summary>
    /// <param name="within">Wie weit zurück ein Paket höchstens liegen darf.</param>
    public List<(string Address, int Dbm, string Name)> Recent(TimeSpan within)
    {
        var now = DateTime.Now;
        // Alte Einträge nebenbei entfernen, damit die Liste nicht endlos wächst.
        foreach (var old in _heard.Where(h => now - h.Value.At > TimeSpan.FromMinutes(2)).Select(h => h.Key))
        {
            _heard.TryRemove(old, out _);
        }
        return _heard
            .Where(h => now - h.Value.At <= within && h.Value.Dbm is > -127 and < 20)   // -127 = „kein Wert“
            .Select(h => (Wireless.BluetoothAddress(h.Key), h.Value.Dbm, h.Value.Name))
            .ToList();
    }

    private void DetachWatcher()
    {
        if (_watcher is null)
        {
            return;
        }
        try
        {
            _watcher.Stop();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // schon beendet
        }
        _watcher = null;
    }

    /// <summary>Beendet das Mithören.</summary>
    public void Dispose() => DetachWatcher();
}
