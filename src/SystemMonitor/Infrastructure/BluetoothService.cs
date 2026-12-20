using SystemMonitor.Domain;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Bluetooth über die Windows-Geräteerkennung: gekoppelte Geräte mit Verbindungszustand, Zustand des Funkmoduls
/// und eine Suche nach Geräten in der Umgebung (klassisches Bluetooth und Low Energy).
/// </summary>
public sealed class BluetoothService
{
    /// <summary>Protokollkennung für klassisches Bluetooth (BR/EDR).</summary>
    private const string ClassicProtocol = "{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}";

    /// <summary>Protokollkennung für Bluetooth Low Energy.</summary>
    private const string LowEnergyProtocol = "{bb7bb05e-5972-42b5-94fc-76eaa7084d49}";

    private const string KeyAddress = "System.Devices.Aep.DeviceAddress";
    private const string KeyConnected = "System.Devices.Aep.IsConnected";
    private const string KeyPaired = "System.Devices.Aep.IsPaired";
    private const string KeySignal = "System.Devices.Aep.SignalStrength";

    private static readonly string[] Properties = [KeyAddress, KeyConnected, KeyPaired, KeySignal];

    /// <summary>Abfrage „Bluetooth, klassisch oder Low Energy“.</summary>
    private static readonly string AnyBluetooth =
        $"(System.Devices.Aep.ProtocolId:=\"{ClassicProtocol}\" OR System.Devices.Aep.ProtocolId:=\"{LowEnergyProtocol}\")";

    /// <summary>
    /// Liest Funkmodul und gekoppelte Geräte. Liefert null, wenn Windows nicht antwortet (damit ein Aussetzer
    /// nicht als „alle Geräte entkoppelt“ missverstanden wird).
    /// </summary>
    public async Task<BluetoothSnapshot?> ReadPairedAsync()
    {
        try
        {
            var radio = await ReadRadioAsync();
            var found = await DeviceInformation.FindAllAsync(
                AnyBluetooth + " AND System.Devices.Aep.IsPaired:=System.StructuredQueryType.Boolean#True",
                Properties, DeviceInformationKind.AssociationEndpoint);
            var devices = found.Select(ToDevice).OfType<BluetoothDevice>().ToList();
            return new BluetoothSnapshot(radio, Merge(devices).OrderBy(d => d.Name).ToList());
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Sucht die angegebene Zeit lang aktiv nach Bluetooth-Geräten in Reichweite (gekoppelte und fremde) und
    /// liefert sie, stärkstes Signal zuerst. Ist Bluetooth aus oder nicht vorhanden, ist die Liste leer.
    /// </summary>
    /// <param name="duration">Dauer der Suche; länger findet auch seltene Sender.</param>
    /// <param name="token">Zum vorzeitigen Abbrechen.</param>
    public async Task<List<BluetoothDevice>> ScanAsync(TimeSpan duration, CancellationToken token = default)
    {
        var found = new Dictionary<string, (string Name, Dictionary<string, object> Props)>();
        var watcher = DeviceInformation.CreateWatcher(AnyBluetooth, Properties, DeviceInformationKind.AssociationEndpoint);
        var gate = new object();

        watcher.Added += (_, info) =>
        {
            lock (gate)
            {
                found[info.Id] = (info.Name, info.Properties.ToDictionary(p => p.Key, p => p.Value));
            }
        };
        watcher.Updated += (_, update) =>
        {
            lock (gate)
            {
                if (!found.TryGetValue(update.Id, out var entry))
                {
                    return;
                }
                foreach (var p in update.Properties)
                {
                    entry.Props[p.Key] = p.Value;
                }
            }
        };

        try
        {
            watcher.Start();
            await Task.Delay(duration, token);
        }
        catch (OperationCanceledException)
        {
            // Abbruch durch den Nutzer: bisher Gefundenes trotzdem anzeigen.
        }
        finally
        {
            if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
            {
                watcher.Stop();
            }
        }

        lock (gate)
        {
            var devices = found
                .Select(f => ToDevice(f.Key, f.Value.Name, f.Value.Props))
                .OfType<BluetoothDevice>()
                .ToList();
            return Merge(devices).OrderByDescending(d => d.SignalDbm ?? int.MinValue).ThenBy(d => d.Name).ToList();
        }
    }

    /// <summary>Zustand des Bluetooth-Funkmoduls als Text („Ein“, „Aus“ oder „nicht vorhanden“).</summary>
    private static async Task<string> ReadRadioAsync()
    {
        var radios = (await Radio.GetRadiosAsync()).Where(r => r.Kind == RadioKind.Bluetooth).ToList();
        if (radios.Count == 0)
        {
            return "nicht vorhanden";
        }
        return radios[0].State switch
        {
            RadioState.On => "Ein",
            RadioState.Off => "Aus",
            RadioState.Disabled => "Deaktiviert",
            _ => "Unbekannt"
        };
    }

    private static BluetoothDevice? ToDevice(DeviceInformation info) =>
        ToDevice(info.Id, info.Name, info.Properties.ToDictionary(p => p.Key, p => p.Value));

    /// <summary>Wandelt die Windows-Angaben in einen Eintrag; null, wenn keine Adresse bekannt ist.</summary>
    private static BluetoothDevice? ToDevice(string id, string name, Dictionary<string, object> props)
    {
        if (props.GetValueOrDefault(KeyAddress) is not string address || address.Length == 0)
        {
            return null;
        }
        var kind = id.StartsWith("BluetoothLE", StringComparison.OrdinalIgnoreCase) ? "Low Energy" : "Klassisch";
        var signal = props.GetValueOrDefault(KeySignal) is int dbm ? dbm : (int?)null;
        // Ohne Namen meldet Windows die Adresse als Namen; das wäre doppelt, also leer lassen.
        var shownName = string.Equals(name, address, StringComparison.OrdinalIgnoreCase) ? "" : name;
        return new BluetoothDevice(
            address.ToUpperInvariant(),
            shownName,
            props.GetValueOrDefault(KeyPaired) is true,
            props.GetValueOrDefault(KeyConnected) is true,
            kind,
            signal);
    }

    /// <summary>Fasst doppelte Einträge (gleiche Adresse und Art) zusammen; der mit mehr Angaben gewinnt.</summary>
    private static IEnumerable<BluetoothDevice> Merge(IEnumerable<BluetoothDevice> devices) =>
        devices.GroupBy(d => (d.Address, d.Kind)).Select(g => new BluetoothDevice(
            g.Key.Address,
            g.Select(d => d.Name).FirstOrDefault(n => n.Length > 0) ?? "",
            g.Any(d => d.Paired),
            g.Any(d => d.Connected),
            g.Key.Kind,
            g.Select(d => d.SignalDbm).FirstOrDefault(s => s is not null)));
}
