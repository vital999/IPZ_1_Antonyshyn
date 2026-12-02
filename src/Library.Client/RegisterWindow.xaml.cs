using System.Windows;
using Library.Client.ViewModels;
using Library.Shared;
using Library.Shared.Protocol;

namespace Library.Client;

/// <summary>Діалог реєстрації: перевірка полів на клієнті, потім команда REGISTER на сервер.</summary>
public partial class RegisterWindow : DialogWindow
{
    public RegisterWindow()
    {
        InitializeComponent();
        DataContext = Model;
    }

    public RegisterViewModel Model { get; } = new();

    public string Password => PasswordInput.Password;

    public void SetPasswords(string password, string repeat)
    {
        PasswordInput.Password = password;
        RepeatInput.Password = repeat;
    }

    public async Task<bool> SubmitAsync()
    {
        var request = new RegisterRequest(Model.Login.Trim(), PasswordInput.Password, Model.FullName.Trim(), Model.Email.Trim());
        Model.Error = Validation.CheckRegistration(request)
            ?? (PasswordInput.Password != RepeatInput.Password ? "Паролі не збігаються" : null);
        if (Model.HasError)
        {
            return false;
        }

        Model.IsBusy = true;
        try
        {
            await App.Api.RegisterAsync(request);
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
