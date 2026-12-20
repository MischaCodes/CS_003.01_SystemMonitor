using System.Globalization;
using System.Windows;
using System.Windows.Media;
using SystemMonitor.Domain;

namespace SystemMonitor.Presentation;

/// <summary>
/// Kanalübersicht eines WLAN-Bandes: Jeder Zugangspunkt ist eine Fläche über der Frequenz – so breit wie sein Kanal,
/// so hoch wie sein Signal. Wo sich Flächen überdecken, stören sich die Netze gegenseitig; freie Stellen sind gute Kanäle.
/// Der gewählte Zugangspunkt ist hervorgehoben, der verbundene mit einer Markierung.
/// </summary>
public sealed class ChannelChart : FrameworkElement
{
    private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xA6, 0xB0, 0xBF)));
    private static readonly Pen GridPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(0x38, 0x45, 0x57)), 1));

    private IReadOnlyList<WifiNetwork> _networks = [];
    private ChannelAxis _axis = ChannelMap.Axis("2,4 GHz", []);
    private string _selectedBssid = "";
    private string _connectedBssid = "";

    private static Brush Freeze(Brush brush) { brush.Freeze(); return brush; }
    private static Pen FreezePen(Pen pen) { pen.Freeze(); return pen; }

    /// <summary>Stabile Farbe je Netzname, damit die Zugangspunkte eines Netzes (2,4 und 5 GHz) gleich aussehen.</summary>
    /// <param name="ssid">Netzname.</param>
    public static Color ColorFor(string ssid)
    {
        var hash = 17;
        foreach (var c in ssid)
        {
            hash = unchecked(hash * 31 + c);
        }
        var hue = (uint)hash % 360;
        return FromHsv(hue, 0.55, 0.95);
    }

    private static Color FromHsv(double h, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = v - c;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }

    /// <summary>Zeigt ein Band.</summary>
    /// <param name="networks">Alle gefundenen Zugangspunkte.</param>
    /// <param name="band">Anzuzeigendes Band.</param>
    /// <param name="selectedBssid">Gewählter Zugangspunkt (leer, wenn keiner).</param>
    /// <param name="connectedBssid">Zugangspunkt, mit dem der PC verbunden ist (leer, wenn keiner).</param>
    public void Show(IReadOnlyList<WifiNetwork> networks, string band, string selectedBssid, string connectedBssid)
    {
        _networks = networks.Where(n => n.Band == band && n.FrequencyMhz > 0).ToList();
        _axis = ChannelMap.Axis(band, networks);
        _selectedBssid = selectedBssid;
        _connectedBssid = connectedBssid;
        InvalidateVisual();
    }

    /// <summary>Zeichnet Achse, Zugangspunkte und Beschriftungen.</summary>
    protected override void OnRender(DrawingContext dc)
    {
        const double left = 8, right = 8, top = 8, bottom = 20;
        var plot = new Rect(left, top, Math.Max(10, RenderSize.Width - left - right), Math.Max(10, RenderSize.Height - top - bottom));
        double X(double mhz) => plot.Left + plot.Width * (mhz - _axis.FromMhz) / (_axis.ToMhz - _axis.FromMhz);
        double Y(int percent) => plot.Bottom - plot.Height * Math.Clamp(percent, 0, 100) / 100;

        dc.DrawLine(GridPen, new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));
        var lastLabelEnd = double.NegativeInfinity;
        foreach (var (channel, mhz) in _axis.Ticks)
        {
            var x = X(mhz);
            dc.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            var label = Text(channel.ToString(CultureInfo.InvariantCulture), 10, TextBrush);
            if (x - label.Width / 2 > lastLabelEnd + 4)   // Beschriftungen nicht übereinanderschreiben
            {
                dc.DrawText(label, new Point(x - label.Width / 2, plot.Bottom + 3));
                lastLabelEnd = x + label.Width / 2;
            }
        }

        if (_networks.Count == 0)
        {
            var none = Text($"Keine Netze im {_axis.Band}-Band gefunden.", 12, TextBrush);
            dc.DrawText(none, new Point(plot.Left + 10, plot.Top + plot.Height / 2 - none.Height / 2));
            return;
        }

        // Stärkere Netze zuerst zeichnen, damit schwächere nicht verdeckt werden; das gewählte zuletzt.
        foreach (var n in _networks.OrderBy(n => n.Bssid == _selectedBssid).ThenBy(n => n.SignalPercent))
        {
            var half = ChannelMap.WidthMhz(n) / 2.0;
            var color = ColorFor(n.Ssid + "|" + n.Band);
            var selected = n.Bssid == _selectedBssid;
            var fill = new SolidColorBrush(color) { Opacity = selected ? 0.55 : 0.28 };
            var pen = new Pen(new SolidColorBrush(color), selected ? 2.4 : 1.2);
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                var baseY = plot.Bottom;
                var topY = Y(n.SignalPercent);
                if (_axis.Band == "2,4 GHz")
                {
                    // 2,4 GHz überlappt: abgerundete Kuppe mit Fuß auf voller Breite.
                    context.BeginFigure(new Point(X(n.FrequencyMhz - half - 2), baseY), true, true);
                    context.BezierTo(new Point(X(n.FrequencyMhz - half), topY), new Point(X(n.FrequencyMhz - half / 2), topY),
                        new Point(X(n.FrequencyMhz), topY), true, true);
                    context.BezierTo(new Point(X(n.FrequencyMhz + half / 2), topY), new Point(X(n.FrequencyMhz + half), topY),
                        new Point(X(n.FrequencyMhz + half + 2), baseY), true, true);
                }
                else
                {
                    // 5/6 GHz: Kanäle überlappen kaum, deshalb eine Fläche mit steilen Flanken.
                    context.BeginFigure(new Point(X(n.FrequencyMhz - half), baseY), true, true);
                    context.LineTo(new Point(X(n.FrequencyMhz - half + 2), topY), true, true);
                    context.LineTo(new Point(X(n.FrequencyMhz + half - 2), topY), true, true);
                    context.LineTo(new Point(X(n.FrequencyMhz + half), baseY), true, true);
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(fill, pen, geometry);

            // Name über der Fläche; beim verbundenen Zugangspunkt mit Markierung.
            var connected = _connectedBssid.Length > 0 && string.Equals(n.Bssid, _connectedBssid, StringComparison.OrdinalIgnoreCase);
            var title = (connected ? "● " : "") + (n.Ssid.Length > 0 ? n.Ssid : "(versteckt)");
            var text = Text(title, 10, new SolidColorBrush(Color.FromRgb(0xF2, 0xF5, 0xF9)));
            var tx = Math.Clamp(X(n.FrequencyMhz) - text.Width / 2, plot.Left, Math.Max(plot.Left, plot.Right - text.Width));
            dc.DrawText(text, new Point(tx, Math.Max(plot.Top, Y(n.SignalPercent) - text.Height - 1)));
        }
    }

    private FormattedText Text(string text, double size, Brush brush) => new(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush,
        VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
