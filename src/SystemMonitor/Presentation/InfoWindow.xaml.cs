using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SystemMonitor.Presentation;

/// <summary>Infofenster (Knopf „Info“): erklärt die Reiter und Werte. Die Texte stehen in <see cref="InfoTexts"/>.</summary>
public partial class InfoWindow : Window
{
    /// <summary>Erzeugt das Fenster mit allen Abschnitten und der Programmversion.</summary>
    public InfoWindow()
    {
        InitializeComponent();
        foreach (var (heading, text) in InfoTexts.Sections())
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = heading, Foreground = (Brush)FindResource("Fg"), FontSize = 14, FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            stack.Children.Add(new TextBlock
            {
                Text = text, Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
            });
            List.Children.Add(new Border
            {
                Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 7, 10, 8),
                Margin = new Thickness(0, 0, 8, 6), Child = stack
            });
        }
        var version = typeof(InfoWindow).Assembly.GetName().Version;
        VersionText.Text = version is null ? "" : $"Version {version.Major}.{version.Minor}.{version.Build}";
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>Esc schließt das Fenster.</summary>
    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
