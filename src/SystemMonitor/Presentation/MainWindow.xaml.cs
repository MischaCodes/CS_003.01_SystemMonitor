using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SystemMonitor.Domain;
using SystemMonitor.Infrastructure;
using SystemMonitor.Services;

namespace SystemMonitor.Presentation;

/// <summary>
/// Hauptfenster. Es kennt nur die Schichten darunter (Services, Domain) und enthält keine Messlogik:
/// Es nimmt Ereignisse des <see cref="MonitorService"/> entgegen, wechselt in den Oberflächen-Thread
/// und aktualisiert die Anzeige.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Höchstzahl der angezeigten Ereignisse; ältere werden aus der Liste (nicht aus der Datei) entfernt.</summary>
    private const int MaxEvents = 500;

    private readonly MonitorService _monitor = new();

    // Datenquellen der Tabellen. Zeilen werden in-place aktualisiert statt ersetzt.
    private readonly Dictionary<string, SensorRow> _sensorByKey = new();

    /// <summary>Die Reiter der Geräte, geordnet nach Geräte-Kennung (HardwareId).</summary>
    private readonly Dictionary<string, SensorTab> _sensorTabs = new();

    /// <summary>
    /// Eine Gruppe von Geräten (oberste Reiterebene, z. B. „Memory“) mit ihrem Reiter, dem inneren Reiterfeld für die
    /// Geräte und den bereits vergebenen Geräteüberschriften (um gleichnamige Geräte zu erkennen).
    /// </summary>
    /// <param name="Index">Position in <see cref="Descriptions.DeviceGroups"/>; bestimmt die Reihenfolge der Gruppen.</param>
    /// <param name="Item">Der Reiter der Gruppe im Hauptfenster.</param>
    /// <param name="Tabs">Das innere Reiterfeld mit je einem Reiter pro Gerät.</param>
    /// <param name="Titles">Bereits vergebene Überschriften innerhalb der Gruppe.</param>
    private sealed record DeviceGroup(int Index, TabItem Item, TabControl Tabs, HashSet<string> Titles);

    /// <summary>Die bisher angelegten Gruppen, nach Gruppenindex.</summary>
    private readonly Dictionary<int, DeviceGroup> _groups = new();
    private readonly ObservableCollection<AdapterRow> _adapterRows = new();
    private readonly Dictionary<string, AdapterRow> _adapterById = new();
    private readonly ObservableCollection<UsbRow> _usbRows = new();
    private readonly UsbDriverReader _usbDriverReader = new();
    private readonly ObservableCollection<BluetoothRow> _bluetoothRows = new();
    private readonly ObservableCollection<WifiRow> _wifiRows = new();
    private readonly ObservableCollection<BluetoothScanRow> _bluetoothScanRows = new();
    /// <summary>Zustand des Bluetooth-Funkmoduls laut letztem Lesen; erklärt, warum eine Suche nichts findet.</summary>
    private string _bluetoothRadio = "";
    /// <summary>Zuletzt gemeldete vollständige USB-Liste, damit der Schalter „alles anzeigen“ sofort wirkt.</summary>
    private IReadOnlyList<UsbDevice> _lastUsbDevices = [];

    /// <summary>Zähler, damit eine späte Treiberantwort für ein schon abgewähltes Gerät verworfen wird.</summary>
    private int _usbDetailRequest;
    private readonly ObservableCollection<UsbDriveRow> _usbDriveRows = new();
    private readonly ObservableCollection<MonitorEvent> _events = new();

    /// <summary>Ein Reiter mit den Sensoren eines Geräts.</summary>
    /// <param name="Rows">Die Sensorzeilen dieses Geräts; die Tabelle des Reiters zeigt sie an.</param>
    /// <param name="NameColumn">Spalte „Sensor“.</param>
    /// <param name="ValueColumns">Die drei Wertespalten (Wert, Min, Max); sie haben immer dieselbe Breite.</param>
    private sealed class SensorTab
    {
        /// <summary>Die Sensorzeilen dieses Geräts; alle Tabellen des Reiters zeigen sie (gefiltert) an.</summary>
        public ObservableCollection<SensorRow> Rows { get; } = new();

        /// <summary>Alle Spalten „Sensor“ des Geräts (eine je Tabelle); sie haben immer dieselbe Breite.</summary>
        public List<DataGridColumn> NameColumns { get; } = new();

        /// <summary>Alle Wertespalten (Wert, Min, Max) des Geräts; sie haben immer dieselbe Breite.</summary>
        public List<DataGridColumn> ValueColumns { get; } = new();

        /// <summary>Der Reiter des Geräts in seiner Gruppe; seine Überschrift enthält bei Datenträgern die Laufwerksbuchstaben.</summary>
        public TabItem? Item { get; set; }

        /// <summary>Überschrift des Reiters ohne Laufwerksbuchstaben (bei gleichnamigen Geräten mit Kennung ergänzt).</summary>
        public string BaseTitle { get; set; } = "";

        /// <summary>Die Textzeile unter dem Gerätenamen (bei Datenträgern: Anschluss, Typ, Größe, Laufwerke).</summary>
        public TextBlock? InfoText { get; set; }

        /// <summary>
        /// Das Reiterfeld mit einem Reiter je Sensorart (Temperatur, Takt, Auslastung …); null, wenn das Gerät
        /// so wenige Sensoren hat, dass eine einzige, nach Art gruppierte Tabelle reicht.
        /// </summary>
        public TabControl? KindTabs { get; init; }
    }

    /// <summary>
    /// Ab so vielen Sensoren wird ein Gerät nach Sensorart in Unterreiter aufgeteilt (z. B. der Prozessor mit über
    /// hundert Sensoren). Kleinere Geräte bleiben bei einer einzigen, nach Art gruppierten Liste.
    /// </summary>
    private const int SplitThreshold = 12;

    /// <summary>Misst Textbreiten für die festen Spaltenbreiten der Sensortabellen; entsteht beim ersten Gebrauch.</summary>
    private ColumnSizer? _sizer;

    /// <summary>Erstellt das Fenster, verbindet Tabellen und Überwachung und startet die Messung.</summary>
    public MainWindow()
    {
        InitializeComponent();

        // Die Reiter der Sensoren entstehen später, sobald die ersten Messwerte eines Geräts eintreffen.
        AdapterGrid.ItemsSource = _adapterRows;
        UsbGrid.ItemsSource = _usbRows;
        UsbDriveGrid.ItemsSource = _usbDriveRows;
        BluetoothGrid.ItemsSource = _bluetoothRows;
        WifiGrid.ItemsSource = _wifiRows;
        foreach (var band in ChannelMap.Bands)
        {
            WifiBandBox.Items.Add(band);
        }
        WifiBandBox.SelectedIndex = 0;
        BluetoothScanGrid.ItemsSource = _bluetoothScanRows;
        foreach (var filter in DeviceBars.Filters)
        {
            BluetoothFilterBox.Items.Add(filter);
        }
        BluetoothFilterBox.SelectedIndex = 0;
        EventGrid.ItemsSource = _events;
        _eventView = System.Windows.Data.CollectionViewSource.GetDefaultView(_events);
        _eventView.Filter = o => o is MonitorEvent e
            && EventFilter.Matches(e, EventSourceBox.SelectedItem as string, EventSearchBox.Text);
        EventSourceBox.Items.Add(EventFilter.AllSources);
        EventSourceBox.SelectedIndex = 0;

        // Erklärtexte (Tooltips) für die festen Reiter und die Spaltenüberschriften der festen Tabellen.
        NetworkTab.ToolTip = Tip(Descriptions.NetworkTab);
        UsbTab.ToolTip = Tip(Descriptions.UsbTab);
        EventsTab.ToolTip = Tip(Descriptions.EventsTab);
        FanTab.ToolTip = Tip(Descriptions.FanTab);
        BiosTab.ToolTip = Tip(Descriptions.BiosTab);

        // Tabelle „BIOS / Controller“: nach Abschnitt gruppiert, Reihenfolge wie angelegt.
        var biosView = new ListCollectionView(_infoRows) { CustomSort = new InfoRowComparer() };
        biosView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(InfoRow.Section)));
        BiosGrid.ItemsSource = biosView;
        BiosGrid.GroupStyle.Add((GroupStyle)FindResource("KindGroupStyle"));
        FillBoostMinutes();
        FillFanPercent();
        DescribeColumns(BiosGrid, Descriptions.InfoColumns);
        DescribeColumns(AdapterGrid, Descriptions.AdapterColumns);
        DescribeColumns(UsbGrid, Descriptions.UsbColumns);
        DescribeColumns(UsbDriveGrid, Descriptions.UsbDriveColumns);
        BluetoothTab.ToolTip = Tip(Descriptions.BluetoothTab);
        WifiScannerTab.ToolTip = Tip(Descriptions.WifiScannerTab);
        BluetoothScannerTab.ToolTip = Tip(Descriptions.BluetoothScannerTab);
        DescribeColumns(BluetoothGrid, Descriptions.BluetoothColumns);
        DescribeColumns(WifiGrid, Descriptions.WifiColumns);
        DescribeColumns(BluetoothScanGrid, Descriptions.BluetoothScanColumns);
        DescribeColumns(EventGrid, Descriptions.EventColumns);

        // Reiterleiste: Mausrad scrollt seitlich, und der gewählte Reiter wird immer in den sichtbaren Bereich geholt.
        Loaded += (_, _) => EnableTabScrolling(MainTabs);
        WatchSelection(MainTabs);

        ShowStatus();

        // Die Dienste melden aus Hintergrundthreads; jede Rückmeldung wechselt per Dispatcher in den UI-Thread.
        _monitor.SensorsUpdated += s => Dispatcher.BeginInvoke(() => ApplySensors(s));
        _monitor.FansUpdated += f => Dispatcher.BeginInvoke(() => ApplyFans(f));
        _monitor.BiosInfoReady += items => Dispatcher.BeginInvoke(() => ApplyBios(items));
        _monitor.NetworkUpdated += n => Dispatcher.BeginInvoke(() => ApplyNetwork(n));
        _monitor.UsbUpdated += u => Dispatcher.BeginInvoke(() => ApplyUsb(u));
        _monitor.UsbDrivesUpdated += d => Dispatcher.BeginInvoke(() => ApplyUsbDrives(d));
        _monitor.BluetoothUpdated += b => Dispatcher.BeginInvoke(() => ApplyBluetooth(b));
        _monitor.EventOccurred += e => Dispatcher.BeginInvoke(() => AddEvent(e));
        Closed += (_, _) =>
        {
            _wifiAuto?.Cancel();
            _bluetoothAuto?.Cancel();
            _bluetoothLive.Dispose();
            _monitor.Dispose();
        };

        _monitor.Start();
    }

    // ---- Prüfmodus „Bild“ ------------------------------------------------------------------------

    /// <summary>
    /// Wartet auf die ersten Messwerte, wählt einen Reiter, markiert dessen zweite Tabellenzeile, speichert das Fenster
    /// als PNG-Bild und beendet das Programm. Nur für die Prüfung des Aussehens (Parameter --snapshot).
    /// </summary>
    /// <param name="path">Zieldatei (.png).</param>
    /// <param name="tabText">Teil der Reiterüberschrift; null = der erste Reiter bleibt gewählt.</param>
    /// <param name="scan">Bei den Scanner-Reitern vorher zweimal suchen, damit Listen und Verläufe etwas zeigen.</param>
    public async Task SaveSnapshotAsync(string path, string? tabText, bool scan = false)
    {
        await Task.Delay(TimeSpan.FromSeconds(6));   // Messwerte, Adapter und Ping sollen schon da sein.

        if (tabText is not null)
        {
            SelectTab(tabText);
        }
        if (scan && tabText?.Contains("WLAN", StringComparison.Ordinal) == true)
        {
            await RunWifiScanAsync(false);
            await Task.Delay(1500);
            await RunWifiScanAsync(false);
        }
        else if (scan && tabText?.Contains("Bluetooth", StringComparison.Ordinal) == true)
        {
            await RunBluetoothScanAsync(false);
            await RunBluetoothScanAsync(false);
        }
        UpdateLayout();
        await Task.Delay(TimeSpan.FromSeconds(1));

        // Zweite Zeile der sichtbaren Tabelle markieren, um die Farben der Auswahl zu prüfen.
        // Bei einer Gerätegruppe liegt die Tabelle im inneren Reiterfeld.
        var content = MainTabs.SelectedContent;
        while (content is TabControl nested)
        {
            content = nested.SelectedContent;
        }
        if (content is DataGrid grid)
        {
            grid.SelectedIndex = 1;
        }
        else if (content is Grid { } host && host.Children.OfType<DataGrid>().FirstOrDefault() is { } inner)
        {
            inner.SelectedIndex = 1;
        }
        UpdateLayout();
        await Task.Delay(500);

        var width = (int)Math.Ceiling(ActualWidth);
        var height = (int)Math.Ceiling(ActualHeight);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(this);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(path))
        {
            encoder.Save(stream);
        }
        System.Windows.Application.Current.Shutdown();
    }

    // ---- Statuszeile -----------------------------------------------------------------------------

    /// <summary>Zeigt, ob Administratorrechte fehlen – ohne sie bleiben Lüfter und Spannungen oft leer.</summary>
    private void ShowStatus()
    {
        var admin = SensorService.IsAdministrator;
        ElevateButton.Visibility = admin ? Visibility.Collapsed : Visibility.Visible;
        StatusText.Text = admin
            ? "Administratorrechte aktiv – alle Sensoren verfügbar."
            : "Ohne Administratorrechte sind Lüfter, Spannungen und viele Temperaturen nicht lesbar. " +
              "Netzwerk, WLAN und USB funktionieren trotzdem.";
    }

    /// <summary>Schaltet Cooler Boost auf den ursprünglichen Zustand zurück (siehe <see cref="MonitorService.RestoreFans"/>); für Abstürze und das Beenden.</summary>
    public void RestoreFans() => _monitor.RestoreFans();

    /// <summary>Das Infofenster, solange es offen ist.</summary>
    private InfoWindow? _info;

    /// <summary>Knopf „Info“: öffnet die Erklärungen; ist das Fenster schon offen, kommt es nach vorn.</summary>
    private void OnInfoClick(object sender, RoutedEventArgs e)
    {
        if (_info is not null)
        {
            _info.Activate();
            return;
        }
        _info = new InfoWindow { Owner = this };
        _info.Closed += (_, _) => _info = null;
        _info.Show();
    }

    /// <summary>Startet das Programm neu und fordert dabei Administratorrechte an (Windows fragt nach).</summary>
    private void OnElevateClick(object sender, RoutedEventArgs e)
    {
        try
        {
            // „--restart“: Die neue (Administrator-)Instanz wartet kurz, bis dieses Fenster geschlossen und die Einzelinstanz-Sperre frei ist.
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--restart") { UseShellExecute = true, Verb = "runas" });
            Close();
        }
        catch (Win32Exception)
        {
            // Der Benutzer hat die Rückfrage von Windows abgelehnt: einfach weiterlaufen.
        }
    }

    // ---- BIOS / Controller -----------------------------------------------------------------------

    /// <summary>Abschnittsname der Livewerte des Embedded Controllers.</summary>
    private const string EcSection = "Embedded Controller (live)";

    /// <summary>Reihenfolge der Abschnitte im Reiter „BIOS / Controller“: Controller zuerst, dann die BIOS-Tabellen.</summary>
    private static readonly string[] SectionOrder =
    {
        EcSection, BiosInfo.BiosSection, BiosInfo.CpuSection, BiosInfo.MemorySection
    };

    private readonly ObservableCollection<InfoRow> _infoRows = new();
    private readonly Dictionary<string, InfoRow> _infoByKey = new();

    /// <summary>Legt eine Angabe im Reiter „BIOS / Controller“ an oder aktualisiert ihren Wert.</summary>
    /// <param name="section">Abschnitt.</param>
    /// <param name="name">Bezeichnung der Angabe (zusammen mit dem Abschnitt eindeutig).</param>
    /// <param name="value">Der anzuzeigende Wert.</param>
    private void SetInfo(string section, string name, string value)
    {
        var key = section + "|" + name;
        if (_infoByKey.TryGetValue(key, out var row))
        {
            row.Value = value;
            return;
        }
        var order = Array.IndexOf(SectionOrder, section);
        row = new InfoRow { Section = section, SectionOrder = order < 0 ? SectionOrder.Length : order, Order = _infoRows.Count, Name = name, Value = value };
        _infoByKey[key] = row;
        _infoRows.Add(row);
    }

    /// <summary>Übernimmt die einmal gelesenen Angaben aus den BIOS-Tabellen in den Reiter.</summary>
    /// <param name="items">Die Angaben.</param>
    private void ApplyBios(IReadOnlyList<InfoItem> items)
    {
        foreach (var item in items)
        {
            SetInfo(item.Section, item.Name, item.Value);
        }
    }

    /// <summary>Übernimmt die Livewerte des Embedded Controllers (Temperaturen, Lüfter, Akku, Firmware) in den Reiter.</summary>
    /// <param name="state">Der aktuelle Controller-Zustand.</param>
    private void ApplyControllerValues(FanState state)
    {
        if (!state.Available)
        {
            SetInfo(EcSection, "Status", state.Message.Length > 0 ? state.Message : "nicht verfügbar");
            return;
        }
        SetInfo(EcSection, "Status", "verbunden");
        if (state.Firmware.Length > 0)
        {
            SetInfo(EcSection, "Controller-Firmware", state.Firmware);
        }
        SetInfo(EcSection, "Prozessor-Temperatur", state.CpuTemperature is { } cpu ? $"{cpu} °C" : "–");
        SetInfo(EcSection, "Grafik-Temperatur", state.GpuTemperature is { } gpu ? $"{gpu} °C" : "–");
        SetInfo(EcSection, "Prozessor-Lüfter", state.CpuRpm is { } cpuFan ? $"{cpuFan} U/min" : "–");
        SetInfo(EcSection, "Grafik-Lüfter", state.GpuRpm is { } gpuFan ? $"{gpuFan} U/min" : "–");
        SetInfo(EcSection, "Cooler Boost", state.CoolerBoost switch { true => "ein", false => "aus", _ => "–" });
        if (state.Battery is { } battery)
        {
            SetInfo(EcSection, "Akku Ladezustand", $"{battery.ChargePercent:0.0} %");
            SetInfo(EcSection, "Akku Spannung", $"{battery.Millivolts / 1000.0:0.00} V");
            SetInfo(EcSection, "Akku Restladung", $"{battery.RemainingMah} mAh");
            SetInfo(EcSection, "Akku Kapazität (voll geladen)", $"{battery.FullMah} mAh");
            SetInfo(EcSection, "Akku Kapazität (neu)", $"{battery.DesignMah} mAh");
            SetInfo(EcSection, "Akku Verschleiß", $"{battery.WearPercent:0.0} %");
            SetInfo(EcSection, "Akku Nennspannung", $"{battery.NominalMillivolts / 1000.0:0.0} V");
        }
    }

    // ---- Lüfter ----------------------------------------------------------------------------------

    /// <summary>Zuletzt gemeldeter Lüfterzustand; der Knopf schaltet immer in den jeweils anderen Zustand.</summary>
    private FanState? _fanState;

    /// <summary>Wahr, solange ein Schaltvorgang läuft; verhindert Doppelklicks.</summary>
    private bool _boostBusy;

    /// <summary>Wird einmal ausgelöst, sobald die ersten Sensorwerte angezeigt sind.</summary>
    public event Action? FirstDataShown;

    private bool _firstDataShown;

    /// <summary>Unterdrückt die Reaktion auf die Auswahlbox, solange das Programm sie selbst befüllt oder setzt.</summary>
    private bool _fillingBoostMinutes;

    /// <summary>
    /// Füllt die Auswahlbox mit 0..59 Minuten (0 = „unbegrenzt“) und wählt die gespeicherte Dauer aus
    /// (Standard 10). Die Box ist nicht editierbar: Es gibt nur diese Werte, keine Zahleneingabe.
    /// </summary>
    private void FillBoostMinutes()
    {
        _fillingBoostMinutes = true;
        for (var minutes = BoostTimer.MinMinutes; minutes <= BoostTimer.MaxMinutes; minutes++)
        {
            BoostMinutesBox.Items.Add(new ComboBoxItem
            {
                Content = minutes == 0 ? "unbegrenzt" : $"{minutes} Min.",
                Tag = minutes
            });
        }
        BoostMinutesBox.SelectedIndex = Math.Clamp(_monitor.BoostMinutes, BoostTimer.MinMinutes, BoostTimer.MaxMinutes);
        _fillingBoostMinutes = false;
    }

    /// <summary>Übernimmt die gewählte Dauer; läuft eine feste Drehzahl gerade, beginnt der Countdown neu.</summary>
    private void OnBoostMinutesChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_fillingBoostMinutes || BoostMinutesBox.SelectedItem is not ComboBoxItem { Tag: int minutes })
        {
            return;
        }
        _monitor.SetBoostMinutes(minutes, IsFanOverrideActive(_fanState));
    }

    /// <summary>Wahr, wenn die Lüfter gerade von diesem Programm festgesetzt sind (feste Prozent oder Cooler Boost).</summary>
    private static bool IsFanOverrideActive(FanState? state) => state is not null && (state.CoolerBoost == true || state.FixedPercent is not null);

    /// <summary>Die in der Auswahl gewählte Lüfterdrehzahl in Prozent (100 als Voreinstellung).</summary>
    private int SelectedFanPercent => FanPercentBox.SelectedItem is ComboBoxItem { Tag: int percent } ? percent : FanPlan.DefaultPercent;

    /// <summary>
    /// Füllt die Auswahl der Lüfterdrehzahl mit den Stufen 100, 95, 90 … 60 % (von oben nach unten). Es gibt nur diese
    /// Werte – eine zu niedrige Zahl lässt sich gar nicht erst eingeben; zusätzlich prüft der Dienst jeden Wert nochmals.
    /// </summary>
    private void FillFanPercent()
    {
        _fillingFanPercent = true;
        foreach (var percent in FanPlan.Steps)
        {
            FanPercentBox.Items.Add(new ComboBoxItem
            {
                Content = percent == FanPlan.MaxPercent ? "100 % (Maximum)" : $"{percent} %",
                Tag = percent
            });
        }
        FanPercentBox.SelectedIndex = 0;   // 100 %
        _fillingFanPercent = false;
    }

    /// <summary>Unterdrückt die Reaktion auf die Drehzahl-Auswahl, solange das Programm sie selbst befüllt.</summary>
    private bool _fillingFanPercent;

    /// <summary>
    /// Neue Drehzahl gewählt: Der Knopf zeigt den neuen Wert; sind die Lüfter gerade festgesetzt, wird die neue Drehzahl
    /// sofort übernommen (mit neu gestartetem Countdown).
    /// </summary>
    private async void OnFanPercentChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_fillingFanPercent || _boostBusy || FanPercentBox.SelectedItem is not ComboBoxItem { Tag: int percent })
        {
            return;
        }
        if (!IsFanOverrideActive(_fanState))
        {
            if (_fanState is { } idle)
            {
                ApplyFans(idle);   // nur die Knopfbeschriftung aktualisieren
            }
            return;
        }
        _boostBusy = true;
        BoostButton.IsEnabled = false;
        FanMessageText.Text = "Schalte …";
        var (ok, error) = await Task.Run(() =>
        {
            var success = _monitor.SetFanPercent(percent, out var message);
            return (success, message);
        });
        _boostBusy = false;
        FanMessageText.Text = ok ? "" : error;
        if (_fanState is { } latest)
        {
            ApplyFans(latest);
        }
    }

    /// <summary>Zeigt Drehzahlen und Cooler-Boost-Zustand an und aktiviert den Knopf, wenn die Schnittstelle erreichbar ist.</summary>
    /// <param name="state">Der neue Lüfterzustand.</param>
    private void ApplyFans(FanState state)
    {
        _fanState = state;
        ApplyControllerValues(state);
        CpuTempText.Text = state.CpuTemperature is { } cpuTemp ? $"{cpuTemp} °C" : "–";
        GpuTempText.Text = state.GpuTemperature is { } gpuTemp ? $"{gpuTemp} °C" : "–";
        CpuTempText.Foreground = TemperatureBrush(state.CpuTemperature);
        GpuTempText.Foreground = TemperatureBrush(state.GpuTemperature);

        // Drehzahl in U/min und – wie gewünscht – die aktuelle Prozentzahl dazu; der Tacho zeigt sie grafisch.
        CpuFanText.Text = FanText(state.CpuRpm, state.CpuPercent);
        GpuFanText.Text = FanText(state.GpuRpm, state.GpuPercent);
        CpuGauge.Percent = state.CpuPercent;
        GpuGauge.Percent = state.GpuPercent;
        CpuGauge.SubText = state.CpuRpm is { } cpuRpm ? $"{cpuRpm} U/min" : "";
        GpuGauge.SubText = state.GpuRpm is { } gpuRpm ? $"{gpuRpm} U/min" : "";
        if (state.Available)
        {
            FanHistory.AddSample(state.CpuTemperature, state.GpuTemperature, state.CpuPercent, state.GpuPercent);
        }

        // Zustand der Steuerung; läuft ein Countdown, steht die Restzeit als Minuten:Sekunden dabei.
        var remaining = _monitor.BoostRemaining;
        var left = remaining is { } r ? $", noch {BoostTimer.Format(r)} (Min:Sek)" : " (ohne Zeitlimit)";
        BoostStateText.Text = (state.CoolerBoost, state.FixedPercent) switch
        {
            (_, { } fixedPercent) => $"FEST auf {fixedPercent} %{left}",
            (true, _) => $"EIN – Höchstdrehzahl (100 %){left}",
            (false, _) => "Aus – automatische Lüfterregelung",
            _ => "unbekannt"
        };
        BoostStateText.Foreground = IsFanOverrideActive(state) ? (Brush)FindResource("Bad") : (Brush)FindResource("Fg");

        // Countdown-Balken: Anteil der verbleibenden Zeit an der eingestellten Dauer.
        if (remaining is { } rest && _monitor.BoostMinutes > 0)
        {
            BoostProgress.Maximum = _monitor.BoostMinutes * 60.0;
            BoostProgress.Value = Math.Min(BoostProgress.Maximum, rest.TotalSeconds);
            BoostProgress.Visibility = Visibility.Visible;
        }
        else
        {
            BoostProgress.Visibility = Visibility.Collapsed;
        }

        // Schutzabfrage für die Firmware: Auf nicht getesteten Controllern bleibt nur 100 % (Cooler Boost) wählbar.
        var support = FanSupport.Evaluate(state.Firmware, Storage.LoadApprovedFirmware());
        if (state.Available && FanPercentBox.IsEnabled != support.AllowsPercentControl)
        {
            FanPercentBox.IsEnabled = support.AllowsPercentControl;
            if (!support.AllowsPercentControl)
            {
                _fillingFanPercent = true;
                FanPercentBox.SelectedIndex = 0;   // 100 %
                _fillingFanPercent = false;
            }
        }

        if (!_boostBusy)
        {
            BoostButton.IsEnabled = state.Available && state.CoolerBoost is not null;
            BoostButton.Content = IsFanOverrideActive(state)
                ? "Zurück zur automatischen Regelung"
                : $"Lüfter auf {SelectedFanPercent} % festsetzen";
            FanMessageText.Text = state.Message;
        }
        ShowFirmwareNote(state, support);
    }

    /// <summary>
    /// Zeigt in der Lüftersteuerung immer, wie es um die Controller-Firmware steht: freigegeben (grün), neue Version derselben
    /// Plattform (orange, mit Hinweis) oder gesperrt (rot, mit Grund). Ohne MSI-Schnittstelle bleibt die Zeile weg.
    /// </summary>
    /// <param name="state">Der aktuelle Lüfterzustand (enthält die Firmware).</param>
    /// <param name="support">Ergebnis der Schutzabfrage.</param>
    private void ShowFirmwareNote(FanState state, FanSupportResult support)
    {
        if (!state.Available || state.Firmware.Length == 0)
        {
            FirmwareNoteText.Visibility = Visibility.Collapsed;
            return;
        }
        var version = FanSupport.Parse(state.Firmware).Version;
        (FirmwareNoteText.Text, FirmwareNoteText.Foreground) = support.Level switch
        {
            FanSupportLevel.Verified => ($"Controller-Firmware {version}: getestet – feste Drehzahl freigegeben.", (Brush)FindResource("Good")),
            FanSupportLevel.SameFamily => (support.Message, new SolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x43))),
            _ => (support.Message, (Brush)FindResource("Bad"))
        };
        FirmwareNoteText.Visibility = Visibility.Visible;
    }

    /// <summary>Text unter der Temperatur: „1533 U/min · 27 %“ (oder „–“, wenn nicht lesbar).</summary>
    private static string FanText(int? rpm, int? percent) =>
        rpm is { } r ? (percent is { } p ? $"{r} U/min · {p} %" : $"{r} U/min") : "–";

    /// <summary>Farbe einer Temperatur: normal bis 75 °C, orange bis 88 °C, darüber rot.</summary>
    private Brush TemperatureBrush(int? celsius) => celsius switch
    {
        null => (Brush)FindResource("Fg"),
        >= 88 => (Brush)FindResource("Bad"),
        >= 75 => new SolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x43)),
        _ => (Brush)FindResource("Good")
    };

    /// <summary>
    /// Schaltet Cooler Boost in den jeweils anderen Zustand. Das Schalten dauert bis zu einer Sekunde (der Controller
    /// bestätigt erst danach) und läuft deshalb im Hintergrund; das Ergebnis erscheint unter dem Knopf.
    /// </summary>
    private async void OnBoostClick(object sender, RoutedEventArgs e)
    {
        if (_boostBusy || _fanState is not { Available: true } state)
        {
            return;
        }
        _boostBusy = true;
        BoostButton.IsEnabled = false;
        FanMessageText.Text = "Schalte …";

        // Sind die Lüfter festgesetzt, geht es zurück zur Automatik; sonst auf die gewählte Drehzahl.
        var active = IsFanOverrideActive(state);
        var percent = SelectedFanPercent;
        var (ok, error) = await Task.Run(() =>
        {
            var success = active ? _monitor.SetFanAuto(out var autoMessage) : _monitor.SetFanPercent(percent, out autoMessage);
            return (success, autoMessage);
        });

        _boostBusy = false;
        FanMessageText.Text = ok ? "" : error;
        if (_fanState is { } latest)
        {
            ApplyFans(latest);   // Knopf und Beschriftung nach dem Schalten neu setzen.
        }
    }

    // ---- Sensoren --------------------------------------------------------------------------------

    /// <summary>
    /// Überträgt neue Sensorwerte in die Reiter: Für jedes neue Gerät entsteht ein eigener Reiter,
    /// für jeden neuen Sensor eine Zeile; bestehende Zeilen werden nur aktualisiert.
    /// </summary>
    private void ApplySensors(IReadOnlyList<SensorReading> readings)
    {
        // Die ersten Messwerte sind da: Das Startfenster („Das System liest die Daten ein“) kann sich schließen.
        if (!_firstDataShown && readings.Count > 0)
        {
            _firstDataShown = true;
            Dispatcher.BeginInvoke(() => FirstDataShown?.Invoke(), System.Windows.Threading.DispatcherPriority.Background);
        }

        // Wie viele Sensoren ein Gerät hat, entscheidet, ob sein Reiter nach Sensorart aufgeteilt wird.
        var countPerDevice = readings.GroupBy(r => r.HardwareId).ToDictionary(g => g.Key, g => g.Count());
        var updatedDisks = new HashSet<string>();

        foreach (var r in readings)
        {
            if (!_sensorByKey.TryGetValue(r.Key, out var row))
            {
                row = new SensorRow
                {
                    Key = r.Key, HardwareId = r.HardwareId, Hardware = r.Hardware, Name = r.Name,
                    Kind = r.Kind, KindText = Formatter.KindText(r.Kind)
                };
                _sensorByKey[r.Key] = row;
                var tab = GetSensorTab(r.HardwareId, r.Hardware, countPerDevice[r.HardwareId] > SplitThreshold, r.IsSolidState, r.Disk);
                tab.Rows.Add(row);
                if (tab.KindTabs is not null)
                {
                    EnsureKindTab(tab, r.Kind);   // Für eine neue Sensorart entsteht ein neuer Unterreiter.
                }
            }
            if (r.Disk is not null && updatedDisks.Add(r.HardwareId))
            {
                UpdateDiskInfo(_sensorTabs[r.HardwareId], r.Disk, r.IsSolidState);   // Buchstaben/Belegung können sich ändern.
            }
            row.Value = Formatter.Value(r.Kind, r.Value);
            row.Min = Formatter.Value(r.Kind, r.Min);
            row.Max = Formatter.Value(r.Kind, r.Max);
        }

        ShowInternalDrives(readings);

        // Spaltenbreiten nach der Aktualisierung prüfen: Sie reichen schon für den breitesten möglichen Wert
        // und wachsen nur, falls ausnahmsweise ein noch längerer Text auftritt – sie schrumpfen nie.
        foreach (var tab in _sensorTabs.Values)
        {
            FitColumns(tab);
        }
    }

    /// <summary>
    /// Stellt die Spaltenbreiten eines Reiters fest auf die größte Länge ein, die vorkommen kann: für „Sensor“ der
    /// längste Name, für „Wert“, „Min“ und „Max“ der breiteste mögliche Wert jeder vorhandenen Sensorart
    /// (z. B. „99999 U/min“) bzw. der längste tatsächlich aufgetretene Text. Dadurch springt nichts, wenn sich Werte ändern.
    /// </summary>
    private void FitColumns(SensorTab tab)
    {
        _sizer ??= new ColumnSizer(this, VisualTreeHelper.GetDpi(this).PixelsPerDip);

        var names = tab.Rows.Select(r => r.Name).Append("Sensor");
        var values = tab.Rows.SelectMany(r => new[]
            {
                Formatter.WidestValue(r.Kind),
                // Die tatsächlichen Texte zählen auch: Sie sind bei normalen Werten kürzer als der Höchstwert.
                r.Value, r.Min, r.Max
            })
            .Append("Wert").Append("Min").Append("Max");

        var nameWidth = _sizer.ColumnWidth(names);
        foreach (var column in tab.NameColumns)
        {
            Grow(column, nameWidth);
        }
        var valueWidth = _sizer.ColumnWidth(values);
        foreach (var column in tab.ValueColumns)
        {
            Grow(column, valueWidth);
        }
    }

    /// <summary>Setzt die Breite einer Spalte, aber nur, wenn sie dadurch größer wird.</summary>
    private static void Grow(DataGridColumn column, double width)
    {
        if (column.Width.UnitType != DataGridLengthUnitType.Pixel || width > column.Width.Value + 0.5)
        {
            column.Width = new DataGridLength(Math.Ceiling(width));
        }
    }

    /// <summary>
    /// Liefert den Reiter eines Geräts und legt ihn beim ersten Mal an. Er steht als Unterreiter in der Gruppe seiner
    /// Geräteart (z. B. „Memory“). Hat das Gerät viele Sensoren, enthält er selbst wieder je einen Unterreiter pro
    /// Sensorart (Temperatur, Takt, Auslastung, Leistung …); sonst eine einzige, nach Art gruppierte Tabelle.
    /// </summary>
    /// <param name="hardwareId">Eindeutige Geräte-Kennung.</param>
    /// <param name="name">Name, den das Gerät meldet; fehlt er, wird ein Ersatzname gebildet.</param>
    /// <param name="split">Wahr, wenn der Reiter nach Sensorart aufgeteilt werden soll (nur beim Anlegen wirksam).</param>
    /// <param name="isSolidState">Nur bei Datenträgern: SSD (wahr) oder Festplatte (falsch); bestimmt die Gruppe.</param>
    /// <param name="disk">Nur bei Datenträgern: Angaben laut Windows (Laufwerksbuchstaben, Größe …); sonst null.</param>
    private SensorTab GetSensorTab(string hardwareId, string name, bool split, bool? isSolidState, DiskDetails? disk)
    {
        if (_sensorTabs.TryGetValue(hardwareId, out var existing))
        {
            return existing;
        }

        // Aufgeteilt: ein inneres Reiterfeld mit derselben scrollbaren Vorlage; Tabellen entstehen je Sensorart (EnsureKindTab).
        TabControl? kindTabs = null;
        if (split)
        {
            kindTabs = NewTabControl();
        }
        var tab = new SensorTab { KindTabs = kindTabs };

        object content;
        if (kindTabs is not null)
        {
            content = kindTabs;
        }
        else
        {
            // Ungeteilt: eine Tabelle, nach Sensorart gruppiert (Temperatur, Lüfter ...) und je Gruppe nach Name sortiert.
            // Natürliche Reihenfolge: „Core #2“ vor „Core #10“.
            var view = new ListCollectionView(tab.Rows) { CustomSort = new SensorRowComparer(byKindFirst: true) };
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SensorRow.KindText)));
            var grid = NewSensorGrid(tab, view);
            grid.GroupStyle.Add((GroupStyle)FindResource("KindGroupStyle"));
            content = grid;
        }

        // Der Reiter gehört in die Gruppe seiner Geräteart (z. B. „Memory“) und steht dort als Unterreiter.
        var group = GetGroup(Descriptions.GroupOf(hardwareId, isSolidState));

        // Überschrift: Gerätename (oder Ersatzname). Gleichnamige Geräte (z. B. zwei gleiche Festplatten) werden
        // durch ihre Kennung unterscheidbar gemacht, z. B. „ST20000NM000D-3DJ113 (hdd 6)“.
        var title = Descriptions.TabTitle(hardwareId, name);
        if (!group.Titles.Add(title))
        {
            title = $"{title} ({Descriptions.IdTail(hardwareId)})";
            group.Titles.Add(title);
        }

        // Kopfzeile über dem Inhalt: Name des Geräts fett, darunter (bei Datenträgern) Anschluss, Typ, Größe und Laufwerke.
        var nameText = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        var infoText = new TextBlock
        {
            Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0), Visibility = Visibility.Collapsed
        };
        var header = new StackPanel { Margin = new Thickness(12, 8, 12, 0) };
        header.Children.Add(nameText);
        header.Children.Add(infoText);
        var page = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        page.Children.Add(header);
        page.Children.Add((UIElement)content);
        page.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, FindResource("Fg"));

        var item = new TabItem { Header = title, Content = page, Tag = hardwareId, ToolTip = Tip(Descriptions.DeviceTab(hardwareId, name)) };
        tab.Item = item;
        tab.BaseTitle = title;
        tab.InfoText = infoText;

        // Geräte einer Gruppe stehen in natürlicher Reihenfolge ihrer Kennung (nvme/2 vor nvme/10).
        var position = group.Tabs.Items.OfType<TabItem>()
            .Count(t => NaturalComparer.Instance.Compare(t.Tag as string, hardwareId) < 0);
        group.Tabs.Items.Insert(position, item);
        if (group.Tabs.SelectedItem is null)
        {
            group.Tabs.SelectedItem = item;   // Der erste Unterreiter einer Gruppe ist sofort sichtbar.
        }
        if (disk is not null)
        {
            UpdateDiskInfo(tab, disk, isSolidState);
        }

        _sensorTabs[hardwareId] = tab;
        return tab;
    }

    /// <summary>
    /// Zeigt die Angaben zu einem Datenträger an: in der Zeile unter dem Namen Anschluss, Typ, Größe und Laufwerke mit
    /// Belegung, und in der Reiterüberschrift die Laufwerksbuchstaben. Setzt nur, was sich geändert hat.
    /// </summary>
    /// <param name="tab">Der Reiter des Datenträgers.</param>
    /// <param name="disk">Aktuelle Angaben laut Windows.</param>
    /// <param name="isSolidState">Wahr = SSD, falsch = Festplatte, null = unbekannt.</param>
    private static void UpdateDiskInfo(SensorTab tab, DiskDetails disk, bool? isSolidState)
    {
        var summary = Formatter.DiskSummary(disk, isSolidState);
        if (tab.InfoText is { } info && info.Text != summary)
        {
            info.Text = summary;
            info.Visibility = Visibility.Visible;
        }

        var letters = Formatter.Letters(disk);
        var title = letters.Length > 0 ? $"{tab.BaseTitle}  [{letters}]" : tab.BaseTitle;
        if (tab.Item is { } item && !Equals(item.Header, title))
        {
            item.Header = title;
        }
    }

    /// <summary>Die Textfelder der Kachel eines internen Laufwerks im Reiter „Lüfter“.</summary>
    /// <param name="Box">Der Rahmen der Kachel (wird in die Kachelleiste eingesetzt).</param>
    /// <param name="Letters">Laufwerke mit Buchstabe und Name (z. B. „C: Windows11“).</param>
    /// <param name="Temperature">Aktuelle Temperatur.</param>
    /// <param name="Name">Name des Laufwerks.</param>
    private sealed record DriveTile(Border Box, TextBlock Letters, TextBlock Temperature, TextBlock Name);

    /// <summary>Die Kacheln der internen Laufwerke nach Geräte-Kennung.</summary>
    private readonly Dictionary<string, DriveTile> _driveTiles = new();

    /// <summary>
    /// Zeigt im Reiter „Lüfter“ je ein internes Laufwerk (nicht USB) mit Buchstaben, Namen und Temperatur an – das sind die
    /// Laufwerke, die der Lüfter mitkühlt. Als Temperatur gilt die Gesamttemperatur („Composite“) bzw. bei Festplatten
    /// „Temperature“; ohne beides die höchste Temperatur des Laufwerks. Warn- und Grenzwerte sowie Nullwerte zählen nicht.
    /// </summary>
    /// <param name="readings">Alle aktuellen Messwerte.</param>
    private void ShowInternalDrives(IReadOnlyList<SensorReading> readings)
    {
        foreach (var drive in readings.Where(r => r.Disk is { } d && !d.Bus.Equals("USB", StringComparison.OrdinalIgnoreCase) && d.Bus.Length > 0)
                     .GroupBy(r => r.HardwareId)
                     .OrderBy(g => g.Key, NaturalComparer.Instance))
        {
            var disk = drive.First().Disk!;
            var temperatures = drive.Where(r => r.Kind == SensorKind.Temperature && r.Value is > 0
                && !r.Name.Contains("Warning", StringComparison.OrdinalIgnoreCase)
                && !r.Name.Contains("Critical", StringComparison.OrdinalIgnoreCase)).ToList();
            var chosen = temperatures.FirstOrDefault(r => r.Name.Equals("Composite Temperature", StringComparison.OrdinalIgnoreCase))
                         ?? temperatures.FirstOrDefault(r => r.Name.Equals("Temperature", StringComparison.OrdinalIgnoreCase))
                         ?? temperatures.OrderByDescending(r => r.Value).FirstOrDefault();

            if (!_driveTiles.TryGetValue(drive.Key, out var tile))
            {
                tile = NewDriveTile();
                // Kacheln stehen in der Reihenfolge der Laufwerksnummern (nvme/2 vor nvme/10).
                var position = _driveTiles.Keys.Count(k => NaturalComparer.Instance.Compare(k, drive.Key) < 0);
                _driveTiles[drive.Key] = tile;
                DriveTempPanel.Children.Insert(position, tile.Box);
            }
            var letters = Formatter.Letters(disk);
            tile.Letters.Text = letters.Length > 0 ? letters : "kein Buchstabe";
            tile.Name.Text = disk.Name.Length > 0 ? disk.Name : drive.First().Hardware;
            tile.Temperature.Text = chosen?.Value is { } degrees ? $"{degrees:0} °C" : "–";
        }
    }

    /// <summary>Erzeugt die (noch leere) Kachel eines Laufwerks: Buchstaben oben, Temperatur groß, Name klein darunter.</summary>
    private DriveTile NewDriveTile()
    {
        var letters = new TextBlock { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var temperature = new TextBlock { Text = "–", FontSize = 26, FontWeight = FontWeights.SemiBold };
        var name = new TextBlock { Foreground = (Brush)FindResource("Muted"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
        var stack = new StackPanel();
        stack.Children.Add(letters);
        stack.Children.Add(temperature);
        stack.Children.Add(name);
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x34, 0x41)), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14), Margin = new Thickness(3), Width = 250, Child = stack
        };
        return new DriveTile(border, letters, temperature, name);
    }

    /// <summary>
    /// Sorgt dafür, dass ein aufgeteiltes Gerät einen Unterreiter für die Sensorart hat. Die Reiter stehen in der
    /// Reihenfolge der Sensorarten (Temperatur zuerst); jeder zeigt nur die Sensoren seiner Art, nach Name sortiert.
    /// </summary>
    /// <param name="tab">Das Gerät; sein <see cref="SensorTab.KindTabs"/> darf nicht null sein.</param>
    /// <param name="kind">Sensorart, für die ein Reiter gebraucht wird.</param>
    private void EnsureKindTab(SensorTab tab, SensorKind kind)
    {
        var tabs = tab.KindTabs!;
        if (tabs.Items.OfType<TabItem>().Any(t => t.Tag is SensorKind k && k == kind))
        {
            return;
        }

        // Gefilterte Sicht auf dieselben Zeilen: nur die Sensoren dieser Art. Neue Zeilen erscheinen automatisch.
        // Natürliche Reihenfolge: „Core #2“ vor „Core #10“.
        var view = new ListCollectionView(tab.Rows)
        {
            Filter = o => o is SensorRow r && r.Kind == kind,
            CustomSort = new SensorRowComparer(byKindFirst: false)
        };

        var text = Formatter.KindText(kind);
        var item = new TabItem
        {
            Header = text, Tag = kind, Content = NewSensorGrid(tab, view),
            ToolTip = Descriptions.Kinds.TryGetValue(text, out var tip) ? Tip(tip) : null
        };

        // Einfügeposition: hinter allen Reitern mit „kleinerer“ Sensorart.
        var position = tabs.Items.OfType<TabItem>().Count(t => t.Tag is SensorKind k && k < kind);
        tabs.Items.Insert(position, item);
        if (tabs.SelectedItem is null)
        {
            tabs.SelectedIndex = 0;
        }
    }

    /// <summary>
    /// Erzeugt eine Sensortabelle mit den Spalten Sensor, Wert, Min und Max und meldet deren Spalten beim Gerät an,
    /// damit <see cref="FitColumns"/> allen Tabellen eines Geräts dieselben festen Breiten gibt.
    /// </summary>
    /// <param name="tab">Das Gerät, zu dem die Tabelle gehört.</param>
    /// <param name="view">Die anzuzeigenden Zeilen (gruppiert oder gefiltert).</param>
    private DataGrid NewSensorGrid(SensorTab tab, ICollectionView view)
    {
        var grid = new DataGrid { Margin = new Thickness(8), ItemsSource = view };

        // Die Spaltenbreiten sind fest und richten sich nach der größten vorkommenden Länge (siehe FitColumns);
        // so bleibt die Tabelle ruhig, auch wenn sich die Werte laufend ändern.
        var nameColumn = SensorColumn("Sensor", nameof(SensorRow.Name));
        var valueColumns = new[]
        {
            SensorColumn("Wert", nameof(SensorRow.Value)),
            SensorColumn("Min", nameof(SensorRow.Min)),
            SensorColumn("Max", nameof(SensorRow.Max))
        };
        grid.Columns.Add(nameColumn);
        foreach (var column in valueColumns)
        {
            grid.Columns.Add(column);
        }
        tab.NameColumns.Add(nameColumn);
        tab.ValueColumns.AddRange(valueColumns);

        DescribeColumns(grid, Descriptions.SensorColumns);
        return grid;
    }

    /// <summary>Erzeugt ein Reiterfeld mit der scrollbaren Reiterleiste („ScrollTabs“) im Aussehen des Hauptfensters.</summary>
    private TabControl NewTabControl()
    {
        var tabs = new TabControl
        {
            Style = (Style)FindResource("ScrollTabs"),
            Background = (Brush)FindResource("Panel"),
            BorderThickness = new Thickness(0)
        };
        tabs.Loaded += (_, _) => EnableTabScrolling(tabs);
        WatchSelection(tabs);
        return tabs;
    }

    /// <summary>
    /// Liefert die Gruppe mit dem angegebenen Index und legt sie beim ersten Mal an. Gruppen stehen vor den festen
    /// Reitern (Netzwerk, USB, Ereignisse) in der Reihenfolge von <see cref="Descriptions.DeviceGroups"/>,
    /// unabhängig davon, in welcher Reihenfolge die Geräte gemeldet werden.
    /// </summary>
    /// <param name="index">Gruppenindex (siehe <see cref="Descriptions.GroupOf"/>).</param>
    private DeviceGroup GetGroup(int index)
    {
        if (_groups.TryGetValue(index, out var existing))
        {
            return existing;
        }

        var (title, text) = Descriptions.DeviceGroups[index];

        // Das innere Reiterfeld verwendet dieselbe scrollbare Vorlage wie das Hauptfenster.
        var inner = NewTabControl();

        var item = new TabItem { Header = title, Content = inner, ToolTip = Tip(text) };

        // Einfügeposition: hinter allen Gruppen mit kleinerem Index, vor den festen Reitern.
        var position = _groups.Values.Count(g => g.Index < index);
        MainTabs.Items.Insert(position, item);
        if (_groups.Count == 0)
        {
            MainTabs.SelectedItem = item;   // Die erste Gruppe ist beim Start sichtbar.
        }

        var group = new DeviceGroup(index, item, inner, new HashSet<string>());
        _groups[index] = group;
        return group;
    }

    /// <summary>
    /// Wählt den ersten Reiter, dessen Überschrift den Text enthält – in der Hauptleiste oder in einer Gruppe;
    /// bei einem Unterreiter wird die zugehörige Gruppe mit gewählt. Dient dem Prüfmodus.
    /// </summary>
    /// <param name="text">Gesuchter Teil der Überschrift (Groß-/Kleinschreibung egal).</param>
    private void SelectTab(string text)
    {
        // Sucht rekursiv in allen verschachtelten Reiterfeldern; gewählt werden alle Reiter auf dem Weg zum Treffer.
        static bool Find(TabControl tabs, string text)
        {
            foreach (var item in tabs.Items.OfType<TabItem>())
            {
                if (item.Header?.ToString()?.Contains(text, StringComparison.OrdinalIgnoreCase) == true
                    || (item.Content is TabControl nested && Find(nested, text)))
                {
                    tabs.SelectedItem = item;
                    return true;
                }
            }
            return false;
        }
        Find(MainTabs, text);
    }

    /// <summary>Holt den gewählten Reiter eines Reiterfelds immer in den sichtbaren Bereich der Leiste.</summary>
    /// <param name="tabs">Das Reiterfeld (Hauptleiste oder Gruppe).</param>
    private static void WatchSelection(TabControl tabs)
    {
        tabs.SelectionChanged += (_, e) =>
        {
            // Auswahländerungen innerer Reiterfelder blubbern nach oben und dürfen die äußere Leiste nicht stören.
            if (e.OriginalSource == tabs && tabs.SelectedItem is TabItem selected)
            {
                selected.BringIntoView();
            }
        };
    }

    /// <summary>
    /// Lässt die Reiterleiste eines Reiterfelds per Mausrad seitlich scrollen. Die Leiste ist der ScrollViewer
    /// „HeaderScroll“ aus der Vorlage „ScrollTabs“ (App.xaml); sie existiert erst, nachdem das Feld geladen wurde.
    /// </summary>
    /// <param name="tabs">Das Reiterfeld (Hauptleiste oder Gruppe).</param>
    private static void EnableTabScrolling(TabControl tabs)
    {
        if (tabs.Template.FindName("HeaderScroll", tabs) is not ScrollViewer scroll)
        {
            return;
        }
        scroll.PreviewMouseWheel += (_, e) =>
        {
            // Ein Rastschritt des Rades verschiebt die Leiste um 60 Punkte; Drehung nach oben = nach links.
            scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - Math.Sign(e.Delta) * 60);
            e.Handled = true;
        };
    }

    /// <summary>
    /// Erzeugt einen Tooltip, dessen Text umbricht und höchstens 420 Punkte breit wird
    /// (ein einfacher Text-Tooltip würde lange Erklärungen in einer Zeile abschneiden).
    /// </summary>
    private static TextBlock Tip(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };

    /// <summary>
    /// Hängt an jede Spaltenüberschrift einer Tabelle einen Erklärtext, der beim Überfahren mit der Maus erscheint.
    /// </summary>
    /// <param name="grid">Die Tabelle.</param>
    /// <param name="descriptions">Erklärungen; Schlüssel ist die Überschrift der Spalte.</param>
    private void DescribeColumns(DataGrid grid, IReadOnlyDictionary<string, string> descriptions)
    {
        // Ausgangspunkt ist der allgemeine Überschriftenstil aus App.xaml, damit das Aussehen gleich bleibt.
        var baseStyle = (Style?)FindResource(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
        foreach (var column in grid.Columns)
        {
            if (Descriptions.ForColumn(descriptions, column.Header) is not { } text)
            {
                continue;
            }
            var style = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader), baseStyle);
            style.Setters.Add(new Setter(ToolTipProperty, Tip(text)));
            column.HeaderStyle = style;
        }
    }

    /// <summary>Erzeugt eine schreibgeschützte Textspalte, die einen Wert der Sensorzeile anzeigt.</summary>
    /// <param name="header">Spaltenüberschrift.</param>
    /// <param name="property">Name der Eigenschaft der <see cref="SensorRow"/>.</param>
    private static DataGridTextColumn SensorColumn(string header, string property) => new()
    {
        Header = header,
        Binding = new Binding(property) { Mode = BindingMode.OneWay },
        Width = new DataGridLength(60)   // Startbreite; FitColumns setzt sofort die endgültige Breite.
    };

    // ---- Netzwerk --------------------------------------------------------------------------------

    /// <summary>Antwortzeiten der letzten Pings zu Router und Internet; jede neue Messung kommt genau einmal hinein.</summary>
    private readonly PingHistory _gatewayHistory = new();
    private readonly PingHistory _internetHistory = new();
    private PingResult? _lastGatewayPing;
    private PingResult? _lastInternetPing;

    private static readonly System.Windows.Media.Color RouterColor = System.Windows.Media.Color.FromRgb(0x35, 0xC2, 0xB5);
    private static readonly System.Windows.Media.Color InternetColor = System.Windows.Media.Color.FromRgb(0xFF, 0x9F, 0x43);

    /// <summary>Zeichnet den Antwortzeit-Verlauf neu und fasst Schwankung und Verlust in Worten zusammen.</summary>
    private void UpdatePingChart()
    {
        var largest = new[] { _gatewayHistory.Max, _internetHistory.Max }.Max();
        PingChart.SetSeries(
            [
                new ChartSeries("Router", RouterColor, _gatewayHistory.Values),
                new ChartSeries("Internet (1.1.1.1)", InternetColor, _internetHistory.Values)
            ],
            0, PingHistory.AxisMax(largest), "ms", "Noch keine Messwerte.", "älter", "jetzt");
        PingSummaryText.Text = $"Router: {_gatewayHistory.Summary()}   ·   Internet: {_internetHistory.Summary()}";
    }

    /// <summary>Fragt auf Knopfdruck die öffentliche IP-Adresse ab (Anfrage an einen Fremddienst).</summary>
    private async void OnPublicIpClick(object sender, RoutedEventArgs e)
    {
        PublicIpButton.IsEnabled = false;
        PublicIpText.Text = "Öffentliche IP: Anfrage an api.ipify.org läuft ...";
        var ip = await Task.Run(() => new PublicIpClient().ReadAsync());
        PublicIpText.Text = ip is null
            ? "Öffentliche IP: nicht ermittelbar (kein Internet oder Dienst nicht erreichbar)"
            : $"Öffentliche IP: {ip} (Stand {DateTime.Now:HH:mm:ss})";
        PublicIpButton.IsEnabled = true;
    }

    /// <summary>Aktualisiert Adaptertabelle und OSI-Diagnose.</summary>
    private void ApplyNetwork(NetworkSnapshot snapshot)
    {
        var connectedWlan = snapshot.Wlan.FirstOrDefault(w => w.Connected);
        _connectedSsid = connectedWlan?.Ssid ?? "";
        if (_connectedBssid != (connectedWlan?.Bssid ?? ""))
        {
            _connectedBssid = connectedWlan?.Bssid ?? "";
            UpdateWifiCharts();   // Markierung „verbunden“ nachziehen
        }
        SampleSignalTimeline(connectedWlan);
        SampleBluetoothTimeline();
        foreach (var rate in snapshot.Adapters)
        {
            var a = rate.Adapter;
            if (!_adapterById.TryGetValue(a.Id, out var row))
            {
                row = new AdapterRow { Id = a.Id, Name = a.Name, Kind = a.Kind };
                _adapterById[a.Id] = row;
                _adapterRows.Add(row);
            }
            row.Status = a.IsUp ? "Aktiv" : "Getrennt";
            row.Speed = Formatter.LinkSpeed(a.SpeedBitsPerSecond);
            row.Down = Formatter.Rate(rate.DownBytesPerSecond);
            row.Up = Formatter.Rate(rate.UpBytesPerSecond);
            row.Address = a.Address;
        }

        var pingChanged = false;
        if (!ReferenceEquals(snapshot.Gateway, _lastGatewayPing))
        {
            _lastGatewayPing = snapshot.Gateway;
            _gatewayHistory.Add(snapshot.Gateway);
            pingChanged = true;
        }
        if (!ReferenceEquals(snapshot.Internet, _lastInternetPing))
        {
            _lastInternetPing = snapshot.Internet;
            _internetHistory.Add(snapshot.Internet);
            pingChanged = true;
        }
        if (pingChanged)
        {
            UpdatePingChart();
        }

        var report = NetworkDiagnosis.Evaluate(snapshot);
        VerdictText.Text = report.Verdict;
        VerdictText.Foreground = report.Healthy ? (Brush)FindResource("Good") : (Brush)FindResource("Bad");
        LinkText.Text = "Schicht 1–2 (Funk): " + report.Link;
        NetworkText.Text = "Schicht 3 (IP): " + report.Network;
        ApplicationText.Text = "Schicht 7: " + report.Application;
    }

    // ---- USB -------------------------------------------------------------------------------------

    /// <summary>Ersetzt die USB-Liste nur, wenn sich die Geräte tatsächlich geändert haben (kein Flackern).</summary>
    private void ApplyUsb(IReadOnlyList<UsbDevice> devices)
    {
        _lastUsbDevices = devices;
        var visible = UsbShowAll.IsChecked == true ? devices : UsbFilter.RealDevices(devices);
        var rows = visible.OrderBy(d => d.Name).Select(d => new UsbRow(d)).ToList();
        if (_usbRows.Select(r => (r.Id, r.State)).SequenceEqual(rows.Select(r => (r.Id, r.State))))
        {
            return;
        }
        var selectedId = (UsbGrid.SelectedItem as UsbRow)?.Id;
        _usbRows.Clear();
        foreach (var row in rows)
        {
            _usbRows.Add(row);
        }
        UsbGrid.SelectedItem = _usbRows.FirstOrDefault(r => r.Id == selectedId);
    }

    /// <summary>Schalter „Hubs und Unterfunktionen anzeigen“ wurde umgelegt: Liste sofort neu aufbauen.</summary>
    private void OnUsbShowAllChanged(object sender, RoutedEventArgs e) => ApplyUsb(_lastUsbDevices);

    /// <summary>Eine Zeile der Geräteliste im USB-Reiter: das Gerät samt lesbarer Art und lesbarem Zustand.</summary>
    private sealed class UsbRow(UsbDevice device)
    {
        public UsbDevice Device { get; } = device;
        public string Id => Device.Id;
        public string Name => Device.Name;
        public string Maker => Device.Maker;
        public string Kind => Formatter.UsbKind(Device.Class);
        public string State => Formatter.UsbState(Device.Status, Device.ErrorCode);
        public string Speed => Device.Speed?.Short ?? "–";
    }

    /// <summary>Zeigt Einzelheiten zum gewählten USB-Gerät; den Treiber fragt Windows im Hintergrund ab.</summary>
    private async void OnUsbSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var request = ++_usbDetailRequest;
        if (UsbGrid.SelectedItem is not UsbRow row)
        {
            UsbDetailText.Text = "Gerät in der Liste anklicken, um Einzelheiten zu sehen.";
            return;
        }
        var d = row.Device;
        var basis = string.Join(Environment.NewLine, new[]
        {
            $"Name: {d.Name}",
            $"Art: {row.Kind}" + (d.Class.Length > 0 ? $" (Klasse „{d.Class}“)" : ""),
            $"Hersteller: {d.Maker}",
            $"Zustand: {row.State}",
            d.Speed is { } speed ? $"Geschwindigkeit am Anschluss: {speed.Name}" : "",
            d.Speed is { Hint.Length: > 0 } slow ? "Hinweis: " + slow.Hint : "",
            d.Service.Length > 0 ? $"Treiberdienst: {d.Service}" : "",
            d.HardwareId.Length > 0 ? $"Hardware-Kennung: {d.HardwareId}" : "",
            $"Geräte-ID: {d.Id}"
        }.Where(l => l.Length > 0));
        UsbDetailText.Text = basis + Environment.NewLine + "Treiber: wird gelesen ...";

        var driver = await Task.Run(() => _usbDriverReader.Read(d.Id));
        if (request != _usbDetailRequest)
        {
            return;   // inzwischen anderes Gerät gewählt
        }
        UsbDetailText.Text = basis + Environment.NewLine + (driver is null
            ? "Treiber: nicht ermittelbar"
            : $"Treiber: {driver.Provider} {driver.Version} vom {driver.Date} ({driver.InfFile})");
    }

    /// <summary>Eine Zeile der Laufwerksliste im USB-Reiter (Größen schon als Text).</summary>
    private sealed record UsbDriveRow(string Letter, string Label, string Model, string FileSystem, string Total, string Free);

    /// <summary>Ersetzt die Laufwerksliste nur, wenn sich etwas geändert hat (kein Flackern).</summary>
    private void ApplyUsbDrives(IReadOnlyList<UsbDrive> drives)
    {
        var rows = drives.Select(d => new UsbDriveRow(
            d.Letter, d.Label, d.Model, d.FileSystem,
            d.TotalBytes > 0 ? Formatter.Size(d.TotalBytes) : "–",
            d.TotalBytes > 0 ? Formatter.Size(d.FreeBytes) : "–")).ToList();
        UsbDriveEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_usbDriveRows.SequenceEqual(rows))
        {
            return;
        }
        _usbDriveRows.Clear();
        foreach (var row in rows)
        {
            _usbDriveRows.Add(row);
        }
    }

    // ---- Bluetooth -------------------------------------------------------------------------------

    /// <summary>Eine Zeile der Liste gekoppelter Geräte.</summary>
    private sealed record BluetoothRow(string Name, string State, string Kind, string Address, string Battery = "–");

    /// <summary>Eine Zeile der WLAN-Suche (Signal als Text, z. B. „-53 dBm (86 %)“).</summary>
    private sealed record WifiRow(
        string Ssid, string Signal, int Channel, string Band, string Width, string Standard, string Security, string Load, string Bssid,
        WifiNetwork Source, string Status = "", string Maker = "", string Seen = "");

    /// <summary>Eine Zeile der Bluetooth-Suche.</summary>
    private sealed record BluetoothScanRow(
        string Name, string Signal, string Kind, string Maker, string Class, string State, string Address, BluetoothDevice Source,
        string Battery = "–", string Seen = "");

    /// <summary>Text, wenn ein Gerät keinen Namen sendet.</summary>
    private const string NoName = "(ohne Namen)";

    /// <summary>Zeigt Funkmodul und gekoppelte Geräte; die Liste wird nur bei einer Änderung ersetzt (kein Flackern).</summary>
    private void ApplyBluetooth(BluetoothSnapshot snapshot)
    {
        _bluetoothRadio = snapshot.Radio;
        BluetoothRadioText.Text = snapshot.Radio switch
        {
            "Ein" => "Bluetooth ist eingeschaltet.",
            "Aus" => "Bluetooth ist ausgeschaltet. In Windows unter „Einstellungen → Bluetooth & Geräte“ einschalten.",
            "nicht vorhanden" => "Dieser PC hat kein Bluetooth-Funkmodul.",
            _ => $"Bluetooth: {snapshot.Radio}"
        };
        var rows = snapshot.Devices.Select(d => new BluetoothRow(
            d.Name.Length > 0 ? d.Name : NoName,
            d.Connected ? "Verbunden" : "Getrennt",
            d.Kind,
            d.Address,
            d.BatteryPercent is { } battery ? $"{battery} %" : "–")).ToList();
        BluetoothEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_bluetoothRows.SequenceEqual(rows))
        {
            return;
        }
        _bluetoothRows.Clear();
        foreach (var row in rows)
        {
            _bluetoothRows.Add(row);
        }
    }

    // ---- Scanner ---------------------------------------------------------------------------------

    private const string WifiDetailHint = "Netz in der Liste anklicken, um Einzelheiten zu sehen.";
    private const string BluetoothDetailHint = "Gerät in der Liste anklicken, um Einzelheiten zu sehen.";

    /// <summary>Ergebnis der letzten WLAN-Suche; für die Kanalbelegung in den Einzelheiten.</summary>
    private IReadOnlyList<WifiNetwork> _lastWifi = [];

    /// <summary>Netz, mit dem der PC laut letzter Messung verbunden ist; leer, wenn keines.</summary>
    private string _connectedSsid = "";

    /// <summary>Adresse des Zugangspunkts, mit dem der PC laut letzter Messung verbunden ist; leer, wenn keiner.</summary>
    private string _connectedBssid = "";

    /// <summary>Merkt sich, wie lange und wie oft jeder Zugangspunkt gesehen wurde, samt Signalverlauf.</summary>
    private readonly ScanHistory _wifiHistory = new();

    /// <summary>Zeigt die Einzelheiten des angeklickten WLAN-Zugangspunkts.</summary>
    private void OnWifiSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        WifiDetailText.Text = WifiGrid.SelectedItem is WifiRow row
            ? ScanDetails.Wifi(row.Source, _lastWifi, _connectedSsid, _wifiHistory.Get(row.Bssid), _connectedBssid, OuiTable.Default)
            : WifiDetailHint;
        UpdateWifiCharts();
    }

    /// <summary>Wechsel des angezeigten Bandes in der Kanalbelegung.</summary>
    private void OnWifiBandChanged(object sender, SelectionChangedEventArgs e) => UpdateWifiCharts();

    /// <summary>Zeichnet Kanalbelegung und Signalverlauf neu (nach Suche, Auswahl, Bandwechsel oder Verbindungswechsel).</summary>
    private void UpdateWifiCharts()
    {
        var selected = (WifiGrid.SelectedItem as WifiRow)?.Bssid ?? "";
        var band = WifiBandBox.SelectedItem as string ?? ChannelMap.Bands[0];
        WifiChannelChart.Show(_lastWifi, band, selected, _connectedBssid);

        // Signalverlauf: gewählter und verbundener Zugangspunkt immer, dazu die stärksten (höchstens 6 Linien).
        // Der verbundene Zugangspunkt läuft von Programmstart an mit, auch ohne Suche und ohne Auswahl.
        var wanted = new List<(string Bssid, string Label, string ColorKey)>();
        void Add(string bssid, string label, string colorKey)
        {
            if (bssid.Length > 0 && wanted.All(w => !string.Equals(w.Bssid, bssid, StringComparison.OrdinalIgnoreCase)) && wanted.Count < 6)
            {
                wanted.Add((bssid, label, colorKey));
            }
        }
        static (string, string, string) Describe(WifiNetwork n) =>
            (n.Bssid, (n.Ssid.Length > 0 ? n.Ssid : "(versteckt)") + " " + n.Band, n.Ssid + "|" + n.Band);
        if (_lastWifi.FirstOrDefault(n => n.Bssid == selected) is { } chosen)
        {
            var (b, l, c) = Describe(chosen);
            Add(b, l, c);
        }
        if (_connectedBssid.Length > 0)
        {
            var own = _lastWifi.FirstOrDefault(n => string.Equals(n.Bssid, _connectedBssid, StringComparison.OrdinalIgnoreCase));
            var (b, l, c) = own is null ? (_connectedBssid, _connectedSsid, _connectedSsid + "|") : Describe(own);
            Add(b, "● " + l, c);
        }
        foreach (var n in _lastWifi.OrderByDescending(n => n.SignalDbm))
        {
            var (b, l, c) = Describe(n);
            Add(b, l, c);
        }
        var series = wanted.Select(w => new ChartSeries(
            w.Label, ChannelChart.ColorFor(w.ColorKey), _signalTimeline.Series(w.Bssid),
            string.Equals(w.Bssid, selected, StringComparison.OrdinalIgnoreCase))).ToList();
        WifiSignalChart.SetSeries(series, -100, -20, "dBm",
            "Wartet auf Messwerte – der verbundene Zugangspunkt wird laufend gemessen, andere Netze nach einer Suche.",
            _signalTimeline.StartLabel);
    }

    /// <summary>Signalverlauf in Sekunden, läuft ab Programmstart.</summary>
    private readonly SignalTimeline _signalTimeline = new();

    /// <summary>Nimmt eine Sekunde in den Signalverlauf auf und zeichnet ihn neu, wenn der Reiter sichtbar ist.</summary>
    /// <param name="connected">Die aktuelle WLAN-Verbindung; null, wenn keine besteht.</param>
    private void SampleSignalTimeline(WlanState? connected)
    {
        (string, int)? live = connected is { Bssid.Length: > 0 }
            ? (connected.Bssid, SignalTimeline.DbmFromPercent(connected.SignalPercent))
            : null;
        _signalTimeline.Sample(
            DateTime.Now, _wifiScanTime == default ? null : _wifiScanTime,
            _lastWifi.Select(n => (n.Bssid, n.SignalDbm)), live);
        if (WifiScannerTab.IsSelected)
        {
            UpdateWifiCharts();
        }
    }

    /// <summary>Zeigt die Einzelheiten des angeklickten Bluetooth-Geräts.</summary>
    private void OnBluetoothScanSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        BluetoothDetailText.Text = BluetoothScanGrid.SelectedItem is BluetoothScanRow row
            ? ScanDetails.Bluetooth(row.Source, _bluetoothHistory.Get(Wireless.BluetoothKey(row.Source)), OuiTable.Default)
            : BluetoothDetailHint;
        UpdateBluetoothChart();
    }

    /// <summary>Merkt sich, wie lange und wie oft jedes Bluetooth-Gerät gehört wurde, samt Signalverlauf.</summary>
    private readonly ScanHistory _bluetoothHistory = new();

    /// <summary>Hört dauerhaft passiv die Low-Energy-Geräte in der Umgebung mit; Grundlage des Signalverlaufs ohne Suchknopf.</summary>
    private readonly BluetoothLiveListener _bluetoothLive = new();

    /// <summary>Signalverlauf der Bluetooth-Geräte in Sekunden, läuft ab Programmstart (solange Bluetooth an ist).</summary>
    private readonly SignalTimeline _bluetoothTimeline = new();

    /// <summary>Geräte, die in der letzten Sekunde zu hören waren, für die Auswahl der Linien im Diagramm.</summary>
    private List<(string Address, int Dbm, string Name)> _bluetoothHeard = [];

    /// <summary>Nimmt eine Sekunde in den Bluetooth-Signalverlauf auf und zeichnet ihn neu, wenn der Reiter sichtbar ist.</summary>
    private void SampleBluetoothTimeline()
    {
        _bluetoothLive.EnsureRunning();
        // Ein Gerät gilt 10 Sekunden nach seinem letzten Paket noch als da (manche senden nur alle paar Sekunden).
        _bluetoothHeard = _bluetoothLive.Recent(TimeSpan.FromSeconds(10));
        _bluetoothTimeline.SampleMany(_bluetoothHeard.Select(h => ("Low Energy|" + h.Address, h.Dbm)));
        if (BluetoothScannerTab.IsSelected)
        {
            UpdateBluetoothChart();
        }
    }

    /// <summary>Wechsel der Auswahl über der Grafik „Signalstärke je Gerät“.</summary>
    private void OnBluetoothFilterChanged(object sender, SelectionChangedEventArgs e) => UpdateBluetoothChart();

    /// <summary>Zeichnet die Signalstärke je Gerät und den Signalverlauf des gewählten und der stärksten Geräte (höchstens 6 Linien).</summary>
    private void UpdateBluetoothChart()
    {
        var selected = (BluetoothScanGrid.SelectedItem as BluetoothScanRow)?.Source;
        var selectedKey = selected is null ? "" : Wireless.BluetoothKey(selected);
        var bars = DeviceBars.Select(_lastBluetooth, Math.Max(0, BluetoothFilterBox.SelectedIndex));
        BluetoothDeviceChart.Show(bars, selectedKey,
            _lastBluetooth.Count == 0 ? "Noch nicht gesucht – „Bluetooth-Geräte suchen“ drücken."
            : "Keine Geräte mit Signalangabe für diese Auswahl.");
        var wanted = new List<(string Key, string Label)>();
        void Add(string key, string label)
        {
            if (key.Length > 0 && wanted.All(w => !string.Equals(w.Key, key, StringComparison.OrdinalIgnoreCase)) && wanted.Count < 6)
            {
                wanted.Add((key, label));
            }
        }
        // Namen: erst aus der letzten Suche, dann aus dem Sendepaket, sonst die Adresse.
        string Label(string address, string heardName)
        {
            var known = _lastBluetooth.FirstOrDefault(d => d.Kind == "Low Energy" && d.Address == address)?.Name ?? "";
            return known.Length > 0 ? known : heardName.Length > 0 ? heardName : address;
        }
        if (selected is { Kind: "Low Energy" })
        {
            Add(selectedKey, Label(selected.Address, ""));
        }
        foreach (var h in _bluetoothHeard.OrderByDescending(h => h.Dbm))
        {
            Add("Low Energy|" + h.Address, Label(h.Address, h.Name));
        }
        var series = wanted.Select(w => new ChartSeries(
            w.Label, ChannelChart.ColorFor(w.Key), _bluetoothTimeline.Series(w.Key),
            string.Equals(w.Key, selectedKey, StringComparison.OrdinalIgnoreCase))).ToList();
        BluetoothSignalChart.SetSeries(series, -100, -20, "dBm",
            selected is { Kind: "Klassisch" }
                ? "Klassische Geräte senden keinen laufenden Pegel – nur Low-Energy-Geräte werden laufend gemessen."
                : _bluetoothRadio == "Aus" ? "Bluetooth ist ausgeschaltet." : "Wartet auf Geräte – es werden laufend alle Low-Energy-Geräte in Reichweite mitgehört.",
            _bluetoothTimeline.StartLabel);
    }

    /// <summary>Herstellertext für die Liste: Name aus dem Gerät, sonst Kennung, sonst (bei öffentlicher Adresse) der Funkchip-Hersteller.</summary>
    private static string BluetoothMaker(BluetoothDevice d)
    {
        if (d.Maker.Length > 0)
        {
            return d.Maker;
        }
        if (d.Advert?.CompanyId is { } id)
        {
            return BluetoothNames.CompanyHex(id);
        }
        return (d.Kind == "Klassisch" || d.Advert?.AddressType == "Öffentlich") && OuiTable.Default.Lookup(d.Address) is { Length: > 0 } chip
            ? chip + " (Funkchip)"
            : "–";
    }

    /// <summary>Ergebnis und Zeitpunkt der letzten Bluetooth- und WLAN-Suche, für den CSV-Export.</summary>
    private IReadOnlyList<BluetoothDevice> _lastBluetooth = [];
    private DateTime _wifiScanTime;
    private DateTime _bluetoothScanTime;

    private void OnWifiExportClick(object sender, RoutedEventArgs e) =>
        WifiScanStatus.Text = SaveCsv("wlan-scan", _wifiScanTime, CsvExport.Wifi(_lastWifi, _wifiScanTime, OuiTable.Default));

    private void OnBluetoothExportClick(object sender, RoutedEventArgs e) =>
        BluetoothScanStatus.Text = SaveCsv("bluetooth-scan", _bluetoothScanTime, CsvExport.Bluetooth(_lastBluetooth, _bluetoothScanTime));

    /// <summary>
    /// Fragt per Dialog nach dem Speicherort (Vorschlag: Datenordner des Programms) und schreibt die CSV als UTF-8 mit
    /// Kennzeichen (BOM), damit Excel Umlaute richtig liest.
    /// </summary>
    /// <param name="prefix">Anfang des Dateinamens.</param>
    /// <param name="time">Zeitpunkt der Suche, für den Dateinamen.</param>
    /// <param name="content">Der CSV-Text.</param>
    /// <returns>Meldung für die Statuszeile.</returns>
    private static string SaveCsv(string prefix, DateTime time, string content)
    {
        Directory.CreateDirectory(Storage.DataDir);
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Suchergebnis als CSV speichern",
            Filter = "CSV-Datei (*.csv)|*.csv",
            DefaultExt = ".csv",
            FileName = $"{prefix}_{time:yyyyMMdd_HHmmss}.csv",
            InitialDirectory = Storage.DataDir
        };
        if (dialog.ShowDialog() != true)
        {
            return "Speichern abgebrochen.";
        }
        try
        {
            File.WriteAllText(dialog.FileName, content, new System.Text.UTF8Encoding(true));
            return $"Gespeichert: {dialog.FileName}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "Speichern fehlgeschlagen: " + ex.Message;
        }
    }

    /// <summary>Pause zwischen dem Ende einer Suche und der nächsten bei automatischer Wiederholung.</summary>
    private static readonly TimeSpan AutoScanInterval = TimeSpan.FromSeconds(30);

    /// <summary>Dauer einer Bluetooth-Suche.</summary>
    private static readonly TimeSpan BluetoothScanDuration = TimeSpan.FromSeconds(10);

    /// <summary>Beendet die automatische Wiederholung der WLAN-Suche (null, wenn sie nicht läuft).</summary>
    private CancellationTokenSource? _wifiAuto;

    /// <summary>Beendet die automatische Wiederholung der Bluetooth-Suche (null, wenn sie nicht läuft).</summary>
    private CancellationTokenSource? _bluetoothAuto;

    private void OnWifiScanClick(object sender, RoutedEventArgs e) => _ = RunWifiScanAsync(false);

    private void OnBluetoothScanClick(object sender, RoutedEventArgs e) => _ = RunBluetoothScanAsync(false);

    /// <summary>Haken „Automatisch wiederholen“ der WLAN-Suche umgelegt: Schleife starten oder beenden.</summary>
    private void OnWifiAutoChanged(object sender, RoutedEventArgs e) =>
        ToggleAuto(ref _wifiAuto, WifiAutoScan.IsChecked == true, RunWifiScanAsync);

    /// <summary>Haken „Automatisch wiederholen“ der Bluetooth-Suche umgelegt: Schleife starten oder beenden.</summary>
    private void OnBluetoothAutoChanged(object sender, RoutedEventArgs e) =>
        ToggleAuto(ref _bluetoothAuto, BluetoothAutoScan.IsChecked == true, RunBluetoothScanAsync);

    /// <summary>Startet die Wiederholschleife (erste Suche sofort) oder bricht sie ab.</summary>
    /// <param name="source">Verweis auf die Abbruchquelle der Schleife.</param>
    /// <param name="on">Wahr = einschalten.</param>
    /// <param name="scan">Die Suche; bekommt „automatisch“ = wahr.</param>
    private static void ToggleAuto(ref CancellationTokenSource? source, bool on, Func<bool, Task> scan)
    {
        source?.Cancel();
        source = null;
        if (!on)
        {
            return;
        }
        var cts = source = new CancellationTokenSource();
        _ = AutoLoopAsync(scan, cts.Token);
    }

    /// <summary>Sucht, wartet 30 Sekunden, sucht wieder – bis der Haken entfernt wird oder das Fenster schließt.</summary>
    private static async Task AutoLoopAsync(Func<bool, Task> scan, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await scan(true);
                await Task.Delay(AutoScanInterval, token);
            }
        }
        catch (OperationCanceledException)
        {
            // Haken entfernt oder Fenster geschlossen: Schleife endet.
        }
    }

    /// <summary>Statusanhang bei eingeschalteter Wiederholung: Uhrzeit der nächsten Suche (30 Sekunden nach dem Ende dieser).</summary>
    /// <param name="autoOn">Ob der Haken „Automatisch wiederholen“ gesetzt ist.</param>
    private static string NextText(bool autoOn) =>
        autoOn ? $" Nächste Suche um {DateTime.Now + AutoScanInterval:HH:mm:ss}." : "";

    /// <summary>Sucht WLAN-Netze (dauert etwa 4 Sekunden) und zeigt sie, stärkstes Signal zuerst; die Auswahl bleibt erhalten.</summary>
    /// <param name="automatic">Aus der Wiederholschleife aufgerufen.</param>
    private async Task RunWifiScanAsync(bool automatic)
    {
        if (!WifiScanButton.IsEnabled)
        {
            return;   // läuft schon
        }
        WifiScanButton.IsEnabled = false;
        WifiScanStatus.Text = "Suche läuft ...";
        try
        {
            var networks = await _monitor.ScanWifiAsync(default, automatic);
            var selected = (WifiGrid.SelectedItem as WifiRow)?.Bssid;
            _lastWifi = networks;
            _wifiScanTime = DateTime.Now;
            WifiExportButton.IsEnabled = networks.Count > 0;
            if (networks.Count > 0 || _wifiHistory.Runs > 0)
            {
                // Ein leerer Lauf (WLAN aus) zählt als Lücke in der Messreihe, nicht als „alles weg und wieder neu“.
                _wifiHistory.Record(_wifiScanTime, networks.Select(n => (n.Bssid, (int?)n.SignalDbm)));
            }
            _wifiRows.Clear();
            foreach (var n in networks)
            {
                var seen = _wifiHistory.Get(n.Bssid);
                _wifiRows.Add(new WifiRow(
                    n.Ssid.Length > 0 ? n.Ssid : "(versteckt)",
                    $"{n.SignalDbm} dBm ({n.SignalPercent} %)",
                    n.Channel, n.Band,
                    n.Extra is { ChannelWidthMhz: > 0 } width ? $"{width.ChannelWidthMhz} MHz" : "–",
                    n.Standard, n.Security,
                    n.Extra is { Stations: { } stations } load ? $"{(stations == 1 ? "1 Gerät" : $"{stations} Geräte")}" + (load.UtilizationPercent is { } percent ? $", {percent} %" : "") : "–",
                    n.Bssid, n,
                    string.Equals(n.Bssid, _connectedBssid, StringComparison.OrdinalIgnoreCase) ? "Verbunden"
                        : seen is { IsNew: true } ? "Neu" : "",
                    OuiTable.Default.Lookup(n.Bssid),
                    seen?.Text ?? ""));
            }
            WifiGrid.SelectedItem = _wifiRows.FirstOrDefault(r => r.Bssid == selected);
            UpdateWifiCharts();
            if (WifiGrid.SelectedItem is null)
            {
                WifiDetailText.Text = WifiDetailHint;
            }
            var names = networks.Select(n => n.Ssid).Distinct().Count();
            WifiScanStatus.Text = (networks.Count == 0
                ? "Keine Netze gefunden (kein WLAN-Adapter oder WLAN ausgeschaltet)."
                : $"{networks.Count} Zugangspunkte in {names} Netzen, Stand {DateTime.Now:HH:mm:ss}.") + NextText(WifiAutoScan.IsChecked == true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            WifiScanStatus.Text = "Suche fehlgeschlagen: " + ex.Message + NextText(WifiAutoScan.IsChecked == true);
        }
        finally
        {
            WifiScanButton.IsEnabled = true;
        }
    }

    /// <summary>Sucht 10 Sekunden lang Bluetooth-Geräte in Reichweite und zeigt sie, stärkstes Signal zuerst; die Auswahl bleibt erhalten.</summary>
    /// <param name="automatic">Aus der Wiederholschleife aufgerufen.</param>
    private async Task RunBluetoothScanAsync(bool automatic)
    {
        if (!BluetoothScanButton.IsEnabled)
        {
            return;   // läuft schon
        }
        BluetoothScanButton.IsEnabled = false;
        BluetoothScanStatus.Text = "Suche läuft (10 Sekunden) ...";
        try
        {
            var devices = await _monitor.ScanBluetoothNearbyAsync(BluetoothScanDuration, default, automatic);
            var selected = (BluetoothScanGrid.SelectedItem as BluetoothScanRow)?.Source is { } old ? (old.Address, old.Kind) : default;
            _lastBluetooth = devices;
            _bluetoothScanTime = DateTime.Now;
            BluetoothExportButton.IsEnabled = devices.Count > 0;
            if (devices.Count > 0 || _bluetoothHistory.Runs > 0)
            {
                _bluetoothHistory.Record(_bluetoothScanTime, devices.Select(d => (Wireless.BluetoothKey(d), d.SignalDbm)));
            }
            _bluetoothScanRows.Clear();
            foreach (var d in devices)
            {
                _bluetoothScanRows.Add(new BluetoothScanRow(
                    d.Name.Length > 0 ? d.Name : NoName,
                    d.SignalDbm is < 0 and { } dbm ? $"{dbm} dBm" : "–",
                    d.Kind,
                    BluetoothMaker(d),
                    d.DeviceClass.Length > 0 ? d.DeviceClass.Split(" (")[0] : "–",
                    d.Connected ? "Verbunden" : d.Paired ? "Gekoppelt" : "Nicht gekoppelt",
                    d.Address, d,
                    d.BatteryPercent is { } battery ? $"{battery} %" : "–",
                    _bluetoothHistory.Get(Wireless.BluetoothKey(d))?.Text ?? ""));
            }
            UpdateBluetoothChart();
            BluetoothScanGrid.SelectedItem = selected.Address is null
                ? null
                : _bluetoothScanRows.FirstOrDefault(r => r.Source.Address == selected.Address && r.Source.Kind == selected.Kind);
            if (BluetoothScanGrid.SelectedItem is null)
            {
                BluetoothDetailText.Text = BluetoothDetailHint;
            }
            BluetoothScanStatus.Text = (devices.Count > 0
                ? $"{devices.Count} Geräte gefunden, Stand {DateTime.Now:HH:mm:ss}."
                : _bluetoothRadio == "Aus"
                    ? "Nichts gefunden: Bluetooth ist ausgeschaltet."
                    : "Nichts gefunden. Geräte müssen eingeschaltet und sichtbar sein.") + NextText(BluetoothAutoScan.IsChecked == true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            BluetoothScanStatus.Text = "Suche fehlgeschlagen: " + ex.Message + NextText(BluetoothAutoScan.IsChecked == true);
        }
        finally
        {
            BluetoothScanButton.IsEnabled = true;
        }
    }

    // ---- Ereignisse ------------------------------------------------------------------------------

    /// <summary>Sicht auf die Ereignisliste mit Bereichs- und Textfilter.</summary>
    private System.ComponentModel.ICollectionView _eventView = null!;

    /// <summary>Filter geändert: Liste neu filtern und die Anzahl anzeigen.</summary>
    private void OnEventFilterChanged(object sender, EventArgs e)
    {
        if (_eventView is null)
        {
            return;   // während des Aufbaus des Fensters
        }
        _eventView.Refresh();
        UpdateEventCount();
    }

    /// <summary>Setzt Bereich und Suchtext zurück.</summary>
    private void OnEventFilterResetClick(object sender, RoutedEventArgs e)
    {
        EventSearchBox.Text = "";
        EventSourceBox.SelectedIndex = 0;
    }

    /// <summary>Zeigt „x von y Ereignissen“, wenn ein Filter aktiv ist.</summary>
    private void UpdateEventCount()
    {
        var shown = _eventView.Cast<object>().Count();
        EventCountText.Text = shown == _events.Count ? $"{_events.Count} Ereignisse" : $"{shown} von {_events.Count} Ereignissen";
    }

    /// <summary>Fügt ein Ereignis oben in die Liste ein und begrenzt die Listenlänge.</summary>
    private void AddEvent(MonitorEvent evt)
    {
        // Neue Bereiche (z. B. erstes „WLAN-Scan“) kommen alphabetisch in die Auswahl.
        if (!EventSourceBox.Items.Contains(evt.Source))
        {
            var selected = EventSourceBox.SelectedItem;
            var sources = EventSourceBox.Items.Cast<string>().Skip(1).Append(evt.Source).OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).ToList();
            EventSourceBox.Items.Clear();
            EventSourceBox.Items.Add(EventFilter.AllSources);
            foreach (var s in sources)
            {
                EventSourceBox.Items.Add(s);
            }
            EventSourceBox.SelectedItem = selected;
        }
        _events.Insert(0, evt);
        while (_events.Count > MaxEvents)
        {
            _events.RemoveAt(_events.Count - 1);
        }
        UpdateEventCount();
    }

    /// <summary>
    /// Lädt die Verbindungsereignisse, die Windows selbst mitgeschrieben hat – auch aus der Zeit,
    /// in der dieses Programm nicht lief. So lassen sich frühere WLAN-Ausfälle nachträglich ansehen.
    /// </summary>
    private async void OnLoadWindowsLogClick(object sender, RoutedEventArgs e)
    {
        var entries = await Task.Run(() => WindowsWlanLog.Load(300));
        foreach (var entry in entries.OrderBy(x => x.Time))
        {
            AddEvent(entry);   // Älteste zuerst einfügen, damit die neuesten oben stehen.
        }
    }

    /// <summary>Öffnet die Protokolldatei im Standardprogramm (z. B. Editor).</summary>
    private void OnOpenLogClick(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(Storage.LogFile))
        {
            MessageBox.Show(this, "Es wurde noch nichts protokolliert.", "SystemMonitor");
            return;
        }
        Process.Start(new ProcessStartInfo(Storage.LogFile) { UseShellExecute = true });
    }
}
