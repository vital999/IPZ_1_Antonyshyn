using System.Globalization;
using System.Text;
using Library.Shared;
using Library.Shared.Models;
using Library.Shared.Protocol;
using Microsoft.Data.Sqlite;

namespace Library.Server;

/// <summary>
/// Доступ до бази даних SQLite. Кожна операція відкриває власне з'єднання;
/// операції запису виконуються послідовно (lock) і в транзакціях.
/// </summary>
public sealed class LibraryRepository
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";
    private const string BookColumns = "id, title, author, genre, year, isbn, total_copies, available_copies, description";

    private const string OrderSelect =
        "SELECT o.id, o.book_id, b.title, b.author, o.reader_id, u.full_name, o.pickup_date, o.created_at, o.status " +
        "FROM orders o JOIN books b ON b.id = o.book_id JOIN users u ON u.id = o.reader_id";

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS users (
            id            INTEGER PRIMARY KEY AUTOINCREMENT,
            login         TEXT NOT NULL UNIQUE COLLATE NOCASE,
            password_hash TEXT NOT NULL,
            salt          TEXT NOT NULL,
            full_name     TEXT NOT NULL,
            email         TEXT NOT NULL,
            role          TEXT NOT NULL DEFAULT 'reader' CHECK (role IN ('reader', 'librarian')),
            created_at    TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS books (
            id               INTEGER PRIMARY KEY AUTOINCREMENT,
            title            TEXT NOT NULL,
            author           TEXT NOT NULL,
            genre            TEXT NOT NULL,
            year             INTEGER NOT NULL,
            isbn             TEXT NOT NULL UNIQUE,
            total_copies     INTEGER NOT NULL CHECK (total_copies >= 0),
            available_copies INTEGER NOT NULL CHECK (available_copies BETWEEN 0 AND total_copies),
            description      TEXT NOT NULL DEFAULT ''
        );
        CREATE TABLE IF NOT EXISTS orders (
            id          INTEGER PRIMARY KEY AUTOINCREMENT,
            reader_id   INTEGER NOT NULL REFERENCES users (id),
            book_id     INTEGER NOT NULL REFERENCES books (id),
            pickup_date TEXT NOT NULL,
            created_at  TEXT NOT NULL,
            status      TEXT NOT NULL CHECK (status IN ('Pending', 'Issued', 'Returned', 'Cancelled'))
        );
        CREATE TABLE IF NOT EXISTS events (
            id      INTEGER PRIMARY KEY AUTOINCREMENT,
            at      TEXT NOT NULL,
            login   TEXT,
            action  TEXT NOT NULL,
            details TEXT NOT NULL DEFAULT ''
        );
        CREATE INDEX IF NOT EXISTS ix_orders_reader ON orders (reader_id);
        CREATE INDEX IF NOT EXISTS ix_orders_book ON orders (book_id);
        """;

    private readonly string _connectionString;
    private readonly object _writeLock = new();

    public LibraryRepository(string databasePath)
    {
        DatabasePath = databasePath;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString();
    }

    public string DatabasePath { get; }

    public void EnsureSchema()
    {
        using var connection = Open();
        using var command = Command(connection, null, Schema);
        command.ExecuteNonQuery();
    }

    // ---------------------------------------------------------------- користувачі
    public int CreateUser(string login, string password, string fullName, string email, string role = Roles.Reader)
    {
        var (hash, salt) = PasswordHasher.Hash(password);
        lock (_writeLock)
        {
            using var connection = Open();
            using (var exists = Command(connection, null, "SELECT COUNT(*) FROM users WHERE login = $login", ("$login", login)))
            {
                if (Convert.ToInt64(exists.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
                {
                    throw new LibraryException($"Логін «{login}» уже зайнятий");
                }
            }

            using var insert = Command(
                connection,
                null,
                "INSERT INTO users (login, password_hash, salt, full_name, email, role, created_at) " +
                "VALUES ($login, $hash, $salt, $name, $email, $role, $at); SELECT last_insert_rowid();",
                ("$login", login),
                ("$hash", hash),
                ("$salt", salt),
                ("$name", fullName),
                ("$email", email),
                ("$role", role),
                ("$at", Now()));
            return Convert.ToInt32(insert.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Повертає користувача, якщо логін і пароль правильні, інакше null.</summary>
    public UserInfo? VerifyUser(string login, string password)
    {
        using var connection = Open();
        using var command = Command(
            connection,
            null,
            "SELECT id, login, full_name, email, role, password_hash, salt FROM users WHERE login = $login",
            ("$login", login));
        using var reader = command.ExecuteReader();
        if (!reader.Read() || !PasswordHasher.Verify(password, reader.GetString(5), reader.GetString(6)))
        {
            return null;
        }

        return new UserInfo
        {
            Id = reader.GetInt32(0),
            Login = reader.GetString(1),
            FullName = reader.GetString(2),
            Email = reader.GetString(3),
            Role = reader.GetString(4),
        };
    }

    /// <summary>Те, що реально лежить у стовпці password_hash (для перевірки, що пароль не зберігається відкрито).</summary>
    public string? StoredPasswordHash(string login)
    {
        using var connection = Open();
        using var command = Command(connection, null, "SELECT password_hash FROM users WHERE login = $login", ("$login", login));
        return command.ExecuteScalar() as string;
    }

    // ---------------------------------------------------------------- книги
    public int AddBook(Book book)
    {
        lock (_writeLock)
        {
            using var connection = Open();
            using var insert = Command(
                connection,
                null,
                "INSERT INTO books (title, author, genre, year, isbn, total_copies, available_copies, description) " +
                "VALUES ($title, $author, $genre, $year, $isbn, $total, $total, $description); SELECT last_insert_rowid();",
                ("$title", book.Title),
                ("$author", book.Author),
                ("$genre", book.Genre),
                ("$year", book.Year),
                ("$isbn", book.Isbn),
                ("$total", book.TotalCopies),
                ("$description", book.Description));
            return Convert.ToInt32(insert.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
    }

    public IReadOnlyList<string> Genres()
    {
        using var connection = Open();
        using var command = Command(connection, null, "SELECT DISTINCT genre FROM books ORDER BY genre");
        using var reader = command.ExecuteReader();
        var genres = new List<string>();
        while (reader.Read())
        {
            genres.Add(reader.GetString(0));
        }

        return genres;
    }

    /// <summary>
    /// Пошук: жанр, роки й наявність фільтрує SQL; текст (назва, автор, ISBN) — C#-код,
    /// бо LIKE у SQLite не враховує регістр кириличних літер.
    /// </summary>
    public IReadOnlyList<Book> Search(SearchQuery query)
    {
        var sql = new StringBuilder($"SELECT {BookColumns} FROM books WHERE 1 = 1");
        var args = new List<(string, object?)>();
        if (!string.IsNullOrWhiteSpace(query.Genre))
        {
            sql.Append(" AND genre = $genre");
            args.Add(("$genre", query.Genre));
        }

        if (query.YearFrom is int from)
        {
            sql.Append(" AND year >= $from");
            args.Add(("$from", from));
        }

        if (query.YearTo is int to)
        {
            sql.Append(" AND year <= $to");
            args.Add(("$to", to));
        }

        if (query.OnlyAvailable)
        {
            sql.Append(" AND available_copies > 0");
        }

        sql.Append(" ORDER BY author, title");
        using var connection = Open();
        using var command = Command(connection, null, sql.ToString(), args.ToArray());
        var books = ReadBooks(command);
        string? text = query.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return books;
        }

        return books.Where(b =>
                b.Title.Contains(text, StringComparison.OrdinalIgnoreCase)
                || b.Author.Contains(text, StringComparison.OrdinalIgnoreCase)
                || b.Isbn.Contains(text, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public Book? GetBook(int id)
    {
        using var connection = Open();
        return GetBook(connection, null, id);
    }

    // ---------------------------------------------------------------- замовлення
    /// <summary>Оформлює замовлення: у транзакції перевіряє дубль і зменшує кількість вільних примірників.</summary>
    public Order CreateOrder(int readerId, int bookId, DateTime pickupDate, DateTime today)
    {
        string? error = Validation.CheckPickupDate(pickupDate, today);
        if (error is not null)
        {
            throw new LibraryException(error);
        }

        lock (_writeLock)
        {
            using var connection = Open();
            int orderId;
            using (var tx = connection.BeginTransaction())
            {
                var book = GetBook(connection, tx, bookId) ?? throw new LibraryException("Книгу не знайдено");
                using (var duplicate = Command(
                    connection,
                    tx,
                    "SELECT COUNT(*) FROM orders WHERE reader_id = $reader AND book_id = $book AND status IN ('Pending', 'Issued')",
                    ("$reader", readerId),
                    ("$book", bookId)))
                {
                    if (Convert.ToInt64(duplicate.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
                    {
                        throw new LibraryException($"Книга «{book.Title}» уже є у ваших активних замовленнях");
                    }
                }

                using (var take = Command(
                    connection,
                    tx,
                    "UPDATE books SET available_copies = available_copies - 1 WHERE id = $book AND available_copies > 0",
                    ("$book", bookId)))
                {
                    if (take.ExecuteNonQuery() == 0)
                    {
                        throw new LibraryException($"Немає вільних примірників книги «{book.Title}»");
                    }
                }

                using (var insert = Command(
                    connection,
                    tx,
                    "INSERT INTO orders (reader_id, book_id, pickup_date, created_at, status) " +
                    "VALUES ($reader, $book, $pickup, $at, 'Pending'); SELECT last_insert_rowid();",
                    ("$reader", readerId),
                    ("$book", bookId),
                    ("$pickup", pickupDate.ToString(DateFormat, CultureInfo.InvariantCulture)),
                    ("$at", Now())))
                {
                    orderId = Convert.ToInt32(insert.ExecuteScalar(), CultureInfo.InvariantCulture);
                }

                tx.Commit();
            }

            return GetOrder(connection, orderId) ?? throw new LibraryException("Замовлення не збережено");
        }
    }

    public IReadOnlyList<Order> ReaderOrders(int readerId) =>
        QueryOrders(" WHERE o.reader_id = $reader ORDER BY o.id DESC", ("$reader", readerId));

    public IReadOnlyList<Order> AllOrders() => QueryOrders(" ORDER BY o.id DESC");

    public Order? GetOrder(int orderId)
    {
        using var connection = Open();
        return GetOrder(connection, orderId);
    }

    /// <summary>Читач скасовує власне замовлення, яке ще не видано; примірник повертається у вільні.</summary>
    public Order CancelOrder(int orderId, int readerId) =>
        ChangeStatus(orderId, OrderStatus.Pending, OrderStatus.Cancelled, +1, readerId, "Скасувати можна лише замовлення, яке ще не видано");

    /// <summary>Бібліотекар видає книгу за замовленням (примірник уже зарезервовано).</summary>
    public Order IssueOrder(int orderId) =>
        ChangeStatus(orderId, OrderStatus.Pending, OrderStatus.Issued, 0, null, "Видати можна лише замовлення, яке очікує видачі");

    /// <summary>Бібліотекар приймає повернену книгу; примірник знову вільний.</summary>
    public Order ReturnOrder(int orderId) =>
        ChangeStatus(orderId, OrderStatus.Issued, OrderStatus.Returned, +1, null, "Прийняти повернення можна лише для виданої книги");

    public LibraryStats Stats()
    {
        using var connection = Open();
        using var command = Command(
            connection,
            null,
            "SELECT (SELECT COUNT(*) FROM books), (SELECT IFNULL(SUM(total_copies), 0) FROM books), " +
            "(SELECT IFNULL(SUM(available_copies), 0) FROM books), (SELECT COUNT(*) FROM users WHERE role = 'reader'), " +
            "(SELECT COUNT(*) FROM orders WHERE status IN ('Pending', 'Issued'))");
        using var reader = command.ExecuteReader();
        reader.Read();
        return new LibraryStats
        {
            Books = reader.GetInt32(0),
            Copies = reader.GetInt32(1),
            Available = reader.GetInt32(2),
            Readers = reader.GetInt32(3),
            ActiveOrders = reader.GetInt32(4),
        };
    }

    // ---------------------------------------------------------------- журнал подій
    public void LogEvent(string? login, string action, string details = "")
    {
        lock (_writeLock)
        {
            using var connection = Open();
            using var insert = Command(
                connection,
                null,
                "INSERT INTO events (at, login, action, details) VALUES ($at, $login, $action, $details)",
                ("$at", Now()),
                ("$login", login),
                ("$action", action),
                ("$details", details));
            insert.ExecuteNonQuery();
        }
    }

    public int CountEvents(string action)
    {
        using var connection = Open();
        using var command = Command(connection, null, "SELECT COUNT(*) FROM events WHERE action = $action", ("$action", action));
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    // ---------------------------------------------------------------- допоміжне
    private Order ChangeStatus(int orderId, OrderStatus from, OrderStatus to, int copyDelta, int? readerId, string wrongStatus)
    {
        lock (_writeLock)
        {
            using var connection = Open();
            using (var tx = connection.BeginTransaction())
            {
                int bookId;
                using (var select = Command(connection, tx, "SELECT book_id, reader_id, status FROM orders WHERE id = $id", ("$id", orderId)))
                using (var reader = select.ExecuteReader())
                {
                    if (!reader.Read() || (readerId is int owner && reader.GetInt32(1) != owner))
                    {
                        throw new LibraryException($"Замовлення №{orderId} не знайдено");
                    }

                    if (reader.GetString(2) != from.ToString())
                    {
                        throw new LibraryException(wrongStatus);
                    }

                    bookId = reader.GetInt32(0);
                }

                using (var update = Command(connection, tx, "UPDATE orders SET status = $status WHERE id = $id", ("$status", to.ToString()), ("$id", orderId)))
                {
                    update.ExecuteNonQuery();
                }

                if (copyDelta != 0)
                {
                    using var copies = Command(
                        connection,
                        tx,
                        "UPDATE books SET available_copies = available_copies + $delta WHERE id = $book",
                        ("$delta", copyDelta),
                        ("$book", bookId));
                    copies.ExecuteNonQuery();
                }

                tx.Commit();
            }

            return GetOrder(connection, orderId)!;
        }
    }

    private IReadOnlyList<Order> QueryOrders(string tail, params (string Name, object? Value)[] args)
    {
        using var connection = Open();
        using var command = Command(connection, null, OrderSelect + tail, args);
        return ReadOrders(command);
    }

    private static Order? GetOrder(SqliteConnection connection, int orderId)
    {
        using var command = Command(connection, null, OrderSelect + " WHERE o.id = $id", ("$id", orderId));
        return ReadOrders(command).FirstOrDefault();
    }

    private static Book? GetBook(SqliteConnection connection, SqliteTransaction? tx, int id)
    {
        using var command = Command(connection, tx, $"SELECT {BookColumns} FROM books WHERE id = $id", ("$id", id));
        return ReadBooks(command).FirstOrDefault();
    }

    private static List<Book> ReadBooks(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var books = new List<Book>();
        while (reader.Read())
        {
            books.Add(new Book
            {
                Id = reader.GetInt32(0),
                Title = reader.GetString(1),
                Author = reader.GetString(2),
                Genre = reader.GetString(3),
                Year = reader.GetInt32(4),
                Isbn = reader.GetString(5),
                TotalCopies = reader.GetInt32(6),
                AvailableCopies = reader.GetInt32(7),
                Description = reader.GetString(8),
            });
        }

        return books;
    }

    private static List<Order> ReadOrders(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var orders = new List<Order>();
        while (reader.Read())
        {
            orders.Add(new Order
            {
                Id = reader.GetInt32(0),
                BookId = reader.GetInt32(1),
                BookTitle = reader.GetString(2),
                BookAuthor = reader.GetString(3),
                ReaderId = reader.GetInt32(4),
                ReaderName = reader.GetString(5),
                PickupDate = DateTime.ParseExact(reader.GetString(6), DateFormat, CultureInfo.InvariantCulture),
                CreatedAt = DateTime.ParseExact(reader.GetString(7), TimeFormat, CultureInfo.InvariantCulture),
                Status = Enum.Parse<OrderStatus>(reader.GetString(8)),
            });
        }

        return orders;
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    private static SqliteCommand Command(SqliteConnection connection, SqliteTransaction? tx, string sql, params (string Name, object? Value)[] args)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = tx;
        foreach (var (name, value) in args)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }

    private static string Now() => DateTime.Now.ToString(TimeFormat, CultureInfo.InvariantCulture);
}
