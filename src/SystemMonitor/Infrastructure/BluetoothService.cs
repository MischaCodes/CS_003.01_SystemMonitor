using SystemMonitor.Domain;
using Windows.Devices.Enumeration;
using WinBt = Windows.Devices.Bluetooth;
using WinAdv = Windows.Devices.Bluetooth.Advertisement;
using Windows.Storage.Streams;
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
    private const string KeyAppearance = "System.Devices.Aep.Bluetooth.Le.Appearance.Category";

    private static readonly string[] Properties =
        [KeyAddress, KeyConnected, KeyPaired, KeySignal, KeyCanPair, KeyConnectable, KeyMaker, KeyModel, KeyMajorClass, KeyAppearance];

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
        return new BluetoothSnapshot(radio, Merge(devices).Select(WithBattery).OrderBy(d => d.Name).ToList());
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

        // Parallel die Funkpakete der Low-Energy-Geräte mithören: daraus kommen Hersteller, Dienste, Sendeleistung usw.
        var adverts = new Dictionary<ulong, AdvertCollector>();
        var advWatcher = new WinAdv.BluetoothLEAdvertisementWatcher { ScanningMode = WinAdv.BluetoothLEScanningMode.Active };
        advWatcher.Received += (_, e) =>
        {
            lock (gate)
            {
                if (!adverts.TryGetValue(e.BluetoothAddress, out var collector))
                {
                    adverts[e.BluetoothAddress] = collector = new AdvertCollector();
                }
                collector.Add(e);
            }
        };

        try
        {
            watcher.Start();
            try
            {
                advWatcher.Start();
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or UnauthorizedAccessException)
            {
                // Ohne Funkmodul oder Berechtigung fehlen nur die Zusatzangaben; die Geräteliste gibt es trotzdem.
            }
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
            if (advWatcher.Status == WinAdv.BluetoothLEAdvertisementWatcherStatus.Started)
            {
                advWatcher.Stop();
            }
        }

        lock (gate)
        {
            var devices = found
                .Select(f => ToDevice(f.Key, f.Value.Name, f.Value.Props))
                .OfType<BluetoothDevice>()
                .ToList();
            var merged = Merge(devices).Select(d => WithBattery(AttachAdvert(d, adverts))).ToList();
            return merged.OrderByDescending(d => d.SignalDbm ?? int.MinValue).ThenBy(d => d.Name).ToList();
        }
    }

    /// <summary>Ergänzt bei gekoppelten Geräten den Akkustand, soweit Windows ihn kennt.</summary>
    private static BluetoothDevice WithBattery(BluetoothDevice device) =>
        device.Paired && BluetoothBattery.Read(device.Address) is { } percent ? device with { BatteryPercent = percent } : device;

    /// <summary>Hängt dem Low-Energy-Gerät die mitgehörten Sendedaten an; fehlt ein Name oder Hersteller, werden sie daraus ergänzt.</summary>
    private static BluetoothDevice AttachAdvert(BluetoothDevice device, Dictionary<ulong, AdvertCollector> adverts)
    {
        if (device.Kind != "Low Energy" || !TryParseAddress(device.Address, out var address) || !adverts.TryGetValue(address, out var collector))
        {
            return device;
        }
        var advert = collector.Build();
        return device with
        {
            Name = device.Name.Length > 0 ? device.Name : advert.LocalName,
            Maker = device.Maker.Length > 0 ? device.Maker : advert.Maker,
            Advert = advert
        };
    }

    /// <summary>Wandelt „AA:BB:CC:DD:EE:FF“ zurück in die Zahl, mit der Windows Adressen führt.</summary>
    private static bool TryParseAddress(string text, out ulong address) =>
        ulong.TryParse(text.Replace(":", ""), System.Globalization.NumberStyles.HexNumber, null, out address);

    /// <summary>Sammelt alle Sendepakete eines Geräts während der Suche und fasst sie zu einer Angabe zusammen.</summary>
    private sealed class AdvertCollector
    {
        private int _packets;
        private int _rssiMin = int.MaxValue;
        private int _rssiMax = int.MinValue;
        private int? _txPower;
        private string _addressType = "";
        private string _localName = "";
        private int? _companyId;
        private string _manufacturerData = "";
        private string _beacon = "";
        private readonly SortedSet<string> _services = new();
        private readonly SortedSet<string> _types = new();

        public void Add(WinAdv.BluetoothLEAdvertisementReceivedEventArgs e)
        {
            _packets++;
            _rssiMin = Math.Min(_rssiMin, e.RawSignalStrengthInDBm);
            _rssiMax = Math.Max(_rssiMax, e.RawSignalStrengthInDBm);
            _txPower ??= e.TransmitPowerLevelInDBm;
            if (_addressType.Length == 0)
            {
                _addressType = e.BluetoothAddressType switch
                {
                    WinBt.BluetoothAddressType.Public => "Öffentlich",
                    WinBt.BluetoothAddressType.Random => "Zufällig",
                    _ => ""
                };
            }
            if (_localName.Length == 0)
            {
                _localName = e.Advertisement.LocalName ?? "";
            }
            _types.Add(e.AdvertisementType switch
            {
                WinAdv.BluetoothLEAdvertisementType.ConnectableUndirected => "verbindbar",
                WinAdv.BluetoothLEAdvertisementType.ConnectableDirected => "verbindbar (gezielt an ein Gerät)",
                WinAdv.BluetoothLEAdvertisementType.ScannableUndirected => "nur abfragbar",
                WinAdv.BluetoothLEAdvertisementType.NonConnectableUndirected => "nicht verbindbar (Bake)",
                WinAdv.BluetoothLEAdvertisementType.ScanResponse => "Antwort auf Abfrage",
                _ => "erweitert"
            });
            foreach (var uuid in e.Advertisement.ServiceUuids)
            {
                var name = BluetoothNames.Service(uuid);
                _services.Add(name);
                if (name == "Eddystone-Bake")
                {
                    _beacon = "Eddystone";
                }
            }
            foreach (var section in e.Advertisement.ManufacturerData)
            {
                _companyId ??= section.CompanyId;
                if (_manufacturerData.Length == 0)
                {
                    var bytes = new byte[section.Data.Length];
                    DataReader.FromBuffer(section.Data).ReadBytes(bytes);
                    _manufacturerData = Convert.ToHexString(bytes.Take(16).ToArray()) + (bytes.Length > 16 ? " …" : "");
                    // Apple-Bake: Typ 0x02, Länge 0x15 am Anfang der Herstellerdaten.
                    if (section.CompanyId == 0x004C && bytes.Length >= 2 && bytes[0] == 0x02 && bytes[1] == 0x15)
                    {
                        _beacon = "iBeacon";
                    }
                }
            }
        }

        public BluetoothAdvert Build() => new(
            _addressType, _txPower, _packets, _rssiMin, _rssiMax, _companyId,
            _companyId is { } id ? BluetoothNames.Company(id) : "",
            _services.ToList(), string.Join(", ", _types), _localName, _beacon, _manufacturerData);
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
            props.GetValueOrDefault(KeyMajorClass) is { } major ? Wireless.BluetoothClass(ToInt(major))
                : props.GetValueOrDefault(KeyAppearance) is { } appearance ? BluetoothNames.Appearance(ToInt(appearance)) : "",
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
            g.Select(d => d.Connectable).FirstOrDefault(c => c is not null),
            BatteryPercent: g.Select(d => d.BatteryPercent).FirstOrDefault(b => b is not null)));
}
