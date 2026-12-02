using System.Collections.ObjectModel;
using Library.Shared;
using Library.Shared.Models;

namespace Library.Client.ViewModels;

/// <summary>Спільне для форм: текст помилки і ознака виконання запиту.</summary>
public abstract class FormViewModel : ObservableObject
{
    private string? _error;
    private bool _isBusy;

    public string? Error
    {
        get => _error;
        set
        {
            if (Set(ref _error, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrEmpty(Error);

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (Set(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsNotBusy));
            }
        }
    }

    public bool IsNotBusy => !IsBusy;
}

/// <summary>Дані вікна входу.</summary>
public sealed class LoginViewModel : FormViewModel
{
    private string _login = "";
    private string _host = App.ServerHost;
    private string _port = App.ServerPort.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public string Login
    {
        get => _login;
        set => Set(ref _login, value);
    }

    public string Host
    {
        get => _host;
        set => Set(ref _host, value);
    }

    public string Port
    {
        get => _port;
        set => Set(ref _port, value);
    }
}

/// <summary>Дані вікна реєстрації.</summary>
public sealed class RegisterViewModel : FormViewModel
{
    private string _login = "";
    private string _fullName = "";
    private string _email = "";

    public string Login
    {
        get => _login;
        set => Set(ref _login, value);
    }

    public string FullName
    {
        get => _fullName;
        set => Set(ref _fullName, value);
    }

    public string Email
    {
        get => _email;
        set => Set(ref _email, value);
    }
}

/// <summary>Дані діалогу замовлення книги.</summary>
public sealed class OrderViewModel : FormViewModel
{
    private DateTime? _pickupDate = DateTime.Today.AddDays(1);

    public OrderViewModel(Book book)
    {
        Book = book;
    }

    public Book Book { get; }

    public DateTime? PickupDate
    {
        get => _pickupDate;
        set => Set(ref _pickupDate, value);
    }

    public DateTime MinDate => DateTime.Today;

    public DateTime MaxDate => DateTime.Today.AddDays(Validation.MaxPickupDays);

    public string Hint => $"Книгу резервують до дати отримання; обрати можна день від сьогодні до {MaxDate:dd.MM.yyyy}.";
}

/// <summary>Дані головного вікна: фільтри пошуку, список книг, обрана книга.</summary>
public sealed class MainViewModel : ObservableObject
{
    public const string AllGenres = "Усі жанри";

    private UserInfo? _user;
    private string _searchText = "";
    private string _selectedGenre = AllGenres;
    private string _yearFrom = "";
    private string _yearTo = "";
    private bool _onlyAvailable;
    private Book? _selectedBook;
    private string _statusText = "Підключення до сервера…";
    private string? _searchError;

    public ObservableCollection<string> Genres { get; } = new() { AllGenres };

    public ObservableCollection<Book> Books { get; } = new();

    public UserInfo? User
    {
        get => _user;
        set
        {
            if (Set(ref _user, value))
            {
                OnPropertyChanged(nameof(IsGuest));
                OnPropertyChanged(nameof(IsReader));
                OnPropertyChanged(nameof(IsLibrarian));
                OnPropertyChanged(nameof(UserCaption));
                OnPropertyChanged(nameof(LogoutText));
                OnPropertyChanged(nameof(CanOrder));
            }
        }
    }

    public bool IsGuest => User is null;

    public bool IsReader => User?.Role == Roles.Reader;

    public bool IsLibrarian => User?.Role == Roles.Librarian;

    public string UserCaption => User is null
        ? "Гість: перегляд каталогу без можливості замовлення"
        : $"{User.FullName} · {(IsLibrarian ? "бібліотекар" : "читач")} · {User.Email}";

    public string LogoutText => User is null ? "Увійти" : "Вийти";

    public string SearchText
    {
        get => _searchText;
        set => Set(ref _searchText, value);
    }

    public string SelectedGenre
    {
        get => _selectedGenre;
        set => Set(ref _selectedGenre, value ?? AllGenres);
    }

    public string YearFrom
    {
        get => _yearFrom;
        set => Set(ref _yearFrom, value);
    }

    public string YearTo
    {
        get => _yearTo;
        set => Set(ref _yearTo, value);
    }

    public bool OnlyAvailable
    {
        get => _onlyAvailable;
        set => Set(ref _onlyAvailable, value);
    }

    public Book? SelectedBook
    {
        get => _selectedBook;
        set
        {
            if (Set(ref _selectedBook, value))
            {
                OnPropertyChanged(nameof(HasSelection));
                OnPropertyChanged(nameof(HasNoSelection));
                OnPropertyChanged(nameof(CanOrder));
            }
        }
    }

    public bool HasSelection => SelectedBook is not null;

    public bool HasNoSelection => SelectedBook is null;

    public bool CanOrder => IsReader && SelectedBook?.IsAvailable == true;

    public string StatusText
    {
        get => _statusText;
        set => Set(ref _statusText, value);
    }

    public string? SearchError
    {
        get => _searchError;
        set
        {
            if (Set(ref _searchError, value))
            {
                OnPropertyChanged(nameof(HasSearchError));
            }
        }
    }

    public bool HasSearchError => !string.IsNullOrEmpty(SearchError);

    public void ResetFilters()
    {
        SearchText = "";
        SelectedGenre = AllGenres;
        YearFrom = "";
        YearTo = "";
        OnlyAvailable = false;
        SearchError = null;
    }
}

/// <summary>Дані вікна «Мої замовлення».</summary>
public sealed class MyOrdersViewModel : ObservableObject
{
    private Order? _selectedOrder;
    private string _statusText = "";

    public ObservableCollection<Order> Orders { get; } = new();

    public Order? SelectedOrder
    {
        get => _selectedOrder;
        set
        {
            if (Set(ref _selectedOrder, value))
            {
                OnPropertyChanged(nameof(CanCancel));
            }
        }
    }

    public bool CanCancel => SelectedOrder?.CanCancel == true;

    public string StatusText
    {
        get => _statusText;
        set => Set(ref _statusText, value);
    }
}

/// <summary>Дані панелі бібліотекаря: усі замовлення з фільтром за статусом.</summary>
public sealed class LibrarianViewModel : ObservableObject
{
    public static readonly IReadOnlyList<KeyValuePair<string, OrderStatus?>> Filters = new List<KeyValuePair<string, OrderStatus?>>
    {
        new("Усі замовлення", null),
        new("Очікують видачі", OrderStatus.Pending),
        new("Видані", OrderStatus.Issued),
        new("Повернені", OrderStatus.Returned),
        new("Скасовані", OrderStatus.Cancelled),
    };

    private List<Order> _all = new();
    private KeyValuePair<string, OrderStatus?> _selectedFilter = Filters[0];
    private Order? _selectedOrder;
    private string _statusText = "";
    private string _statsText = "";

    public IReadOnlyList<KeyValuePair<string, OrderStatus?>> FilterOptions => Filters;

    public ObservableCollection<Order> Orders { get; } = new();

    public KeyValuePair<string, OrderStatus?> SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (Set(ref _selectedFilter, value))
            {
                ApplyFilter();
            }
        }
    }

    public Order? SelectedOrder
    {
        get => _selectedOrder;
        set
        {
            if (Set(ref _selectedOrder, value))
            {
                OnPropertyChanged(nameof(CanIssue));
                OnPropertyChanged(nameof(CanReturn));
            }
        }
    }

    public bool CanIssue => SelectedOrder?.Status == OrderStatus.Pending;

    public bool CanReturn => SelectedOrder?.Status == OrderStatus.Issued;

    public string StatusText
    {
        get => _statusText;
        set => Set(ref _statusText, value);
    }

    public string StatsText
    {
        get => _statsText;
        set => Set(ref _statsText, value);
    }

    public void SetOrders(IEnumerable<Order> orders, int? selectId = null)
    {
        _all = orders.ToList();
        ApplyFilter(selectId);
    }

    private void ApplyFilter(int? selectId = null)
    {
        int? keep = selectId ?? SelectedOrder?.Id;
        Orders.Clear();
        foreach (var order in _all.Where(o => SelectedFilter.Value is null || o.Status == SelectedFilter.Value))
        {
            Orders.Add(order);
        }

        SelectedOrder = Orders.FirstOrDefault(o => o.Id == keep);
    }
}
