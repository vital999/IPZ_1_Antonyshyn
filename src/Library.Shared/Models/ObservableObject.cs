using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Library.Shared.Models;

/// <summary>
/// Базовий клас для моделей, до яких «прив'язуються» елементи форми (Data binding).
/// Кожна властивість має get і set; set повідомляє інтерфейс про зміну значення.
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    /// <summary>Записує нове значення в поле і повертає true, якщо воно змінилося.</summary>
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
