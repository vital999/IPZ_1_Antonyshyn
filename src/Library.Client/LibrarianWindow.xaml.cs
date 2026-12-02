using System.Windows;
using Library.Client.ViewModels;
using Library.Shared.Protocol;

namespace Library.Client;

/// <summary>Панель бібліотекаря: усі замовлення, видача книги і прийом повернення.</summary>
public partial class LibrarianWindow : Window
{
    private Task? _loading;

    public LibrarianWindow()
    {
        InitializeComponent();
        DataContext = Model;
        Loaded += (_, _) => _ = LoadAsync();
    }

    public LibrarianViewModel Model { get; } = new();

    public Task LoadAsync() => _loading ??= RefreshAsync();

    public async Task RefreshAsync(int? selectId = null)
    {
        try
        {
            var orders = await App.Api.AllOrdersAsync();
            var stats = await App.Api.StatsAsync();
            Model.SetOrders(orders, selectId);
            Model.StatsText = $"Фонд: {stats.Books} книг, {stats.Copies} примірників, вільних {stats.Available}; " +
                              $"читачів: {stats.Readers}; активних замовлень: {stats.ActiveOrders}";
            Model.StatusText = $"Показано замовлень: {Model.Orders.Count} з {orders.Count}";
        }
        catch (LibraryException ex)
        {
            Model.StatusText = ex.Message;
            App.ShowError(this, ex.Message);
        }
    }

    public Task<bool> IssueAsync(int orderId) =>
        ChangeAsync(orderId, () => App.Api.IssueAsync(orderId), $"Книгу за замовленням №{orderId} видано читачу");

    public Task<bool> ReturnAsync(int orderId) =>
        ChangeAsync(orderId, () => App.Api.ReturnAsync(orderId), $"Повернення за замовленням №{orderId} прийнято");

    private async Task<bool> ChangeAsync(int orderId, Func<Task> action, string done)
    {
        try
        {
            await action();
            await RefreshAsync(orderId);
            Model.StatusText = done;
            return true;
        }
        catch (LibraryException ex)
        {
            Model.StatusText = ex.Message;
            App.ShowError(this, ex.Message);
            return false;
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async void Issue_Click(object sender, RoutedEventArgs e)
    {
        if (Model.SelectedOrder is { } order)
        {
            await IssueAsync(order.Id);
        }
    }

    private async void Return_Click(object sender, RoutedEventArgs e)
    {
        if (Model.SelectedOrder is { } order)
        {
            await ReturnAsync(order.Id);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
