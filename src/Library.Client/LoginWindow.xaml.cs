using System.Globalization;
using System.Windows;
using Library.Client.ViewModels;
using Library.Shared;
using Library.Shared.Protocol;

namespace Library.Client;

/// <summary>Вікно входу: логін, пароль, адреса сервера; переходи до реєстрації або гостьового перегляду.</summary>
public partial class LoginWindow : DialogWindow
{
    public LoginWindow()
    {
        InitializeComponent();
        DataContext = Model;
        Loaded += (_, _) => LoginBox.Focus();
    }

    public LoginViewModel Model { get; } = new();

    /// <summary>PasswordBox не підтримує прив'язку, тому пароль читається напряму.</summary>
    public string Password
    {
        get => PasswordInput.Password;
        set => PasswordInput.Password = value;
    }

    public async Task<bool> TryLoginAsync()
    {
        Model.Error = Validation.CheckLogin(Model.Login) ?? (string.IsNullOrEmpty(Password) ? "Введіть пароль" : null);
        if (Model.HasError)
        {
            return false;
        }

        Model.IsBusy = true;
        try
        {
            ApplyServerSettings();
            await App.Api.LoginAsync(Model.Login.Trim(), Password);
            Finish(true);
            return true;
        }
        catch (LibraryException ex)
        {
            Model.Error = ex.Message;
            Password = "";
            return false;
        }
        finally
        {
            Model.IsBusy = false;
        }
    }

    private void ApplyServerSettings()
    {
        if (string.IsNullOrWhiteSpace(Model.Host))
        {
            throw new LibraryException("Вкажіть адресу сервера");
        }

        if (!int.TryParse(Model.Port, NumberStyles.None, CultureInfo.InvariantCulture, out int port) || port is < 1 or > 65535)
        {
            throw new LibraryException("Порт має бути числом від 1 до 65535");
        }

        if (Model.Host.Trim() != App.ServerHost || port != App.ServerPort)
        {
            App.Configure(Model.Host.Trim(), port);
        }
    }

    private async void Login_Click(object sender, RoutedEventArgs e) => await TryLoginAsync();

    private async void Register_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ApplyServerSettings();
        }
        catch (LibraryException ex)
        {
            Model.Error = ex.Message;
            return;
        }

        var dialog = new RegisterWindow { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            Model.Login = dialog.Model.Login.Trim();
            Password = dialog.Password;
            await TryLoginAsync();
        }
    }

    private async void Guest_Click(object sender, RoutedEventArgs e)
    {
        Model.IsBusy = true;
        try
        {
            ApplyServerSettings();
            await App.Api.PingAsync();
            Finish(true);
        }
        catch (LibraryException ex)
        {
            Model.Error = ex.Message;
        }
        finally
        {
            Model.IsBusy = false;
        }
    }
}
