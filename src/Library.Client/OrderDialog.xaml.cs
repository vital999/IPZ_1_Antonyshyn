using System.Windows;
using Library.Client.ViewModels;
using Library.Shared;
using Library.Shared.Models;
using Library.Shared.Protocol;

namespace Library.Client;

/// <summary>Діалог замовлення: вибір дати отримання і команда ORDER.</summary>
public partial class OrderDialog : DialogWindow
{
    public OrderDialog(Book book)
    {
        InitializeComponent();
        Model = new OrderViewModel(book);
        DataContext = Model;
    }

    public OrderViewModel Model { get; }

    public Order? CreatedOrder { get; private set; }

    public async Task<bool> SubmitAsync()
    {
        Model.Error = Model.PickupDate is { } date
            ? Validation.CheckPickupDate(date, DateTime.Today)
            : "Оберіть дату отримання";
        if (Model.HasError)
        {
            return false;
        }

        Model.IsBusy = true;
        try
        {
            CreatedOrder = await App.Api.OrderAsync(Model.Book.Id, Model.PickupDate!.Value);
            Finish(true);
            return true;
        }
        catch (LibraryException ex)
        {
            Model.Error = ex.Message;
            return false;
        }
        finally
        {
            Model.IsBusy = false;
        }
    }

    private async void Submit_Click(object sender, RoutedEventArgs e) => await SubmitAsync();
}
