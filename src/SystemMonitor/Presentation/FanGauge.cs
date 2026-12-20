using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SystemMonitor.Presentation;

/// <summary>
/// Rundes Anzeigeinstrument (Tacho) für die Lüfterdrehzahl in Prozent: ein Bogen von 270°, der sich je nach Wert füllt,
/// mit der Prozentzahl in der Mitte und einer kleinen Zeile darunter (z. B. „1533 U/min“). Die Farbe wechselt von
/// Türkis (ruhig) über Orange nach Rot (volle Drehzahl). Gezeichnet wird direkt in <see cref="OnRender"/>; die Klasse hat
/// keine Logik außer der Darstellung, die Werte kommen über die Eigenschaften.
/// </summary>
public sealed class FanGauge : FrameworkElement
{
    /// <summary>Füllstand 0 bis 100; null = unbekannt (leerer Bogen, Strich in der Mitte).</summary>
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(
        nameof(Percent), typeof(double?), typeof(FanGauge),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Zeile unter der Prozentzahl, z. B. die Drehzahl in U/min.</summary>
    public static readonly DependencyProperty SubTextProperty = DependencyProperty.Register(
        nameof(SubText), typeof(string), typeof(FanGauge),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Füllstand in Prozent (0 bis 100) oder null.</summary>
    public double? Percent
    {
        get => (double?)GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    /// <summary>Kleine Zeile unter der Prozentzahl.</summary>
    public string SubText
    {
        get => (string)GetValue(SubTextProperty);
        set => SetValue(SubTextProperty, value);
    }

    // Bogen: beginnt unten links (135°) und läuft im Uhrzeigersinn 270° bis unten rechts (45°).
    private const double StartAngle = 135;
    private const double SweepAngle = 270;
    private const double Thickness = 12;

    private static readonly Brush TrackBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x3A, 0x47, 0x59)));
    private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xF2, 0xF5, 0xF9)));
    private static readonly Brush MutedBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xA6, 0xB0, 0xBF)));

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    /// <summary>Farbe des Bogens: unter 50 % Türkis, bis 80 % zu Orange überblendet, darüber zu Rot.</summary>
    /// <param name="percent">Füllstand 0 bis 100.</param>
    public static Color ColorFor(double percent)
    {
        var teal = Color.FromRgb(0x35, 0xC2, 0xB5);
        var orange = Color.FromRgb(0xFF, 0x9F, 0x43);
        var red = Color.FromRgb(0xFF, 0x6B, 0x6B);
        return percent switch
        {
            <= 50 => teal,
            <= 80 => Blend(teal, orange, (percent - 50) / 30),
            _ => Blend(orange, red, Math.Min(1, (percent - 80) / 20))
        };
    }

    private static Color Blend(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    /// <summary>Punkt auf dem Kreis; Winkel in Grad, 0° = rechts, im Uhrzeigersinn wachsend (Bildschirmkoordinaten).</summary>
    private static Point OnCircle(Point center, double radius, double degrees)
    {
        var rad = degrees * Math.PI / 180;
        return new Point(center.X + radius * Math.Cos(rad), center.Y + radius * Math.Sin(rad));
    }

    /// <summary>Bogen von <paramref name="from"/> mit der Länge <paramref name="sweep"/> Grad als Linienzug.</summary>
    private static Geometry Arc(Point center, double radius, double from, double sweep)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(OnCircle(center, radius, from), false, false);
            context.ArcTo(OnCircle(center, radius, from + sweep), new Size(radius, radius), 0, sweep > 180,
                SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    /// <summary>Zeichnet Bogenbahn, gefüllten Bogen, Prozentzahl und Unterzeile.</summary>
    protected override void OnRender(DrawingContext dc)
    {
        var size = RenderSize;
        if (size.Width < 40 || size.Height < 40)
        {
            return;
        }
        var center = new Point(size.Width / 2, size.Height / 2 + 4);
        var radius = Math.Min(size.Width, size.Height) / 2 - Thickness;

        // Bahn (immer voll sichtbar) und gefüllter Teil.
        var track = new Pen(TrackBrush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawGeometry(null, track, Arc(center, radius, StartAngle, SweepAngle));

        var value = Percent is { } p ? Math.Clamp(p, 0, 100) : (double?)null;
        if (value is > 0)
        {
            var fill = new Pen(new SolidColorBrush(ColorFor(value.Value)), Thickness)
            {
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round
            };
            dc.DrawGeometry(null, fill, Arc(center, radius, StartAngle, SweepAngle * value.Value / 100));
        }

        // Text in der Mitte.
        var big = Text(value is { } v ? $"{v:0} %" : "–", 26, FontWeights.SemiBold, TextBrush);
        dc.DrawText(big, new Point(center.X - big.Width / 2, center.Y - big.Height / 2 - 6));
        if (!string.IsNullOrEmpty(SubText))
        {
            var small = Text(SubText, 12, FontWeights.Normal, MutedBrush);
            dc.DrawText(small, new Point(center.X - small.Width / 2, center.Y + big.Height / 2 - 6));
        }
    }

    private FormattedText Text(string text, double size, FontWeight weight, Brush brush) => new(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
        size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
