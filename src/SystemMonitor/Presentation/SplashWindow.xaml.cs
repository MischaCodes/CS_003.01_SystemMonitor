using System.Windows;

namespace SystemMonitor.Presentation;

/// <summary>
/// Kleines Startfenster mit dem Hinweis, dass das System die Daten einliest. Es enthält keine Logik; Öffnen und Schließen
/// steuert <see cref="App"/>.
/// </summary>
public partial class SplashWindow : Window
{
    /// <summary>Erzeugt das Fenster (noch nicht angezeigt).</summary>
    public SplashWindow() => InitializeComponent();
}
