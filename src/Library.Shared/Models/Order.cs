using System.Text.Json.Serialization;

namespace Library.Shared.Models;

/// <summary>Стан замовлення: оформлене → видане → повернене; оформлене можна скасувати.</summary>
public enum OrderStatus
{
    Pending,
    Issued,
    Returned,
    Cancelled,
}

/// <summary>Попереднє замовлення книги читачем.</summary>
public sealed class Order : ObservableObject
{
    private int _id;
    private int _bookId;
    private string _bookTitle = "";
    private string _bookAuthor = "";
    private int _readerId;
    private string _readerName = "";
    private DateTime _pickupDate;
    private DateTime _createdAt;
    private OrderStatus _status;

    public int Id
    {
        get => _id;
        set => Set(ref _id, value);
    }

    public int BookId
    {
        get => _bookId;
        set => Set(ref _bookId, value);
    }

    public string BookTitle
    {
        get => _bookTitle;
        set => Set(ref _bookTitle, value);
    }

    public string BookAuthor
    {
        get => _bookAuthor;
        set => Set(ref _bookAuthor, value);
    }

    public int ReaderId
    {
        get => _readerId;
        set => Set(ref _readerId, value);
    }

    public string ReaderName
    {
        get => _readerName;
        set => Set(ref _readerName, value);
    }

    /// <summary>Дата, на яку читач планує забрати книгу.</summary>
    public DateTime PickupDate
    {
        get => _pickupDate;
        set => Set(ref _pickupDate, value);
    }

    public DateTime CreatedAt
    {
        get => _createdAt;
        set => Set(ref _createdAt, value);
    }

    public OrderStatus Status
    {
        get => _status;
        set
        {
            if (Set(ref _status, value))
            {
                OnPropertyChanged(nameof(CanCancel));
            }
        }
    }

    /// <summary>Скасувати можна лише замовлення, яке ще не видано.</summary>
    [JsonIgnore]
    public bool CanCancel => Status == OrderStatus.Pending;
}
