using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using Library.Shared.Client;

namespace Library.Client;

/// <summary>Точка входу клієнта: параметри запуску, спільне з'єднання з сервером, послідовність вікон.</summary>
public partial class App : Application
{
    public static LibraryApi Api { get; private set; } = new();

    public static string ServerHost { get; private set; } = "127.0.0.1";

    public static int ServerPort { get; private set; } = 5050;

    /// <summary>Режим автоматичного знімання вікон для звіту (без діалогів MessageBox).</summary>
    public static bool IsSnapshot { get; private set; }

    public static void Configure(string host, int port)
    {
        var old = Api;
        ServerHost = host;
        ServerPort = port;
        Api = new LibraryApi(host, port);
        _ = old.DisposeAsync();
    }

    public static void ShowError(Window? owner, string message)
    {
        if (IsSnapshot)
        {
            return;
        }

        if (owner is null)
        {
            MessageBox.Show(message, "Бібліотека", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        else
        {
            MessageBox.Show(owner, message, "Бібліотека", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public static bool Confirm(Window owner, string message) =>
        IsSnapshot || MessageBox.Show(owner, message, "Підтвердження", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    /// <summary>Показує вікно входу; після успішного входу відкриває головне вікно.</summary>
    public void ShowLogin()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var login = new LoginWindow();
        if (login.ShowDialog() == true)
        {
            var main = new MainWindow();
            MainWindow = main;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            main.Show();
        }
        else
        {
            Shutdown();
        }
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("uk-UA");
        Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo("uk-UA");
        DispatcherUnhandledException += OnUnhandledException;

        string? snapshotDirectory = null;
        try
        {
            for (int i = 0; i < e.Args.Length; i++)
            {
                switch (e.Args[i])
                {
                    case "--server":
                        string[] parts = e.Args[++i].Split(':');
                        Configure(parts[0], parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 5050);
                        break;
                    case "--snapshot":
                        snapshotDirectory = e.Args[++i];
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException)
        {
            MessageBox.Show("Некоректні параметри запуску. Приклад: LibraryClient --server 127.0.0.1:5050", "Бібліотека");
        }

        if (snapshotDirectory is not null)
        {
            IsSnapshot = true;
            int code = await SnapshotRunner.RunAsync(snapshotDirectory);
            Shutdown(code);
            return;
        }

        ShowLogin();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        ShowError(null, $"Непередбачена помилка: {e.Exception.Message}");
        e.Handled = true;
    }
}
