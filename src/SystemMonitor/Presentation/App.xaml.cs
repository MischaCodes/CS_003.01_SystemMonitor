using System.IO;
using System.Windows;
using SystemMonitor.Services;

namespace SystemMonitor.Presentation;

/// <summary>
/// Einstiegspunkt der Anwendung. Zusätzlich gibt es zwei Prüfmodi:
/// <list type="bullet">
/// <item><c>--dump</c>: schreibt nach wenigen Sekunden einen Messbericht in den Datenordner und beendet das Programm
/// ohne Fenster. So lässt sich die Datenerfassung automatisch prüfen.</item>
/// <item><c>--fan-test</c>: liest die Lüfter, schaltet Cooler Boost für wenige Sekunden ein und wieder in den
/// ursprünglichen Zustand zurück und schreibt das Ergebnis nach <c>fan-test.txt</c> (braucht Administratorrechte).</item>
/// <item><c>--fan-percent-test [Prozent]</c>: prüft die feste Lüfterdrehzahl an der echten Hardware (Standard 70 %, braucht
/// Administratorrechte): lehnt einen zu niedrigen Wert ab, stellt die Drehzahl für etwa 12 Sekunden ein, beobachtet die Lüfter,
/// schaltet zurück und vergleicht die Lüfterkennlinie mit dem Zustand vorher. Ergebnis in <c>fan-percent-test.txt</c>.</item>
/// <item><c>--restart</c> (intern): Start durch das Programm selbst, z. B. mit Administratorrechten; wartet kurz auf das Ende
/// der alten Instanz. Das Programm läuft sonst nur einmal (Singleton); die Prüfmodi sind davon ausgenommen.</item>
/// <item><c>--snapshot &lt;Datei.png&gt; [--tab &lt;Text&gt;] [--scan]</c>: öffnet das Fenster, wählt den Reiter, dessen Überschrift den Text enthält,
/// markiert dort die zweite Zeile, speichert das Fenster als Bild und beendet das Programm. Mit <c>--scan</c> suchen die Scanner-Reiter vorher zweimal. So lässt sich das Aussehen prüfen.</item>
/// </list>
/// </summary>
public partial class App : System.Windows.Application
{
    /// <summary>Wertet die Kommandozeile aus und öffnet das Hauptfenster oder führt den Prüfmodus aus.</summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains("--dump"))
        {
            // Im Prüfmodus gibt es kein Fenster; das Programm beendet sich selbst.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = DumpAsync();
            return;
        }

        if (e.Args.Contains("--fan-percent-test"))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = FanPercentTestAsync(int.TryParse(ArgumentAfter(e.Args, "--fan-percent-test"), out var percent) ? percent : 70);
            return;
        }

        if (e.Args.Contains("--fan-test"))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = FanTestAsync();
            return;
        }

        // Einzelinstanz: Läuft schon eine, holt ein zweiter Start deren Fenster nach vorn und beendet sich. Der Bildmodus
        // ist ausgenommen, damit er neben dem laufenden Programm funktioniert.
        var snapshot = ArgumentAfter(e.Args, "--snapshot");
        if (snapshot is null)
        {
            _single = Infrastructure.SingleInstance.TryAcquire(InstanceName, e.Args.Contains("--restart") ? TimeSpan.FromSeconds(10) : null);
            if (_single is null)
            {
                Shutdown();
                return;
            }
            _single.ShowRequested += () => Dispatcher.BeginInvoke(ShowExisting);
        }

        // Das Einlesen der Sensoren dauert einige Sekunden. Damit man sieht, dass das Programm arbeitet, erscheint zuerst ein
        // kleines Hinweisfenster. Es wird sofort gezeichnet, bevor das (blockierende) Hauptfenster entsteht, und schließt sich,
        // sobald die ersten Messwerte angekommen sind – spätestens nach 45 Sekunden. Der Bildmodus braucht es nicht.
        SplashWindow? splash = null;
        if (snapshot is null)
        {
            splash = new SplashWindow();
            splash.Show();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        }

        var window = new MainWindow();
        MainWindow = window;   // sonst gälte das Hinweisfenster als Hauptfenster, und sein Schließen würde das Programm beenden
        window.Show();
        if (splash is not null)
        {
            void CloseSplash()
            {
                if (splash.IsVisible)
                {
                    splash.Close();
                }
            }
            window.FirstDataShown += CloseSplash;
            var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
            timeout.Tick += (_, _) => { timeout.Stop(); CloseSplash(); };
            timeout.Start();
        }

        // Sicherheitsnetz für die Lüfter: Stürzt das Programm durch eine unbehandelte Ausnahme ab oder wird der Prozess
        // regulär beendet, wird Cooler Boost vorher zurückgeschaltet. (Hartes Beenden wie Task-Manager oder Stromausfall
        // fängt keine Ausnahme ab; dafür gibt es die Marker-Datei, die der nächste Start auswertet.)
        DispatcherUnhandledException += (_, _) => window.RestoreFans();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => window.RestoreFans();
        TaskScheduler.UnobservedTaskException += (_, _) => window.RestoreFans();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => window.RestoreFans();

        // Prüfmodus „Bild“: Fenster nach einigen Sekunden als PNG speichern und beenden.
        if (snapshot is not null)
        {
            _ = window.SaveSnapshotAsync(snapshot, ArgumentAfter(e.Args, "--tab"), e.Args.Contains("--scan"));
        }
    }

    /// <summary>Eindeutiger Name der Einzelinstanz-Sperre.</summary>
    private const string InstanceName = "CS_003.01_SystemMonitor";

    /// <summary>Hält die Sperre, solange das Programm läuft.</summary>
    private Infrastructure.SingleInstance? _single;

    /// <summary>Holt das Fenster dieser Instanz nach vorn, wenn ein zweiter Start darum bittet.</summary>
    private void ShowExisting()
    {
        if (MainWindow is not { } window)
        {
            return;
        }
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }
        window.Show();
        window.Activate();
    }

    /// <summary>Gibt die Einzelinstanz-Sperre frei.</summary>
    protected override void OnExit(ExitEventArgs e)
    {
        _single?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Liefert das Argument, das direkt auf <paramref name="name"/> folgt, oder null.</summary>
    private static string? ArgumentAfter(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    /// <summary>
    /// Prüft die Lüftersteuerung an der echten Hardware: Zustand lesen, Cooler Boost einschalten, die Drehzahlen
    /// beobachten, wieder in den ursprünglichen Zustand zurückschalten. Jeder Schritt steht im Bericht.
    /// </summary>
    private static async Task FanTestAsync()
    {
        var lines = new List<string>();
        void Log(string text) => lines.Add($"{DateTime.Now:HH:mm:ss}  {text}");

        var msi = new Infrastructure.MsiAcpi();
        if (!msi.TryOpen())
        {
            Log($"Schnittstelle nicht geöffnet: {msi.Error}");
        }
        else
        {
            var before = msi.Read();
            Log($"Vorher: CPU {before.CpuRpm} U/min, GPU {before.GpuRpm} U/min, Cooler Boost = {before.CoolerBoost}");

            if (before.CoolerBoost is { } original)
            {
                var ok = msi.TrySetCoolerBoost(!original, out var error);
                Log($"Umschalten auf {!original}: {(ok ? "vom Controller bestätigt" : "FEHLER – " + error)}");

                // Lüfter brauchen einige Sekunden, bis sie die neue Drehzahl erreichen.
                for (var i = 0; i < 6; i++)
                {
                    await Task.Delay(1000);
                    var now = msi.Read();
                    Log($"  +{i + 1} s: CPU {now.CpuRpm} U/min, GPU {now.GpuRpm} U/min, Cooler Boost = {now.CoolerBoost}");
                }

                var back = msi.TrySetCoolerBoost(original, out var backError);
                Log($"Zurück auf {original}: {(back ? "vom Controller bestätigt" : "FEHLER – " + backError)}");
                var after = msi.Read();
                Log($"Nachher: CPU {after.CpuRpm} U/min, GPU {after.GpuRpm} U/min, Cooler Boost = {after.CoolerBoost}");
            }
        }

        Directory.CreateDirectory(Infrastructure.Storage.DataDir);
        await File.WriteAllLinesAsync(Path.Combine(Infrastructure.Storage.DataDir, "fan-test.txt"), lines);
        Current.Shutdown();
    }

    /// <summary>
    /// Prüft die feste Lüfterdrehzahl durchgängig über den <see cref="MonitorService"/> (also einschließlich Sicherung, Zeitlimit
    /// und Zurückstellen) und schreibt jeden Schritt in den Bericht <c>fan-percent-test.txt</c>.
    /// </summary>
    /// <param name="percent">Zu testende Drehzahl, 60 bis 99.</param>
    private static async Task FanPercentTestAsync(int percent)
    {
        var lines = new List<string>();
        void Log(string text) => lines.Add($"{DateTime.Now:HH:mm:ss}  {text}");

        using var monitor = new MonitorService();
        Domain.FanState? last = null;
        monitor.FansUpdated += s => last = s;
        monitor.EventOccurred += ev => Log($"  Ereignis: {ev.Text}");
        monitor.Start();
        await Task.Delay(3000);

        var reader = new Infrastructure.MsiAcpi();
        if (!reader.TryOpen() || last is not { Available: true })
        {
            Log($"Schnittstelle nicht verfügbar: {reader.Error} {last?.Message}");
        }
        else
        {
            var before = reader.ReadBackup();
            Log($"Vorher: CPU {last.CpuRpm} U/min ({last.CpuPercent} %), GPU {last.GpuRpm} U/min ({last.GpuPercent} %), Kennlinie {before?.Serialize()}");

            // 1. Zu niedrige Werte müssen abgewiesen werden, ohne dass etwas geschrieben wird.
            foreach (var bad in new[] { 0, 30, 59 })
            {
                var rejected = !monitor.SetFanPercent(bad, out var why);
                Log($"{bad} % → {(rejected ? "abgewiesen (richtig): " + why : "FEHLER: wurde angenommen!")}");
            }
            Log($"Kennlinie unverändert nach Ablehnung: {reader.ReadBackup()?.Serialize() == before?.Serialize()}");

            // 2. Der gewünschte Wert.
            var ok = monitor.SetFanPercent(percent, out var error);
            Log($"{percent} % einstellen: {(ok ? "vom Controller bestätigt" : "FEHLER – " + error)}");
            Log($"  Kennlinie jetzt: {reader.ReadBackup()?.Serialize()}");
            for (var i = 0; i < 12; i++)
            {
                await Task.Delay(1000);
                var s = last;
                Log($"  +{i + 1} s: CPU {s?.CpuRpm} U/min ({s?.CpuPercent} %), GPU {s?.GpuRpm} U/min ({s?.GpuPercent} %), fest = {s?.FixedPercent}, Rest = {monitor.BoostRemaining:mm\\:ss}");
            }

            // 3. Zurück zur Automatik; die Kennlinie muss wieder exakt wie vorher sein.
            var back = monitor.SetFanAuto(out var backError);
            Log($"Zurück zur Automatik: {(back ? "ok" : "FEHLER – " + backError)}");
            var after = reader.ReadBackup();
            Log($"Nachher: Kennlinie {after?.Serialize()}");
            Log($"Kennlinie identisch mit vorher: {after?.Serialize() == before?.Serialize()}");
            Log($"Sicherungsdatei gelöscht: {!File.Exists(Infrastructure.Storage.FanBackupFile)}");
        }

        Directory.CreateDirectory(Infrastructure.Storage.DataDir);
        await File.WriteAllLinesAsync(Path.Combine(Infrastructure.Storage.DataDir, "fan-percent-test.txt"), lines);
        Current.Shutdown();
    }

    /// <summary>Sammelt ca. 6 Sekunden lang Messwerte und schreibt sie als Textbericht.</summary>
    private async Task DumpAsync()
    {
        using var monitor = new MonitorService();
        IReadOnlyList<Domain.SensorReading> sensors = [];
        Domain.NetworkSnapshot? network = null;
        IReadOnlyList<Domain.UsbDevice> usb = [];
        monitor.SensorsUpdated += s => sensors = s;
        monitor.NetworkUpdated += n => network = n;
        monitor.UsbUpdated += u => usb = u;
        IReadOnlyList<Domain.UsbDrive> usbDrives = [];
        monitor.UsbDrivesUpdated += d => usbDrives = d;
        Domain.BluetoothSnapshot? pairedBluetooth = null;
        monitor.BluetoothUpdated += b => pairedBluetooth = b;
        monitor.Start();
        await Task.Delay(TimeSpan.FromSeconds(6));

        var lines = new List<string>
        {
            $"Administrator: {Infrastructure.SensorService.IsAdministrator}",
            $"Sensorfehler: {monitor.SensorError}",
            $"--- Sensoren ({sensors.Count})"
        };
        // Geräteübersicht: ein Eintrag je Gerät mit Kennung, Name und Zahl der Sensoren (so entstehen die Reiter).
        lines.Add("--- Geräte (je ein Reiter)");
        lines.AddRange(sensors.GroupBy(s => s.HardwareId).Select(g =>
            $"{g.Key} | Name=\"{g.First().Hardware}\" | Sensoren={g.Count()} | davon mit Wert={g.Count(s => s.Value is not null)}"));
        lines.AddRange(sensors.Select(s => $"{s.Hardware} | {Formatter.KindText(s.Kind)} | {s.Name} = {Formatter.Value(s.Kind, s.Value)}"));
        lines.Add("--- Adapter");
        lines.AddRange((network?.Adapters ?? []).Select(a =>
            $"{a.Adapter.Name} [{a.Adapter.Kind}] {(a.Adapter.IsUp ? "aktiv" : "getrennt")} {Formatter.LinkSpeed(a.Adapter.SpeedBitsPerSecond)} ↓{Formatter.Rate(a.DownBytesPerSecond)} ↑{Formatter.Rate(a.UpBytesPerSecond)} {a.Adapter.Address}"));
        lines.Add("--- WLAN");
        lines.AddRange((network?.Wlan ?? []).Select(w => $"{w.InterfaceName}: verbunden={w.Connected} SSID={w.Ssid} Signal={w.SignalPercent}% Rx={w.RxMbps} Tx={w.TxMbps} Mbit/s Zugangspunkt={w.Bssid} ({Domain.OuiTable.Default.Lookup(w.Bssid)})"));
        lines.Add($"Ping Router: {network?.Gateway}  Internet: {network?.Internet}  DNS: {network?.DnsOk}");
        lines.Add($"--- USB ({usb.Count})");
        lines.AddRange(usb.Select(u => $"{u.Name} | {u.Maker} | {u.Status} | Tempo: {u.Speed?.Name ?? "–"}{(u.Speed is { Hint.Length: > 0 } ? " | HINWEIS: " + u.Speed.Hint : "")} | {u.Id}"));
        lines.Add($"--- USB-Laufwerke ({usbDrives.Count})");
        lines.AddRange(usbDrives.Select(d =>
            $"{d.Letter} | {d.Label} | {d.Model} | {d.FileSystem} | {Formatter.Size(d.TotalBytes)} | frei {Formatter.Size(d.FreeBytes)}"));

        // Scanner: WLAN-Netze und Bluetooth-Geräte in der Umgebung (dauert je einige Sekunden).
        var wifi = await monitor.ScanWifiAsync();
        // Zweiter Lauf wie bei der automatischen Wiederholung: ohne Änderung darf nichts ins Protokoll kommen.
        lines.Add($"WLAN, zweiter automatischer Lauf: {(await monitor.ScanWifiAsync(default, true)).Count} Zugangspunkte");
        lines.Add($"--- WLAN-Scanner ({wifi.Count})");
        lines.AddRange(wifi.Select(w =>
            $"{(w.Ssid.Length > 0 ? w.Ssid : "(versteckt)")} | {w.Bssid} | Kanal {w.Channel} ({w.Band}) | {w.SignalDbm} dBm / {w.SignalPercent} % | {w.Standard} | {w.Security} | Hersteller: {Domain.OuiTable.Default.Lookup(w.Bssid)}"));
        foreach (var ap in wifi.Take(2))
        {
            lines.Add($"--- Einzelheiten zu {ap.Bssid}");
            lines.AddRange(Domain.ScanDetails.Wifi(ap, wifi, "", null, "", Domain.OuiTable.Default).Split(Environment.NewLine));
        }
        // CSV-Export zur Kontrolle neben den Bericht legen.
        await File.WriteAllTextAsync(Path.Combine(Infrastructure.Storage.DataDir, "wlan-scan-test.csv"),
            Domain.CsvExport.Wifi(wifi, DateTime.Now, Domain.OuiTable.Default), new System.Text.UTF8Encoding(true));
        var bluetooth = await monitor.ScanBluetoothNearbyAsync(TimeSpan.FromSeconds(8));
        await File.WriteAllTextAsync(Path.Combine(Infrastructure.Storage.DataDir, "bluetooth-scan-test.csv"),
            Domain.CsvExport.Bluetooth(bluetooth, DateTime.Now), new System.Text.UTF8Encoding(true));
        lines.Add($"--- Bluetooth-Scanner ({bluetooth.Count})");
        lines.AddRange(bluetooth.Select(b =>
            $"{(b.Name.Length > 0 ? b.Name : "(ohne Namen)")} | {b.Address} | {b.Kind} | gekoppelt={b.Paired} verbunden={b.Connected} | {b.SignalDbm?.ToString() ?? "–"} dBm | Klasse={b.DeviceClass} Hersteller={b.Maker} Modell={b.Model} koppelbar={b.CanPair} verbindbar={b.Connectable}"));
        foreach (var device in bluetooth.Where(b => b.Advert is not null).Take(4))
        {
            lines.Add($"--- Einzelheiten zu {device.Address}");
            lines.AddRange(Domain.ScanDetails.Bluetooth(device).Split(Environment.NewLine));
        }
        lines.Add($"--- Bluetooth gekoppelt (Funkmodul: {pairedBluetooth?.Radio ?? "unbekannt"})");
        lines.AddRange((pairedBluetooth?.Devices ?? []).Select(b =>
            $"{(b.Name.Length > 0 ? b.Name : "(ohne Namen)")} | {b.Address} | {b.Kind} | verbunden={b.Connected}"));

        Directory.CreateDirectory(Infrastructure.Storage.DataDir);
        await File.WriteAllLinesAsync(Path.Combine(Infrastructure.Storage.DataDir, "dump.txt"), lines);
        Shutdown();
    }
}
