using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SystemMonitor.Presentation;

/// <summary>
/// Misst, wie breit ein Text in einer Tabelle wird. Damit lassen sich Spalten fest auf die größte
/// vorkommende Länge einstellen, sodass sich die Breite beim Aktualisieren der Werte nicht mehr ändert.
/// </summary>
public sealed class ColumnSizer
{
    /// <summary>Zusätzlicher Platz je Spalte: Zellenrand links und rechts sowie der Sortierpfeil der Kopfzeile.</summary>
    public const double Padding = 28;

    private readonly Typeface _typeface;
    private readonly double _fontSize;
    private readonly double _pixelsPerDip;

    /// <summary>Gemessene Texte; ein Text wird nur einmal gemessen.</summary>
    private readonly Dictionary<string, double> _cache = new();

    /// <summary>Erstellt einen Messer für die Schrift der übergebenen Tabelle.</summary>
    /// <param name="font">Element, dessen Schrift (Art, Größe) für die Messung gilt, z. B. die Tabelle.</param>
    /// <param name="pixelsPerDip">Bildpunkte pro Geräteunabhängiger Einheit des Bildschirms (Skalierung).</param>
    public ColumnSizer(System.Windows.Controls.Control font, double pixelsPerDip)
    {
        _typeface = new Typeface(font.FontFamily, font.FontStyle, font.FontWeight, font.FontStretch);
        _fontSize = font.FontSize;
        _pixelsPerDip = pixelsPerDip;
    }

    /// <summary>Breite eines Textes in Bildschirmpunkten, ohne Zusatzplatz.</summary>
    public double TextWidth(string text)
    {
        if (!_cache.TryGetValue(text, out var width))
        {
            width = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                _typeface, _fontSize, Brushes.Black, _pixelsPerDip).WidthIncludingTrailingWhitespace;
            _cache[text] = width;
        }
        return width;
    }

    /// <summary>Spaltenbreite für den breitesten der Texte, inklusive <see cref="Padding"/>.</summary>
    public double ColumnWidth(IEnumerable<string> texts) => texts.Select(TextWidth).DefaultIfEmpty(0).Max() + Padding;
}
