using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SystemMonitor.Presentation;

/// <summary>Eine Linie im <see cref="SeriesChart"/>.</summary>
/// <param name="Name">Name für die Legende.</param>
/// <param name="Color">Linienfarbe.</param>
/// <param name="Values">Werte von alt nach neu; null = Lücke (Linie wird unterbrochen).</param>
/// <param name="Emphasis">Wahr für die hervorgehobene (dicke) Linie, etwa das gewählte Netz.</param>
public sealed record ChartSeries(string Name, Color Color, IReadOnlyList<double?> Values, bool Emphasis = false);

/// <summary>
/// Liniendiagramm für beliebig viele Messreihen mit fester Wertachse (z. B. Signal in dBm oder Antwortzeit in ms).
/// Die Reihen werden mit <see cref="SetSeries"/> ersetzt; Zeichnen geschieht direkt in <see cref="OnRender"/>.
/// Die Zeitachse läuft über die Länge der längsten Reihe, der neueste Wert steht rechts.
/// </summary>
public sealed class SeriesChart : FrameworkElement
{
    private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xA6, 0xB0, 0xBF)));
    private static readonly Pen GridPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(0x38, 0x45, 0x57)), 1));

    private IReadOnlyList<ChartSeries> _series = [];
    private double _min, _max = 100;
    private string _unit = "";
    private string _hint = "";
    private string _start = "älter", _end = "jetzt";

    private static Brush Freeze(Brush brush) { brush.Freeze(); return brush; }
    private static Pen FreezePen(Pen pen) { pen.Freeze(); return pen; }

    /// <summary>Ersetzt die Reihen und die Achse.</summary>
    /// <param name="series">Die Linien.</param>
    /// <param name="min">Kleinster Wert der senkrechten Achse.</param>
    /// <param name="max">Größter Wert der senkrechten Achse.</param>
    /// <param name="unit">Einheit hinter den Achsenwerten, z. B. „dBm“.</param>
    /// <param name="hint">Text, wenn nichts zu zeichnen ist (z. B. „Erst nach der zweiten Suche“).</param>
    /// <param name="start">Beschriftung links unten.</param>
    /// <param name="end">Beschriftung rechts unten.</param>
    public void SetSeries(IReadOnlyList<ChartSeries> series, double min, double max, string unit, string hint, string start = "älter", string end = "jetzt")
    {
        _series = series;
        _min = min;
        _max = Math.Max(max, min + 1);
        _unit = unit;
        _hint = hint;
        _start = start;
        _end = end;
        InvalidateVisual();
    }

    /// <summary>Zeichnet Raster, Achsenwerte, Legende und die Linien.</summary>
    protected override void OnRender(DrawingContext dc)
    {
        const double left = 52, right = 8, top = 24, bottom = 18;
        var plot = new Rect(left, top, Math.Max(10, RenderSize.Width - left - right), Math.Max(10, RenderSize.Height - top - bottom));

        for (var i = 0; i <= 4; i++)
        {
            var value = _min + (_max - _min) * i / 4;
            var y = plot.Bottom - plot.Height * i / 4;
            dc.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            var label = Text($"{value.ToString("0", CultureInfo.CurrentCulture)} {_unit}".TrimEnd(), 10);
            dc.DrawText(label, new Point(plot.Left - label.Width - 4, y - label.Height / 2));
        }
        var startLabel = Text(_start, 10);
        dc.DrawText(startLabel, new Point(plot.Left, plot.Bottom + 3));
        var endLabel = Text(_end, 10);
        dc.DrawText(endLabel, new Point(plot.Right - endLabel.Width, plot.Bottom + 3));

        var points = _series.Max(s => (int?)s.Values.Count) ?? 0;
        if (points < 2 || _series.All(s => s.Values.All(v => v is null)))
        {
            var hint = Text(_hint.Length > 0 ? _hint : "Noch keine Messwerte.", 12);
            dc.DrawText(hint, new Point(plot.Left + 10, plot.Top + plot.Height / 2 - hint.Height / 2));
            return;
        }

        // Legende oben; die hervorgehobene Reihe zuerst.
        var x = plot.Left;
        foreach (var s in _series.OrderByDescending(s => s.Emphasis))
        {
            if (x > plot.Right - 60)
            {
                break;
            }
            dc.DrawRoundedRectangle(new SolidColorBrush(s.Color), null, new Rect(x, 8, 10, 10), 2, 2);
            var name = Text(s.Name.Length > 28 ? s.Name[..27] + "…" : s.Name, 11);
            dc.DrawText(name, new Point(x + 14, 6));
            x += 14 + name.Width + 14;
        }

        var step = plot.Width / (points - 1);
        // Erst die dünnen, zuletzt die hervorgehobene Linie, damit sie oben liegt.
        foreach (var s in _series.OrderBy(s => s.Emphasis))
        {
            var pen = new Pen(new SolidColorBrush(s.Color) { Opacity = s.Emphasis ? 1 : 0.75 }, s.Emphasis ? 2.6 : 1.4) { LineJoin = PenLineJoin.Round };
            var offset = points - s.Values.Count;
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                var open = false;
                for (var i = 0; i < s.Values.Count; i++)
                {
                    if (s.Values[i] is not { } v)
                    {
                        open = false;   // Lücke: nächste Linie beginnt neu
                        continue;
                    }
                    var point = new Point(plot.Left + (offset + i) * step,
                        plot.Bottom - plot.Height * Math.Clamp((v - _min) / (_max - _min), 0, 1));
                    if (open)
                    {
                        context.LineTo(point, true, true);
                    }
                    else
                    {
                        context.BeginFigure(point, false, false);
                        open = true;
                    }
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(null, pen, geometry);

            // Einzelne Werte zwischen Lücken sieht man sonst nicht: als Punkt zeichnen.
            for (var i = 0; i < s.Values.Count; i++)
            {
                var alone = s.Values[i] is not null
                    && (i == 0 || s.Values[i - 1] is null) && (i == s.Values.Count - 1 || s.Values[i + 1] is null);
                if (alone)
                {
                    var y = plot.Bottom - plot.Height * Math.Clamp((s.Values[i]!.Value - _min) / (_max - _min), 0, 1);
                    dc.DrawEllipse(pen.Brush, null, new Point(plot.Left + (offset + i) * step, y), 2.5, 2.5);
                }
            }
        }
    }

    private FormattedText Text(string text, double size) => new(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, TextBrush,
        VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
