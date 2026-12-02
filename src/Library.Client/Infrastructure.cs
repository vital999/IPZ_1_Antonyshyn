using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Library.Shared.Models;

namespace Library.Client;

/// <summary>
/// Вікно-діалог, яке можна показати модально (ShowDialog) або звичайно (Show — у режимі знімання).
/// Finish закриває модальний діалог із результатом.
/// </summary>
public class DialogWindow : Window
{
    public bool IsModal { get; private set; }

    public bool Succeeded { get; private set; }

    public new bool? ShowDialog()
    {
        IsModal = true;
        return base.ShowDialog();
    }

    protected void Finish(bool result)
    {
        Succeeded = result;
        if (IsModal)
        {
            DialogResult = result;
        }
    }
}

/// <summary>Статус замовлення → текст українською.</summary>
public sealed class OrderStatusTextConverter : IValueConverter
{
    public static string ToText(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "Очікує видачі",
        OrderStatus.Issued => "Видано",
        OrderStatus.Returned => "Повернено",
        OrderStatus.Cancelled => "Скасовано",
        _ => status.ToString(),
    };

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is OrderStatus status ? ToText(status) : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Статус замовлення → колір тексту.</summary>
public sealed class OrderStatusBrushConverter : IValueConverter
{
    private static readonly Brush Pending = new SolidColorBrush(Color.FromRgb(0xB7, 0x79, 0x1F));
    private static readonly Brush Issued = new SolidColorBrush(Color.FromRgb(0x2E, 0x5E, 0x8C));
    private static readonly Brush Returned = new SolidColorBrush(Color.FromRgb(0x2F, 0x7D, 0x4F));
    private static readonly Brush Cancelled = new SolidColorBrush(Color.FromRgb(0x8A, 0x96, 0xA3));

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        OrderStatus.Pending => Pending,
        OrderStatus.Issued => Issued,
        OrderStatus.Returned => Returned,
        _ => Cancelled,
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
