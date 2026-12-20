using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SystemMonitor.Presentation;

/// <summary>
/// Basisklasse für alle Zeilen, die in einer Tabelle angezeigt werden.
/// Sie meldet Änderungen einzelner Eigenschaften an die Oberfläche (INotifyPropertyChanged),
/// damit sich eine Zeile live aktualisiert, ohne dass die ganze Liste neu aufgebaut werden muss.
/// </summary>
public abstract class Observable : INotifyPropertyChanged
{
    /// <summary>Wird ausgelöst, sobald sich der Wert einer Eigenschaft geändert hat.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Setzt ein Feld auf einen neuen Wert und benachrichtigt die Oberfläche – aber nur,
    /// wenn sich der Wert wirklich geändert hat (spart unnötige Neuzeichnungen).
    /// </summary>
    /// <param name="field">Das Feld, das den Wert speichert.</param>
    /// <param name="value">Der neue Wert.</param>
    /// <param name="name">Name der Eigenschaft; der Compiler setzt ihn automatisch ein.</param>
    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
