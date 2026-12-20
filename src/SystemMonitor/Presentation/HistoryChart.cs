using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SystemMonitor.Presentation;

/// <summary>
/// Kleines Liniendiagramm der letzten Minuten: Prozessor- und Grafiktemperatur sowie die beiden Lüfterdrehzahlen in
/// Prozent in einem gemeinsamen Raster von 0 bis 100 (°C bzw. %). Neue Messwerte kommen im Sekundentakt über
/// <see cref="AddSample"/>; es werden die letzten <see cref="Capacity"/> Werte gezeigt. Fehlende Werte (null) unterbrechen die Linie.
/// </summary>
public sealed class HistoryChart : FrameworkElement
{
    /// <summary>Anzahl der angezeigten Messpunkte (bei einem Wert pro Sekunde: drei Minuten).</summary>
    public const int Capacity = 180;

    /// <summary>Eine Messreihe: Name, Farbe und die letzten Werte.</summary>
    private sealed class Series
    {
        public Series(string name, Color color)
        {
            Name = name;
            Brush = new SolidColorBrush(color);
            Brush.Freeze();
            Pen = new Pen(Brush, 2) { LineJoin = PenLineJoin.Round };
            Pen.Freeze();
        }

        public string Name { get; }
        public Brush Brush { get; }
        public Pen Pen { get; }
        public List<double?> Values { get; } = new();
    }

    private readonly Series[] _series =
    {
        new("Prozessor °C", Color.FromRgb(0xFF, 0x9F, 0x43)),
        new("Grafik °C", Color.FromRgb(0xFF, 0x6B, 0x6B)),
        new("CPU-Lüfter %", Color.FromRgb(0x35, 0xC2, 0xB5)),
        new("GPU-Lüfter %", Color.FromRgb(0x9B, 0x7B, 0xFF)),
    };

    private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xA6, 0xB0, 0xBF)));
    private static readonly Pen GridPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(0x38, 0x45, 0x57)), 1));

    private static Brush Freeze(Brush brush) { brush.Freeze(); return brush; }
    private static Pen FreezePen(Pen pen) { pen.Freeze(); return pen; }

    /// <summary>Hängt einen Messpunkt an; ältere als <see cref="Capacity"/> Punkte fallen weg. Nur im Oberflächen-Thread aufrufen.</summary>
    /// <param name="cpuTemp">Prozessortemperatur in °C oder null.</param>
    /// <param name="gpuTemp">Grafiktemperatur in °C oder null.</param>
    /// <param name="cpuFanPercent">Prozessorlüfter in Prozent oder null.</param>
    /// <param name="gpuFanPercent">Grafiklüfter in Prozent oder null.</param>
    public void AddSample(double? cpuTemp, double? gpuTemp, double? cpuFanPercent, double? gpuFanPercent)
    {
        var values = new[] { cpuTemp, gpuTemp, cpuFanPercent, gpuFanPercent };
        for (var i = 0; i < _series.Length; i++)
        {
            _series[i].Values.Add(values[i]);
            if (_series[i].Values.Count > Capacity)
            {
                _series[i].Values.RemoveAt(0);
            }
        }
        InvalidateVisual();
    }

    /// <summary>Zeichnet Raster, Beschriftung, Legende und die vier Linien.</summary>
    protected override void OnRender(DrawingContext dc)
    {
        const double left = 34, right = 8, top = 26, bottom = 18;
        var plot = new Rect(left, top, Math.Max(10, RenderSize.Width - left - right), Math.Max(10, RenderSize.Height - top - bottom));

        // Waagerechtes Raster mit Beschriftung 0, 25, 50, 75, 100.
        foreach (var level in new[] { 0, 25, 50, 75, 100 })
        {
            var y = plot.Bottom - plot.Height * level / 100;
            dc.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            var label = Text(level.ToString(CultureInfo.CurrentCulture), 10);
            dc.DrawText(label, new Point(plot.Left - label.Width - 4, y - label.Height / 2));
        }
        var now = Text("jetzt", 10);
        dc.DrawText(now, new Point(plot.Right - now.Width, plot.Bottom + 3));
        var ago = Text("vor 3 min", 10);
        dc.DrawText(ago, new Point(plot.Left, plot.Bottom + 3));

        // Legende oben.
        var x = plot.Left;
        foreach (var s in _series)
        {
            dc.DrawRoundedRectangle(s.Brush, null, new Rect(x, 8, 10, 10), 2, 2);
            var name = Text(s.Name, 11);
            dc.DrawText(name, new Point(x + 14, 6));
            x += 14 + name.Width + 16;
        }

        // Linien: Der neueste Wert steht rechts; Lücken (null) unterbrechen die Linie.
        foreach (var s in _series)
        {
            var step = plot.Width / (Capacity - 1);
            var offset = Capacity - s.Values.Count;
            StreamGeometry? geometry = null;
            StreamGeometryContext? context = null;
            for (var i = 0; i < s.Values.Count; i++)
            {
                if (s.Values[i] is not { } v)
                {
                    continue;   // Lücke: die Linie beginnt beim nächsten vorhandenen Wert neu.
                }
                var point = new Point(plot.Left + (offset + i) * step, plot.Bottom - plot.Height * Math.Clamp(v, 0, 100) / 100);
                if (geometry is null)
                {
                    geometry = new StreamGeometry();
                    context = geometry.Open();
                }
                context!.BeginFigure(point, false, false);
                // Folgepunkte als Linie anhängen, solange keine Lücke kommt.
                var j = i + 1;
                var points = new List<Point>();
                while (j < s.Values.Count && s.Values[j] is { } next)
                {
                    points.Add(new Point(plot.Left + (offset + j) * step, plot.Bottom - plot.Height * Math.Clamp(next, 0, 100) / 100));
                    j++;
                }
                if (points.Count > 0)
                {
                    context.PolyLineTo(points, true, true);
                }
                i = j - 1;
            }
            if (geometry is not null)
            {
                context!.Close();
                geometry.Freeze();
                dc.DrawGeometry(null, s.Pen, geometry);
            }
        }
    }

    private FormattedText Text(string text, double size) => new(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, TextBrush,
        VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
