using System.Windows;
using Library.Client.ViewModels;
using Library.Shared.Models;
using Library.Shared.Protocol;

namespace Library.Client;

/// <summary>Список замовлень поточного читача зі скасуванням невиданих.</summary>
public partial class MyOrdersWindow : Window
{
    private Task? _loading;

    public MyOrdersWindow()
    {
        InitializeComponent();
        DataContext = Model;
        Loaded += (_, _) => _ = LoadAsync();
    }

    public MyOrdersViewModel Model { get; } = new();

    public Task LoadAsync() => _loading ??= RefreshAsync();

    public async Task RefreshAsync(int? selectId = null)
    {
        try
        {
            int? keep = selectId ?? Model.SelectedOrder?.Id;
            var orders = await App.Api.MyOrdersAsync();
            Model.Orders.Clear();
            foreach (var order in orders)
            {
                Model.Orders.Add(order);
            }

            Model.SelectedOrder = Model.Orders.FirstOrDefault(o => o.Id == keep);
            int active = orders.Count(o => o.CanCancel || o.Status == OrderStatus.Issued);
            Model.StatusText = $"Усього замовлень: {orders.Count}, активних: {active}";
        }
        catch (LibraryException ex)
        {
            Model.StatusText = ex.Message;
            App.ShowError(this, ex.Message);
        }
    }

    public async Task<bool> CancelSelectedAsync()
    {
        if (Model.SelectedOrder is not { CanCancel: true } order)
        {
            return false;
        }

        if (!App.Confirm(this, $"Скасувати замовлення №{order.Id} на «{order.BookTitle}»?"))
        {
            return false;
        }

        try
        {
            await App.Api.CancelOrderAsync(order.Id);
            await RefreshAsync(order.Id);
            Model.StatusText = $"Замовлення №{order.Id} скасовано, примірник повернуто у вільні";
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

    private async void Cancel_Click(object sender, RoutedEventArgs e) => await CancelSelectedAsync();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
