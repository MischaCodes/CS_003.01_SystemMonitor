using SystemMonitor.Domain;
using Windows.Devices.Enumeration;
using WinBt = Windows.Devices.Bluetooth;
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
    private const string KeyCanPair = "System.Devices.Aep.CanPair";
    private const string KeyConnectable = "System.Devices.Aep.Bluetooth.Le.IsConnectable";
    private const string KeyMaker = "System.Devices.Aep.Manufacturer";
    private const string KeyModel = "System.Devices.Aep.ModelName";
    private const string KeyMajorClass = "System.Devices.Aep.Bluetooth.Cod.Major";

    private static readonly string[] Properties =
        [KeyAddress, KeyConnected, KeyPaired, KeySignal, KeyCanPair, KeyConnectable, KeyMaker, KeyModel, KeyMajorClass];

    /// <summary>Abfrage „Bluetooth, klassisch oder Low Energy“.</summary>
    private static readonly string AnyBluetooth =
        $"(System.Devices.Aep.ProtocolId:=\"{ClassicProtocol}\" OR System.Devices.Aep.ProtocolId:=\"{LowEnergyProtocol}\")";

    /// <summary>Längstens so lange darf das Lesen der gekoppelten Geräte dauern, sonst gilt der Durchlauf als Aussetzer.</summary>
    private static readonly TimeSpan PairedTimeout = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Liest Funkmodul und gekoppelte Geräte aus dem, was Windows gespeichert hat (ohne Funksuche, daher schnell).
    /// Liefert null, wenn Windows nicht rechtzeitig antwortet (damit ein Aussetzer nicht als „alle Geräte
    /// entkoppelt“ missverstanden wird).
    /// </summary>
    public async Task<BluetoothSnapshot?> ReadPairedAsync()
    {
        try
        {
            var work = ReadPairedCoreAsync();
            if (await Task.WhenAny(work, Task.Delay(PairedTimeout)) != work)
            {
                return null;
            }
            return await work;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException
                                       or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static async Task<BluetoothSnapshot> ReadPairedCoreAsync()
    {
        var radio = await ReadRadioAsync();
        var devices = new List<BluetoothDevice>();

        // Klassisch: gespeicherte, gekoppelte Geräte.
        var classic = await DeviceInformation.FindAllAsync(WinBt.BluetoothDevice.GetDeviceSelectorFromPairingState(true));
        foreach (var info in classic)
        {
            using var d = await WinBt.BluetoothDevice.FromIdAsync(info.Id);
            if (d is not null)
            {
                devices.Add(new BluetoothDevice(
                    Wireless.BluetoothAddress(d.BluetoothAddress), CleanName(d.Name, d.BluetoothAddress), true,
                    d.ConnectionStatus == WinBt.BluetoothConnectionStatus.Connected, "Klassisch", null,
                    Wireless.BluetoothClass((int)d.ClassOfDevice.MajorClass)));
            }
        }

        // Low Energy: ebenso.
        var lowEnergy = await DeviceInformation.FindAllAsync(WinBt.BluetoothLEDevice.GetDeviceSelectorFromPairingState(true));
        foreach (var info in lowEnergy)
        {
            using var d = await WinBt.BluetoothLEDevice.FromIdAsync(info.Id);
            if (d is not null)
            {
                devices.Add(new BluetoothDevice(
                    Wireless.BluetoothAddress(d.BluetoothAddress), CleanName(d.Name, d.BluetoothAddress), true,
                    d.ConnectionStatus == WinBt.BluetoothConnectionStatus.Connected, "Low Energy", null));
            }
        }
        return new BluetoothSnapshot(radio, Merge(devices).OrderBy(d => d.Name).ToList());
    }

    /// <summary>Name des Geräts; leer, wenn Windows nur die Adresse als Namen liefert.</summary>
    private static string CleanName(string name, ulong address) =>
        string.Equals(name, Wireless.BluetoothAddress(address), StringComparison.OrdinalIgnoreCase) ? "" : name ?? "";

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
            signal,
            props.GetValueOrDefault(KeyMajorClass) is { } major ? Wireless.BluetoothClass(ToInt(major)) : "",
            props.GetValueOrDefault(KeyMaker) as string ?? "",
            props.GetValueOrDefault(KeyModel) as string ?? "",
            props.GetValueOrDefault(KeyCanPair) as bool?,
            props.GetValueOrDefault(KeyConnectable) as bool?);
    }

    /// <summary>Wandelt eine Zahl in beliebigem Ganzzahltyp (Windows liefert mal int, mal uint) in int; 0 bei Fehlern.</summary>
    private static int ToInt(object value)
    {
        try
        {
            return Convert.ToInt32(value);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            return 0;
        }
    }

    /// <summary>Fasst doppelte Einträge (gleiche Adresse und Art) zusammen; der mit mehr Angaben gewinnt.</summary>
    private static IEnumerable<BluetoothDevice> Merge(IEnumerable<BluetoothDevice> devices) =>
        devices.GroupBy(d => (d.Address, d.Kind)).Select(g => new BluetoothDevice(
            g.Key.Address,
            g.Select(d => d.Name).FirstOrDefault(n => n.Length > 0) ?? "",
            g.Any(d => d.Paired),
            g.Any(d => d.Connected),
            g.Key.Kind,
            g.Select(d => d.SignalDbm).FirstOrDefault(s => s is not null),
            g.Select(d => d.DeviceClass).FirstOrDefault(c => c.Length > 0) ?? "",
            g.Select(d => d.Maker).FirstOrDefault(m => m.Length > 0) ?? "",
            g.Select(d => d.Model).FirstOrDefault(m => m.Length > 0) ?? "",
            g.Select(d => d.CanPair).FirstOrDefault(c => c is not null),
            g.Select(d => d.Connectable).FirstOrDefault(c => c is not null)));
}
