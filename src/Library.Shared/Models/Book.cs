using System.Text.Json.Serialization;

namespace Library.Shared.Models;

/// <summary>Книга з фонду бібліотеки.</summary>
public sealed class Book : ObservableObject
{
    private int _id;
    private string _title = "";
    private string _author = "";
    private string _genre = "";
    private int _year;
    private string _isbn = "";
    private int _totalCopies;
    private int _availableCopies;
    private string _description = "";

    public int Id
    {
        get => _id;
        set => Set(ref _id, value);
    }

    public string Title
    {
        get => _title;
        set => Set(ref _title, value);
    }

    public string Author
    {
        get => _author;
        set => Set(ref _author, value);
    }

    public string Genre
    {
        get => _genre;
        set => Set(ref _genre, value);
    }

    public int Year
    {
        get => _year;
        set => Set(ref _year, value);
    }

    public string Isbn
    {
        get => _isbn;
        set => Set(ref _isbn, value);
    }

    public int TotalCopies
    {
        get => _totalCopies;
        set
        {
            if (Set(ref _totalCopies, value))
            {
                NotifyAvailability();
            }
        }
    }

    public int AvailableCopies
    {
        get => _availableCopies;
        set
        {
            if (Set(ref _availableCopies, value))
            {
                NotifyAvailability();
            }
        }
    }

    public string Description
    {
        get => _description;
        set => Set(ref _description, value);
    }

    [JsonIgnore]
    public bool IsAvailable => AvailableCopies > 0;

    /// <summary>Коротко для таблиці: «3 з 5».</summary>
    [JsonIgnore]
    public string AvailabilityText => $"{AvailableCopies} з {TotalCopies}";

    /// <summary>Розгорнуто для картки книги.</summary>
    [JsonIgnore]
    public string AvailabilityLong => IsAvailable
        ? $"Вільних примірників: {AvailableCopies} з {TotalCopies}"
        : $"Усі примірники ({TotalCopies}) видано";

    public override string ToString() => $"{Title} — {Author} ({Year})";

    private void NotifyAvailability()
    {
        OnPropertyChanged(nameof(IsAvailable));
        OnPropertyChanged(nameof(AvailabilityText));
        OnPropertyChanged(nameof(AvailabilityLong));
    }
}
