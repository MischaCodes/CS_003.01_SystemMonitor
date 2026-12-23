using System.Globalization;
using System.Windows;
using System.Windows.Media;
using SystemMonitor.Domain;

namespace SystemMonitor.Presentation;

/// <summary>
/// Signalstärke je Gerät im Bluetooth-Scanner (Gegenstück zur Kanalbelegung des WLAN-Scanners): Jedes gefundene Gerät ist eine
/// Fläche, so hoch wie sein Signal; das stärkste steht links. Unter der Achse steht der dBm-Wert, über der Fläche der Name.
/// Gekoppelte und verbundene Geräte tragen eine Markierung, das gewählte Gerät ist hervorgehoben.
/// </summary>
public sealed class DeviceChart : FrameworkElement
{
    private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xA6, 0xB0, 0xBF)));
    private static readonly Brush NameBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xF2, 0xF5, 0xF9)));
    private static readonly Pen GridPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(0x38, 0x45, 0x57)), 1));

    private IReadOnlyList<BluetoothDevice> _devices = [];
    private string _selectedKey = "";
    private string _message = "";

    private static Brush Freeze(Brush brush) { brush.Freeze(); return brush; }
    private static Pen FreezePen(Pen pen) { pen.Freeze(); return pen; }

    /// <summary>Zeigt die Geräte.</summary>
    /// <param name="devices">Schon ausgewählte und sortierte Geräte (siehe <see cref="DeviceBars.Select"/>).</param>
    /// <param name="selectedKey">Schlüssel des gewählten Geräts (<see cref="Wireless.BluetoothKey"/>); leer, wenn keines.</param>
    /// <param name="message">Hinweis, wenn nichts zu zeigen ist.</param>
    public void Show(IReadOnlyList<BluetoothDevice> devices, string selectedKey, string message)
    {
        _devices = devices;
        _selectedKey = selectedKey;
        _message = message;
        InvalidateVisual();
    }

    /// <summary>Zeichnet Raster, Flächen und Beschriftungen.</summary>
    protected override void OnRender(DrawingContext dc)
    {
        const double left = 30, right = 8, top = 8, bottom = 20;
        var plot = new Rect(left, top, Math.Max(10, RenderSize.Width - left - right), Math.Max(10, RenderSize.Height - top - bottom));
        double Y(int dbm) => plot.Bottom - plot.Height * DeviceBars.Percent(dbm) / 100.0;

        // Raster mit dBm-Marken (−40, −60, −80) und Grundlinie.
        dc.DrawLine(GridPen, new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));
        foreach (var dbm in new[] { -40, -60, -80 })
        {
            var y = Y(dbm);
            dc.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            var label = Text(dbm.ToString(CultureInfo.InvariantCulture).Replace('-', '\u2212'), 9, TextBrush);
            dc.DrawText(label, new Point(plot.Left - label.Width - 3, y - label.Height / 2));
        }

        if (_devices.Count == 0)
        {
            var none = Text(_message, 12, TextBrush);
            dc.DrawText(none, new Point(plot.Left + 10, plot.Top + plot.Height / 2 - none.Height / 2));
            return;
        }

        var slot = plot.Width / _devices.Count;
        var half = Math.Min(slot * 0.46, 46);
        var taken = new List<Rect>();   // schon beschriftete Bereiche, damit sich Namen nicht überschreiben
        var lastAxisEnd = double.NegativeInfinity;

        // Gewähltes Gerät zuletzt zeichnen (liegt oben), beschriftet wird aber in Reihenfolge der Stärke.
        foreach (var (device, index) in _devices.Select((d, i) => (d, i)).OrderBy(p => Wireless.BluetoothKey(p.d) == _selectedKey))
        {
            var dbm = device.SignalDbm ?? DeviceBars.WeakDbm;
            var cx = plot.Left + slot * (index + 0.5);
            var topY = Y(dbm);
            var key = Wireless.BluetoothKey(device);
            var selected = key == _selectedKey;
            var color = ChannelChart.ColorFor(key);
            var fill = new SolidColorBrush(color) { Opacity = selected ? 0.55 : 0.28 };
            var pen = new Pen(new SolidColorBrush(color), selected ? 2.4 : 1.2);

            // Abgerundete Kuppe mit Fuß auf voller Breite, wie die 2,4-GHz-Flächen der Kanalbelegung.
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                context.BeginFigure(new Point(cx - half - 2, plot.Bottom), true, true);
                context.BezierTo(new Point(cx - half, topY), new Point(cx - half / 2, topY), new Point(cx, topY), true, true);
                context.BezierTo(new Point(cx + half / 2, topY), new Point(cx + half, topY), new Point(cx + half + 2, plot.Bottom), true, true);
            }
            geometry.Freeze();
            dc.DrawGeometry(fill, pen, geometry);

            // dBm-Wert unter der Achse (nicht über den Nachbarn schreiben).
            var value = Text(dbm.ToString(CultureInfo.InvariantCulture).Replace('-', '\u2212'), 10, TextBrush);
            if (cx - value.Width / 2 > lastAxisEnd + 4)
            {
                dc.DrawText(value, new Point(cx - value.Width / 2, plot.Bottom + 3));
                lastAxisEnd = cx + value.Width / 2;
            }
        }

        // Namen über den Flächen, stärkstes Gerät zuerst; das gewählte immer. Überlappende Namen entfallen.
        foreach (var (device, index) in _devices.Select((d, i) => (d, i))
                     .OrderByDescending(p => Wireless.BluetoothKey(p.d) == _selectedKey))
        {
            var cx = plot.Left + slot * (index + 0.5);
            var mark = device.Connected || device.Paired ? "\u25CF " : "";
            var title = mark + (device.Name.Length > 0 ? device.Name : "(ohne Namen)");
            var text = Text(title, 10, NameBrush);
            var tx = Math.Clamp(cx - text.Width / 2, plot.Left, Math.Max(plot.Left, plot.Right - text.Width));
            var ty = Math.Max(plot.Top, Y(device.SignalDbm ?? DeviceBars.WeakDbm) - text.Height - 1);
            var rect = new Rect(tx, ty, text.Width, text.Height);
            var isSelected = Wireless.BluetoothKey(device) == _selectedKey;
            if (!isSelected && taken.Any(r => r.IntersectsWith(rect)))
            {
                continue;
            }
            taken.Add(rect);
            dc.DrawText(text, new Point(tx, ty));
        }
    }

    private FormattedText Text(string text, double size, Brush brush) => new(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush,
        VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
