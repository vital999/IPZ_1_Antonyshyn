using System.Globalization;
using System.Windows;
using System.Windows.Input;
using Library.Client.ViewModels;
using Library.Shared;
using Library.Shared.Models;
using Library.Shared.Protocol;

namespace Library.Client;

/// <summary>Головне вікно: пошук у каталозі, картка книги, переходи до замовлень.</summary>
public partial class MainWindow : Window
{
    private Task? _loading;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = Model;
        Model.User = App.Api.User;
        Loaded += (_, _) => _ = LoadAsync();
    }

    public MainViewModel Model { get; } = new();

    /// <summary>Перше завантаження (жанри і весь каталог); повторні виклики чекають той самий запит.</summary>
    public Task LoadAsync() => _loading ??= LoadCoreAsync();

    public async Task SearchAsync()
    {
        Model.SearchError = null;
        SearchQuery query;
        try
        {
            query = BuildQuery();
        }
        catch (FormatException ex)
        {
            Model.SearchError = ex.Message;
            Model.StatusText = "Перевірте параметри пошуку";
            return;
        }

        try
        {
            int? keep = Model.SelectedBook?.Id;
            var books = await App.Api.SearchAsync(query);
            Model.Books.Clear();
            foreach (var book in books)
            {
                Model.Books.Add(book);
            }

            Model.SelectedBook = Model.Books.FirstOrDefault(b => b.Id == keep);
            Model.StatusText = books.Count == 0 ? "Нічого не знайдено — змініть умови пошуку" : $"Знайдено книг: {books.Count}";
        }
        catch (LibraryException ex)
        {
            Model.StatusText = ex.Message;
            App.ShowError(this, ex.Message);
        }
    }

    public Book? SelectBook(string title)
    {
        Model.SelectedBook = Model.Books.FirstOrDefault(b => b.Title == title);
        if (Model.SelectedBook is not null)
        {
            BooksGrid.ScrollIntoView(Model.SelectedBook);
        }

        return Model.SelectedBook;
    }

    public async Task<Order?> OrderSelectedAsync()
    {
        if (Model.SelectedBook is not { } book)
        {
            return null;
        }

        var dialog = new OrderDialog(book) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.CreatedOrder is not { } order)
        {
            return null;
        }

        await SearchAsync();
        Model.StatusText = $"Замовлення №{order.Id} на «{order.BookTitle}» оформлено; отримання {order.PickupDate:dd.MM.yyyy}";
        return order;
    }

    private async Task LoadCoreAsync()
    {
        try
        {
            var genres = await App.Api.GetGenresAsync();
            foreach (var genre in genres)
            {
                Model.Genres.Add(genre);
            }
        }
        catch (LibraryException ex)
        {
            Model.StatusText = ex.Message;
            App.ShowError(this, ex.Message);
            return;
        }

        await SearchAsync();
    }

    private SearchQuery BuildQuery()
    {
        int? from = ParseYear(Model.YearFrom, "«рік від»");
        int? to = ParseYear(Model.YearTo, "«рік до»");
        if (from > to)
        {
            throw new FormatException("Рік «від» більший за рік «до»");
        }

        return new SearchQuery(
            string.IsNullOrWhiteSpace(Model.SearchText) ? null : Model.SearchText.Trim(),
            Model.SelectedGenre == MainViewModel.AllGenres ? null : Model.SelectedGenre,
            from,
            to,
            Model.OnlyAvailable);
    }

    private static int? ParseYear(string text, string field)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            int year = int.Parse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture);
            if (year is < Validation.MinYear or > Validation.MaxYear)
            {
                throw new OverflowException();
            }

            return year;
        }
        catch (Exception e) when (e is FormatException or OverflowException)
        {
            throw new FormatException($"Поле {field}: введіть рік від {Validation.MinYear} до {Validation.MaxYear}");
        }
    }

    private async void Search_Click(object sender, RoutedEventArgs e) => await SearchAsync();

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        Model.ResetFilters();
        await SearchAsync();
    }

    private async void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await SearchAsync();
        }
    }

    private async void Order_Click(object sender, RoutedEventArgs e) => await OrderSelectedAsync();

    private async void BooksGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Model.CanOrder)
        {
            await OrderSelectedAsync();
        }
    }

    private async void MyOrders_Click(object sender, RoutedEventArgs e)
    {
        new MyOrdersWindow { Owner = this }.ShowDialog();
        await SearchAsync();
    }

    private async void Librarian_Click(object sender, RoutedEventArgs e)
    {
        new LibrarianWindow { Owner = this }.ShowDialog();
        await SearchAsync();
    }

    private async void Logout_Click(object sender, RoutedEventArgs e)
    {
        await App.Api.LogoutAsync();
        var app = (App)Application.Current;
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Close();
        app.ShowLogin();
    }
}
