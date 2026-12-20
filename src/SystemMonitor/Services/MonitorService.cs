using System.IO;
using SystemMonitor.Domain;
using SystemMonitor.Infrastructure;

namespace SystemMonitor.Services;

/// <summary>
/// Herzstück der Anwendung: fragt im Takt Sensoren, Netzwerk und USB ab, erkennt Änderungen und Ausfälle
/// und meldet sie an die Oberfläche. Diese Schicht kennt weder WPF noch Hardware-Details – sie nutzt nur
/// die Infrastruktur-Klassen darunter und liefert reine Domain-Daten nach oben.
/// <para>
/// WICHTIG: Alle Ereignisse werden aus Hintergrundthreads ausgelöst. Die Oberfläche muss
/// selbst in ihren Thread wechseln (Dispatcher).
/// </para>
/// </summary>
public sealed class MonitorService : IDisposable
{
    // ---- Taktung -------------------------------------------------------------------------------

    /// <summary>Grundtakt für Sensoren und Netzwerkzähler.</summary>
    private static readonly TimeSpan FastInterval = TimeSpan.FromSeconds(1);

    /// <summary>Alle wie viele Grundtakte Ping gemessen wird (2 → alle 2 Sekunden).</summary>
    private const int PingEveryTicks = 2;

    /// <summary>Alle wie viele Grundtakte DNS geprüft wird (10 → alle 10 Sekunden).</summary>
    private const int DnsEveryTicks = 10;

    /// <summary>Alle wie viele Grundtakte USB gescannt wird (3 → alle 3 Sekunden).</summary>
    private const int UsbEveryTicks = 3;

    /// <summary>Alle wie viele Grundtakte geprüft wird, ob die feste Lüfterdrehzahl noch aktiv ist (5 → alle 5 Sekunden).</summary>
    private const int FixedCheckEveryTicks = 5;

    /// <summary>Fehlversuche in Folge, bis ein Ping- oder DNS-Ausfall gemeldet wird.</summary>
    private const int OutageThreshold = 3;

    // ---- Abhängigkeiten (Infrastruktur) ----------------------------------------------------------

    private readonly SensorService _sensors = new();
    private readonly WlanApi _wlanApi = new();
    private readonly NetworkProbe _probe = new();
    private readonly UsbScanner _usbScanner = new();
    private readonly UsbDriveScanner _usbDriveScanner = new();
    private readonly BluetoothService _bluetooth = new();
    private readonly WlanScanner _wifiScanner = new();
    private readonly MsiAcpi _fans = new();
    private readonly CancellationTokenSource _cts = new();

    /// <summary>
    /// Zustand von Cooler Boost, bevor dieses Programm ihn zum ersten Mal verändert hat (null = noch nicht verändert).
    /// Beim Beenden wird dieser Zustand wiederhergestellt, damit die Lüfter nicht dauerhaft auf Maximum bleiben.
    /// </summary>
    private bool? _boostRestoreTo;

    /// <summary>Zeitbegrenzung für Cooler Boost; nach Ablauf schaltet der Überwachungstakt automatisch zurück.</summary>
    private readonly BoostTimer _boostTimer = new();

    /// <summary>Rechnet Drehzahlen in Prozent der Höchstdrehzahl um (lernt die Höchstwerte dazu).</summary>
    private readonly FanScale _fanScale = new();

    /// <summary>Serialisiert alle Eingriffe in die Lüfter (feste Drehzahl, Cooler Boost, Zurückstellen).</summary>
    private readonly object _fanLock = new();

    /// <summary>Gesicherter Zustand der Lüfterkennlinie vor dem Eingriff; null, solange keine feste Drehzahl eingestellt ist.</summary>
    private FanBackup? _fanBackup;

    /// <summary>Die feste Drehzahl in Prozent (60 bis 99), die dieses Programm eingestellt hat; null = keine.</summary>
    private int? _fixedPercent;

    /// <summary>Verhindert, dass der Takt das automatische Ausschalten startet, solange es schon läuft.</summary>
    private int _autoOffRunning;

    // ---- Zustand zwischen zwei Takten ------------------------------------------------------------

    private readonly OutageTracker _gatewayOutage = new(OutageThreshold);
    private readonly OutageTracker _internetOutage = new(OutageThreshold);
    private readonly OutageTracker _dnsOutage = new(OutageThreshold);

    /// <summary>Zählerstände des vorherigen Takts je Adapter-ID, zur Berechnung der Rate.</summary>
    private readonly Dictionary<string, (long Received, long Sent, DateTime At)> _previousCounters = new();

    /// <summary>Zuletzt bekannte USB-Geräte je ID, zum Erkennen von Anstecken/Abziehen; null vor dem ersten Scan.</summary>
    private Dictionary<string, UsbDevice>? _knownUsb;

    /// <summary>Zuletzt bekannter WLAN-Zustand (verbunden ja/nein, Netzwerk) zum Erkennen von Wechseln.</summary>
    private bool? _wasWlanConnected;

    /// <summary>Verbindung beim vorigen Messen; dient dem Erkennen eines Wechsels des Zugangspunkts (Roaming).</summary>
    private WlanState? _lastConnectedWlan;

    // Die letzten Messergebnisse werden von Hintergrundaufgaben geschrieben und vom Takt gelesen.
    private volatile PingResult? _lastGateway;
    private volatile PingResult? _lastInternet;
    // „volatile“ ist für bool? nicht erlaubt; deshalb als int: -1 = noch nicht gemessen, 0 = Fehler, 1 = in Ordnung.
    private volatile int _lastDns = -1;

    /// <summary>Letztes DNS-Ergebnis als bool?; null, solange noch nicht gemessen wurde.</summary>
    private bool? LastDns => _lastDns < 0 ? null : _lastDns == 1;

    // ---- Ausgabe an die höheren Schichten ---------------------------------------------------------

    /// <summary>Neue Sensorwerte liegen vor (jede Sekunde).</summary>
    public event Action<IReadOnlyList<SensorReading>>? SensorsUpdated;

    /// <summary>Neuer Netzwerkzustand liegt vor (jede Sekunde).</summary>
    public event Action<NetworkSnapshot>? NetworkUpdated;

    /// <summary>Die USB-Geräteliste liegt vor (alle drei Sekunden).</summary>
    public event Action<IReadOnlyList<UsbDevice>>? UsbUpdated;

    /// <summary>Funkmodul und gekoppelte Bluetooth-Geräte liegen vor (alle drei Sekunden).</summary>
    public event Action<BluetoothSnapshot>? BluetoothUpdated;

    /// <summary>Die Laufwerke der USB-Datenträger liegen vor (alle drei Sekunden, zusammen mit der Geräteliste).</summary>
    public event Action<IReadOnlyList<UsbDrive>>? UsbDrivesUpdated;

    /// <summary>Die Angaben aus den BIOS-Tabellen liegen vor (einmal kurz nach dem Start).</summary>
    public event Action<IReadOnlyList<InfoItem>>? BiosInfoReady;

    /// <summary>Neuer Lüfterzustand liegt vor (jede Sekunde).</summary>
    public event Action<FanState>? FansUpdated;

    /// <summary>Ein protokollwürdiges Ereignis ist aufgetreten (Ausfall, Trennung, USB ...).</summary>
    public event Action<MonitorEvent>? EventOccurred;

    /// <summary>Fehlermeldung der Sensor-Bibliothek (leer, wenn alles in Ordnung ist).</summary>
    public string SensorError => _sensors.Error;

    /// <summary>Verbindet die WLAN-Ereignisse der Windows-API mit dem Ereignisstrom dieser Klasse.</summary>
    public MonitorService()
    {
        _wlanApi.ConnectionEvent += text => Raise("WLAN", OsiLayer.PhysicalLink, text);

        // Die bisher gesehenen Höchstdrehzahlen laden, damit die Prozentanzeige von Anfang an stimmt.
        if (Storage.LoadFanMax() is { } max)
        {
            _fanScale.Load(max.Cpu, max.Gpu);
        }

        // Die zuletzt gewählte Cooler-Boost-Dauer wiederherstellen (sonst gilt die Voreinstellung von 10 Minuten).
        if (Storage.LoadBoostMinutes() is { } savedMinutes)
        {
            _boostTimer.Minutes = savedMinutes;
        }
    }

    /// <summary>Startet die Überwachung im Hintergrund. Mehrfaches Aufrufen ist nicht vorgesehen.</summary>
    public void Start() => _ = Task.Run(() => RunAsync(_cts.Token));

    /// <summary>Hauptschleife: ein Durchlauf pro Sekunde; seltenere Messungen hängen am Zähler.</summary>
    private async Task RunAsync(CancellationToken token)
    {
        // Die MSI-Schnittstelle einmal öffnen; ohne Administratorrechte oder auf Nicht-MSI-Geräten bleibt sie
        // geschlossen, und die Oberfläche zeigt den Grund (FanState.Message).
        _fans.TryOpen();
        RecoverAfterCrash();

        // Die BIOS-Tabellen ändern sich nicht: einmal im Hintergrund lesen und melden.
        _ = Task.Run(() => BiosInfoReady?.Invoke(BiosInfo.Read()), token);

        using var timer = new PeriodicTimer(FastInterval);
        var tick = 0;
        do
        {
            try
            {
                // Sensoren lesen kann länger als die Taktzeit dauern; PeriodicTimer holt verpasste Takte nicht nach.
                SensorsUpdated?.Invoke(_sensors.Read());
                var fanState = AddPercentages(_fans.Read());
                FansUpdated?.Invoke(fanState);
                CheckBoostTimer(fanState);
                if (tick % FixedCheckEveryTicks == 0)
                {
                    CheckFixedStillActive();
                }
                PublishNetwork();

                if (tick % PingEveryTicks == 0)
                {
                    _ = Task.Run(MeasurePingAsync, token);
                }
                if (tick % DnsEveryTicks == 0)
                {
                    _ = Task.Run(MeasureDnsAsync, token);
                }
                if (tick % UsbEveryTicks == 0)
                {
                    ScanUsb();
                    _ = Task.Run(ScanBluetoothAsync, token);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Ein einzelner fehlgeschlagener Durchlauf darf die Überwachung nicht beenden.
                Raise("Programm", OsiLayer.None, $"Fehler im Überwachungstakt: {ex.Message}");
            }
            tick++;
        }
        while (await WaitNextAsync(timer, token));
    }

    /// <summary>Wartet auf den nächsten Takt; liefert false, wenn die Überwachung beendet wird.</summary>
    private static async Task<bool> WaitNextAsync(PeriodicTimer timer, CancellationToken token)
    {
        try
        {
            return await timer.WaitForNextTickAsync(token);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    // ---- Lüfter ----------------------------------------------------------------------------------

    /// <summary>
    /// Schaltet Cooler Boost (alle Lüfter auf Höchstdrehzahl) ein oder aus und protokolliert das Ergebnis. Dauert bis
    /// zu einer Sekunde, weil der Controller den neuen Zustand erst bestätigen muss – nicht im Oberflächen-Thread aufrufen.
    /// Beim ersten Umschalten merkt sich der Dienst den vorherigen Zustand und stellt ihn beim Beenden wieder her.
    /// </summary>
    /// <param name="enabled">Wahr = Lüfter auf Maximum, falsch = automatische Regelung.</param>
    /// <param name="error">Bei Misserfolg der Grund; sonst leer.</param>
    /// <returns>Wahr, wenn der Controller den neuen Zustand bestätigt hat.</returns>
    public bool SetCoolerBoost(bool enabled, out string error)
    {
        lock (_fanLock)
        {
            return SetCoolerBoostLocked(enabled, out error);
        }
    }

    /// <summary>Wie <see cref="SetCoolerBoost"/>; der Aufrufer hält bereits die Sperre <c>_fanLock</c>.</summary>
    private bool SetCoolerBoostLocked(bool enabled, out string error)
    {
        _boostRestoreTo ??= _fans.Read().CoolerBoost ?? false;
        var ok = _fans.TrySetCoolerBoost(enabled, out error);
        if (ok)
        {
            // Marker für den Fall, dass das Programm hart beendet wird: Er sagt dem nächsten Start, dass zurückzuschalten ist.
            SetBoostMarker(enabled);
            // Countdown mit der gewählten Dauer starten bzw. beenden.
            if (enabled)
            {
                _boostTimer.Start(DateTime.Now);
            }
            else
            {
                _boostTimer.Stop();
            }
        }
        Raise("Lüfter", OsiLayer.None, ok
            ? (enabled
                ? "Cooler Boost eingeschaltet – Lüfter auf Maximum" + (_boostTimer.Minutes > 0 ? $" (für {_boostTimer.Minutes} Min.)" : " (ohne Zeitlimit)")
                : "Cooler Boost ausgeschaltet – automatische Lüfterregelung")
            : $"Cooler Boost konnte nicht {(enabled ? "ein" : "aus")}geschaltet werden: {error}");
        return ok;
    }

    /// <summary>Eingestellte Dauer von Cooler Boost in Minuten (0 = unbegrenzt, höchstens 59).</summary>
    public int BoostMinutes => _boostTimer.Minutes;

    /// <summary>
    /// Ändert die Dauer von Cooler Boost und merkt sie für den nächsten Programmstart. Läuft Cooler Boost gerade
    /// mit Countdown, beginnt dieser mit der neuen Dauer von vorn; war er unbegrenzt, beginnt jetzt ein Countdown.
    /// </summary>
    /// <param name="minutes">Neue Dauer, 0..59 (0 = unbegrenzt).</param>
    /// <param name="boostIsOn">Ob Cooler Boost gerade eingeschaltet ist (nur dann läuft ein Countdown).</param>
    public void SetBoostMinutes(int minutes, bool boostIsOn)
    {
        _boostTimer.Minutes = minutes;
        Storage.SaveBoostMinutes(_boostTimer.Minutes);
        if (boostIsOn)
        {
            _boostTimer.Start(DateTime.Now);
        }
    }

    /// <summary>Restzeit bis zum automatischen Ausschalten von Cooler Boost; null, wenn kein Countdown läuft.</summary>
    public TimeSpan? BoostRemaining => _boostTimer.Remaining(DateTime.Now);

    /// <summary>
    /// Wird jeden Takt aufgerufen: Beendet den Countdown, wenn Cooler Boost anderswo (z. B. in MSI Center)
    /// ausgeschaltet wurde, und schaltet automatisch zurück, sobald die Zeit abgelaufen ist.
    /// </summary>
    /// <param name="state">Der soeben gelesene Lüfterzustand.</param>
    private void CheckBoostTimer(FanState state)
    {
        if (!_boostTimer.IsRunning)
        {
            return;
        }
        if (state.CoolerBoost == false && _fixedPercent is null)
        {
            _boostTimer.Stop();   // Von außen ausgeschaltet: Nichts mehr zurückzuschalten.
            return;
        }
        if (_boostTimer.IsExpired(DateTime.Now) && Interlocked.Exchange(ref _autoOffRunning, 1) == 0)
        {
            // Das Schalten dauert bis zu einer Sekunde; deshalb nicht im Takt selbst, sondern im Hintergrund.
            _ = Task.Run(() =>
            {
                try
                {
                    Raise("Lüfter", OsiLayer.None, "Zeitlimit von Cooler Boost abgelaufen – schalte auf automatische Regelung zurück");
                    SetFanAuto(out _);
                }
                finally
                {
                    Interlocked.Exchange(ref _autoOffRunning, 0);
                }
            });
        }
    }

    // ---- Feste Drehzahl in Prozent ----------------------------------------------------------------

    /// <summary>Ergänzt einen gelesenen Lüfterzustand um die Prozentwerte und die eingestellte feste Drehzahl.</summary>
    private FanState AddPercentages(FanState state)
    {
        if (_fanScale.Observe(state.CpuRpm, state.GpuRpm))
        {
            Storage.SaveFanMax(_fanScale.CpuMax, _fanScale.GpuMax);
        }
        return state with
        {
            CpuPercent = _fanScale.CpuPercent(state.CpuRpm),
            GpuPercent = _fanScale.GpuPercent(state.GpuRpm),
            FixedPercent = _fixedPercent
        };
    }

    /// <summary>
    /// Stellt beide Lüfter auf eine feste Drehzahl. 100 % schaltet Cooler Boost ein (echte Höchstdrehzahl); 60 bis 99 %
    /// setzen alle Stufen der Lüfterkennlinie auf diesen Wert. Werte unter 60 % werden abgewiesen, bevor etwas geschrieben
    /// wird. Das Zeitlimit (siehe <see cref="SetBoostMinutes"/>) gilt auch hier. Dauert bis zu etwa einer Sekunde –
    /// nicht im Oberflächen-Thread aufrufen.
    /// </summary>
    /// <param name="percent">Gewünschte Drehzahl, 60 bis 100.</param>
    /// <param name="error">Bei Misserfolg der Grund; sonst leer.</param>
    /// <returns>Wahr, wenn der Controller die Einstellung bestätigt hat.</returns>
    public bool SetFanPercent(int percent, out string error)
    {
        lock (_fanLock)
        {
            error = FanPlan.Validate(percent) ?? "";
            if (error.Length > 0)
            {
                Raise("Lüfter", OsiLayer.None, $"Feste Lüfterdrehzahl abgelehnt: {error}");
                return false;
            }

            if (FanPlan.UsesCoolerBoost(percent))
            {
                // Höchstdrehzahl: erst eine eigene Kennlinie zurücknehmen, dann Cooler Boost.
                if (_fanBackup is not null && !RestoreTableLocked(out error))
                {
                    return false;
                }
                return SetCoolerBoostLocked(true, out error);
            }

            // Schutzabfrage zuerst: auf nicht getesteten Controller-Plattformen wird die Kennlinie nicht einmal gelesen.
            var support = FanSupport.Evaluate(_fans.Firmware, Storage.LoadApprovedFirmware());
            if (!support.AllowsPercentControl)
            {
                error = support.Message;
                Raise("Lüfter", OsiLayer.None, $"Feste Lüfterdrehzahl gesperrt: {error}");
                return false;
            }

            // 60 bis 99 %: Cooler Boost würde die Kennlinie übersteuern, also zuerst aus.
            if (_fans.Read().CoolerBoost == true && !SetCoolerBoostLocked(false, out error))
            {
                return false;
            }

            // Den alten Zustand sichern – und zwar in die Datei, BEVOR etwas geschrieben wird (Absturzschutz).
            var backup = _fanBackup ?? _fans.ReadBackup();
            if (backup is null)
            {
                error = "Die aktuelle Lüfterkennlinie ist nicht lesbar – es wird nichts verändert.";
                Raise("Lüfter", OsiLayer.None, error);
                return false;
            }
            if (_fanBackup is null)
            {
                SaveBackupFile(backup);
            }

            var ok = _fans.TrySetFixedPercent(percent, backup, out _, out error);
            if (ok)
            {
                _fanBackup = backup;
                _fixedPercent = percent;
                _boostTimer.Start(DateTime.Now);
                Raise("Lüfter", OsiLayer.None, $"Lüfter fest auf {percent} % gestellt" +
                    (_boostTimer.Minutes > 0 ? $" (für {_boostTimer.Minutes} Min.)" : " (ohne Zeitlimit)"));
            }
            else
            {
                // TrySetFixedPercent hat den alten Zustand schon zurückgeschrieben.
                if (_fanBackup is null)
                {
                    DeleteBackupFile();
                }
                Raise("Lüfter", OsiLayer.None, $"Feste Lüfterdrehzahl fehlgeschlagen: {error}");
            }
            return ok;
        }
    }

    /// <summary>
    /// Schaltet die Lüfter zurück auf die automatische Regelung: eigene Kennlinie zurücknehmen und Cooler Boost ausschalten.
    /// </summary>
    /// <param name="error">Bei Misserfolg der Grund; sonst leer.</param>
    /// <returns>Wahr, wenn alles wieder automatisch läuft.</returns>
    public bool SetFanAuto(out string error)
    {
        lock (_fanLock)
        {
            error = "";
            var ok = true;
            if (_fanBackup is not null)
            {
                ok = RestoreTableLocked(out error);
            }
            if (_fans.Read().CoolerBoost == true)
            {
                ok &= SetCoolerBoostLocked(false, out var boostError);
                if (error.Length == 0)
                {
                    error = boostError;
                }
            }
            _boostTimer.Stop();
            if (ok)
            {
                Raise("Lüfter", OsiLayer.None, "Lüfter wieder auf automatischer Regelung");
            }
            return ok;
        }
    }

    /// <summary>Schreibt die gesicherte Kennlinie zurück; bei Erfolg wird die Sicherung gelöscht. Aufrufer hält <c>_fanLock</c>.</summary>
    private bool RestoreTableLocked(out string error)
    {
        error = "";
        if (_fanBackup is null)
        {
            return true;
        }
        var ok = _fans.TryRestoreBackup(_fanBackup, out error);
        if (ok)
        {
            _fanBackup = null;
            _fixedPercent = null;
            DeleteBackupFile();
        }
        else
        {
            Raise("Lüfter", OsiLayer.None, $"Lüfterkennlinie konnte nicht zurückgestellt werden: {error}");
        }
        return ok;
    }

    /// <summary>
    /// Alle paar Sekunden: Hat der Controller oder MSI Center die feste Drehzahl inzwischen zurückgesetzt, wird sie nicht länger
    /// als aktiv angezeigt (und die Sicherung verworfen, weil der Zustand von jemand anderem verändert wurde).
    /// </summary>
    private void CheckFixedStillActive()
    {
        if (_fixedPercent is not { } percent || _fans.IsFixedPercentStillActive(percent))
        {
            return;
        }
        lock (_fanLock)
        {
            if (_fixedPercent is null || _fans.IsFixedPercentStillActive(_fixedPercent.Value))
            {
                return;
            }
            Raise("Lüfter", OsiLayer.None, "Die feste Lüfterdrehzahl wurde vom Controller oder von MSI Center zurückgesetzt");
            _fixedPercent = null;
            _fanBackup = null;
            DeleteBackupFile();
            _boostTimer.Stop();
        }
    }

    /// <summary>Schreibt die Sicherung als Textzeile in den Datenordner (Absturzschutz).</summary>
    private static void SaveBackupFile(FanBackup backup)
    {
        try
        {
            Directory.CreateDirectory(Storage.DataDir);
            File.WriteAllText(Storage.FanBackupFile, backup.Serialize());
        }
        catch
        {
            // Ohne Datei fehlt nur der Schutz nach hartem Beenden; die feste Drehzahl selbst funktioniert trotzdem.
        }
    }

    /// <summary>Löscht die Sicherungsdatei, falls vorhanden.</summary>
    private static void DeleteBackupFile()
    {
        try
        {
            if (File.Exists(Storage.FanBackupFile))
            {
                File.Delete(Storage.FanBackupFile);
            }
        }
        catch
        {
            // Eine nicht löschbare Datei wird beim nächsten Start erneut geprüft und dann gelöscht.
        }
    }

    /// <summary>
    /// Stellt Cooler Boost auf den Zustand zurück, den er vor dem ersten Umschalten dieses Programms hatte. Tut nichts,
    /// wenn das Programm ihn nie verändert hat oder er schon stimmt; darf beliebig oft aufgerufen werden (auch bei Abstürzen
    /// und beim Beenden) und wirft nie eine Ausnahme.
    /// </summary>
    public void RestoreFans()
    {
        try
        {
            if (_fanBackup is not null)
            {
                RestoreTableLocked(out _);
            }
            if (_boostRestoreTo is { } original)
            {
                if (_fans.Read().CoolerBoost is { } current && current != original)
                {
                    _fans.TrySetCoolerBoost(original, out _);
                }
                SetBoostMarker(false);
            }
        }
        catch
        {
            // Beim Beenden oder Abstürzen darf diese Rückstellung nichts mehr zusätzlich kaputt machen.
        }
    }

    /// <summary>
    /// Läuft einmal beim Start: Fand die letzte Sitzung ein hartes Ende (Absturz ohne Aufräumen, Task-Manager,
    /// Stromausfall) bei eingeschaltetem Cooler Boost, steht noch der Marker im Datenordner; dann wird zurückgeschaltet.
    /// </summary>
    private void RecoverAfterCrash()
    {
        try
        {
            if (File.Exists(BoostMarkerPath) && _fans.Read().CoolerBoost == true)
            {
                var ok = _fans.TrySetCoolerBoost(false, out var error);
                Raise("Lüfter", OsiLayer.None, ok
                    ? "Cooler Boost stand noch von der letzten Sitzung an (unsauber beendet) – wieder ausgeschaltet"
                    : $"Cooler Boost steht noch von der letzten Sitzung an und ließ sich nicht ausschalten: {error}");
            }
            SetBoostMarker(false);

            // Blieb eine Sicherung der Lüfterkennlinie liegen, stand beim harten Beenden noch eine feste Drehzahl:
            // die alte Kennlinie zurückschreiben.
            if (File.Exists(Storage.FanBackupFile) && FanBackup.TryParse(File.ReadAllText(Storage.FanBackupFile)) is { } stale)
            {
                var ok = _fans.TryRestoreBackup(stale, out var restoreError);
                Raise("Lüfter", OsiLayer.None, ok
                    ? "Feste Lüfterdrehzahl stand noch von der letzten Sitzung an (unsauber beendet) – alte Kennlinie wiederhergestellt"
                    : $"Feste Lüfterdrehzahl von der letzten Sitzung ließ sich nicht zurückstellen: {restoreError}");
                if (ok)
                {
                    DeleteBackupFile();
                }
            }
            else
            {
                DeleteBackupFile();
            }
        }
        catch
        {
            // Ohne Marker-Prüfung läuft das Programm normal weiter.
        }
    }

    /// <summary>Pfad der Marker-Datei, die anzeigt, dass dieses Programm Cooler Boost eingeschaltet hat.</summary>
    private static string BoostMarkerPath => Path.Combine(Storage.DataDir, "cooler-boost-an.marker");

    /// <summary>Legt die Marker-Datei an (Cooler Boost an) oder löscht sie (aus).</summary>
    /// <param name="boostOn">Wahr, wenn dieses Programm Cooler Boost gerade eingeschaltet hat.</param>
    private static void SetBoostMarker(bool boostOn)
    {
        try
        {
            if (boostOn)
            {
                Directory.CreateDirectory(Storage.DataDir);
                File.WriteAllText(BoostMarkerPath, DateTime.Now.ToString("O"));
            }
            else if (File.Exists(BoostMarkerPath))
            {
                File.Delete(BoostMarkerPath);
            }
        }
        catch (IOException)
        {
            // Ohne Marker fehlt nur der Schutz für den seltenen Fall eines harten Beendens.
        }
    }

    // ---- Netzwerk --------------------------------------------------------------------------------

    /// <summary>Liest Adapter und WLAN, berechnet Raten, erkennt WLAN-Wechsel und veröffentlicht den Zustand.</summary>
    private void PublishNetwork()
    {
        var now = DateTime.Now;
        var rates = new List<AdapterRate>();
        foreach (var adapter in _probe.GetAdapters())
        {
            double down = 0, up = 0;
            if (_previousCounters.TryGetValue(adapter.Id, out var previous))
            {
                var seconds = (now - previous.At).TotalSeconds;
                if (seconds > 0)
                {
                    // Max(0, …) fängt Zählerüberläufe und -rücksetzer ab.
                    down = Math.Max(0, adapter.BytesReceived - previous.Received) / seconds;
                    up = Math.Max(0, adapter.BytesSent - previous.Sent) / seconds;
                }
            }
            _previousCounters[adapter.Id] = (adapter.BytesReceived, adapter.BytesSent, now);
            rates.Add(new AdapterRate(adapter, down, up));
        }

        var wlan = _wlanApi.Query();
        DetectWlanChange(wlan);
        NetworkUpdated?.Invoke(new NetworkSnapshot(rates, wlan, _lastGateway, _lastInternet, LastDns));
    }

    /// <summary>Meldet, wenn die WLAN-Verbindung erstmals steht oder verloren geht (Schicht 1–2).</summary>
    private void DetectWlanChange(IReadOnlyList<WlanState> wlan)
    {
        if (wlan.Count == 0)
        {
            return;
        }
        var connected = wlan.Any(w => w.Connected);
        var current = wlan.FirstOrDefault(w => w.Connected);
        if (ScanChanges.Roaming(_lastConnectedWlan, current, _lastWifiScan ?? [], OuiTable.Default) is { } roaming)
        {
            Raise("WLAN", OsiLayer.PhysicalLink, roaming);
        }
        _lastConnectedWlan = current;
        if (_wasWlanConnected is not null && _wasWlanConnected != connected)
        {
            Raise("WLAN", OsiLayer.PhysicalLink, connected
                ? $"Funkverbindung steht wieder („{wlan.First(w => w.Connected).Ssid}“)"
                : "Funkverbindung verloren (kein WLAN verbunden)");
        }
        _wasWlanConnected = connected;
    }

    /// <summary>
    /// Pingt Router und Internet an. Zusammen mit dem WLAN-Zustand zeigt das die Ebene des Fehlers:
    /// Router erreichbar, Internet nicht → Problem hinter dem Router; Router nicht erreichbar → Problem im Funknetz.
    /// </summary>
    private async Task MeasurePingAsync()
    {
        var gatewayAddress = _probe.GetAdapters()
            .Where(a => a.IsUp && a.Gateway != "" && (a.Kind is "WLAN" or "LAN"))
            .Select(a => a.Gateway)
            .FirstOrDefault();

        var internetTask = _probe.PingAsync(NetworkProbe.InternetTarget);
        var gatewayTask = gatewayAddress is null ? Task.FromResult<PingResult?>(null) : AsNullable(_probe.PingAsync(gatewayAddress));

        _lastInternet = await internetTask;
        _lastGateway = await gatewayTask;

        Track(_gatewayOutage, _lastGateway, OsiLayer.Network, "Router (Gateway)");
        Track(_internetOutage, _lastInternet, OsiLayer.Network, "Internet (1.1.1.1)");
    }

    /// <summary>Wandelt eine Ping-Aufgabe in eine Aufgabe mit optionalem Ergebnis um (für den Fall „kein Router“).</summary>
    private static async Task<PingResult?> AsNullable(Task<PingResult> task) => await task;

    /// <summary>Prüft die Namensauflösung (Schicht 7) und meldet Ausfälle.</summary>
    private async Task MeasureDnsAsync()
    {
        var ok = await _probe.DnsWorksAsync();
        _lastDns = ok ? 1 : 0;
        ReportOutage(_dnsOutage, ok, OsiLayer.Application, "Namensauflösung (DNS)");
    }

    /// <summary>Wertet ein Ping-Ergebnis aus und meldet Beginn und Ende eines Ausfalls.</summary>
    private void Track(OutageTracker tracker, PingResult? result, OsiLayer layer, string what)
    {
        if (result is not null)
        {
            ReportOutage(tracker, result.Success, layer, what);
        }
    }

    /// <summary>Übersetzt den Zustandswechsel eines <see cref="OutageTracker"/> in ein Ereignis.</summary>
    private void ReportOutage(OutageTracker tracker, bool ok, OsiLayer layer, string what)
    {
        switch (tracker.Report(ok, DateTime.Now, out var duration))
        {
            case OutageTracker.Change.OutageBegan:
                Raise("Netzwerk", layer, $"AUSFALL: {what} antwortet nicht mehr ({OutageThreshold} Versuche in Folge)");
                break;
            case OutageTracker.Change.OutageEnded:
                Raise("Netzwerk", layer, $"{what} wieder erreichbar – Ausfall dauerte {duration.TotalSeconds:0} s");
                break;
        }
    }

    // ---- USB -------------------------------------------------------------------------------------

    /// <summary>Scannt USB, vergleicht mit dem letzten Stand und meldet angesteckte und abgezogene Geräte.</summary>
    private void ScanUsb()
    {
        var devices = _usbScanner.Scan();
        if (devices.Count == 0 && _knownUsb is { Count: > 0 })
        {
            return;   // Leeres Ergebnis nach vollem Stand ist fast sicher ein WMI-Aussetzer, kein Massen-Abziehen.
        }

        var current = devices.GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.First());
        if (_knownUsb is not null)
        {
            foreach (var added in current.Values.Where(d => !_knownUsb.ContainsKey(d.Id)))
            {
                Raise("USB", OsiLayer.None, $"Angesteckt: {added.Name}");
            }
            foreach (var removed in _knownUsb.Values.Where(d => !current.ContainsKey(d.Id)))
            {
                Raise("USB", OsiLayer.None, $"Abgezogen: {removed.Name}");
            }
        }
        _knownUsb = current;
        UsbUpdated?.Invoke(devices);

        // Laufwerke der USB-Datenträger (Buchstabe, Größe, freier Platz).
        UsbDrivesUpdated?.Invoke(_usbDriveScanner.Scan());
    }

    // ---- Bluetooth und Scanner -------------------------------------------------------------------

    /// <summary>Zuletzt bekannte gekoppelte Bluetooth-Geräte; null vor dem ersten Lesen (dann gibt es keine Ereignisse).</summary>
    private IReadOnlyList<BluetoothDevice>? _knownBluetooth;

    /// <summary>Verhindert, dass sich zwei langsame Bluetooth-Abfragen überlappen (0 = frei, 1 = läuft).</summary>
    private int _bluetoothBusy;

    /// <summary>Liest die gekoppelten Geräte und meldet Koppeln, Entkoppeln, Verbinden und Trennen als Ereignis.</summary>
    private async Task ScanBluetoothAsync()
    {
        if (Interlocked.Exchange(ref _bluetoothBusy, 1) == 1)
        {
            return;
        }
        try
        {
            var snapshot = await _bluetooth.ReadPairedAsync();
            if (snapshot is null)
            {
                return;   // Windows hat nicht geantwortet: Stand beibehalten, nichts melden.
            }
            if (_knownBluetooth is not null)
            {
                foreach (var text in BluetoothChanges.Describe(_knownBluetooth, snapshot.Devices))
                {
                    Raise("Bluetooth", OsiLayer.None, text);
                }
            }
            _knownBluetooth = snapshot.Devices;
            BluetoothUpdated?.Invoke(snapshot);
        }
        finally
        {
            Volatile.Write(ref _bluetoothBusy, 0);
        }
    }

    /// <summary>Sucht WLAN-Netze in der Umgebung (dauert etwa 4 Sekunden), stärkste zuerst.</summary>
    /// <param name="token">Zum Abbrechen.</param>
    /// <param name="automatic">Wahr bei einem automatisch wiederholten Lauf: dann steht nur bei Änderungen etwas im Protokoll.</param>
    public async Task<List<WifiNetwork>> ScanWifiAsync(CancellationToken token = default, bool automatic = false)
    {
        var result = await _wifiScanner.ScanAsync(token);
        LogScan("WLAN-Scan", ScanChanges.Wifi(_lastWifiScan, result), result.Count, automatic);
        if (result.Count > 0)
        {
            _lastWifiScan = result;   // Ein leerer Lauf (WLAN aus) soll nicht alles als „verschwunden“ gelten lassen.
        }
        return result;
    }

    /// <summary>Ergebnis der letzten WLAN-Suche; Vergleichsbasis für „neu gefunden“ und „nicht mehr gefunden“.</summary>
    private IReadOnlyList<WifiNetwork>? _lastWifiScan;

    /// <summary>Ergebnis der letzten Bluetooth-Suche; Vergleichsbasis wie bei WLAN.</summary>
    private IReadOnlyList<BluetoothDevice>? _lastBluetoothScan;

    /// <summary>
    /// Schreibt die Ergebnisse eines Suchlaufs ins Ereignisprotokoll. Bei einem leeren Ergebnis nur die Zusammenfassung,
    /// damit ein ausgeschaltetes Funkmodul keine Meldungen „alles verschwunden“ erzeugt.
    /// </summary>
    /// <param name="source">Bereich im Protokoll.</param>
    /// <param name="texts">Zusammenfassung zuerst, danach die einzelnen Funde.</param>
    /// <param name="found">Anzahl der Funde im Lauf.</param>
    /// <param name="automatic">Automatischer Lauf: Ohne Änderung (nur die Zusammenfassung) wird nichts geschrieben.</param>
    private void LogScan(string source, List<string> texts, int found, bool automatic)
    {
        if (automatic && texts.Count <= 1)
        {
            return;
        }
        foreach (var text in found == 0 ? texts.Take(1) : texts)
        {
            Raise(source, OsiLayer.None, text);
        }
    }

    /// <summary>Sucht die angegebene Zeit lang Bluetooth-Geräte in der Umgebung, stärkstes Signal zuerst.</summary>
    /// <param name="duration">Dauer der Suche.</param>
    /// <param name="token">Zum Abbrechen.</param>
    /// <param name="automatic">Wahr bei einem automatisch wiederholten Lauf: dann steht nur bei Änderungen etwas im Protokoll.</param>
    public async Task<List<BluetoothDevice>> ScanBluetoothNearbyAsync(TimeSpan duration, CancellationToken token = default, bool automatic = false)
    {
        var result = await _bluetooth.ScanAsync(duration, token);
        LogScan("Bluetooth-Scan", ScanChanges.Bluetooth(_lastBluetoothScan, result), result.Count, automatic);
        if (result.Count > 0)
        {
            _lastBluetoothScan = result;
        }
        return result;
    }

    // ---- Hilfsmethoden ---------------------------------------------------------------------------

    /// <summary>Erzeugt ein Ereignis, schreibt es ins Protokoll und meldet es nach oben.</summary>
    private void Raise(string source, OsiLayer layer, string text)
    {
        var evt = new MonitorEvent(DateTime.Now, source, layer, text);
        Storage.AppendLog($"{evt.Time:yyyy-MM-dd HH:mm:ss}\t{source}\t{LayerText(layer)}\t{text}");
        EventOccurred?.Invoke(evt);
    }

    /// <summary>Kurztext der OSI-Schicht für Protokoll und Anzeige.</summary>
    public static string LayerText(OsiLayer layer) => layer switch
    {
        OsiLayer.PhysicalLink => "Schicht 1–2 (Funk/Link)",
        OsiLayer.Network => "Schicht 3 (IP)",
        OsiLayer.Application => "Schicht 7 (DNS)",
        _ => "–"
    };

    /// <summary>Beendet die Überwachung und gibt alle Hardwarezugriffe frei.</summary>
    public void Dispose()
    {
        _cts.Cancel();

        // Die Lüfter sollen nicht auf Maximum bleiben, nachdem das Fenster geschlossen wurde.
        RestoreFans();

        _wlanApi.Dispose();
        _wifiScanner.Dispose();
        _sensors.Dispose();
        _cts.Dispose();
    }
}
