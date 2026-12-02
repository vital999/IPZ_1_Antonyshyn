using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Library.Shared.Protocol;

/// <summary>Спільні налаштування JSON для клієнта і сервера.</summary>
public static class Json
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}

/// <summary>Назви команд протоколу (API функції сервера).</summary>
public static class Commands
{
    public const string Ping = "PING";
    public const string Register = "REGISTER";
    public const string Login = "LOGIN";
    public const string Logout = "LOGOUT";
    public const string Genres = "GENRES";
    public const string Search = "SEARCH";
    public const string GetBook = "GET_BOOK";
    public const string Order = "ORDER";
    public const string MyOrders = "MY_ORDERS";
    public const string CancelOrder = "CANCEL_ORDER";
    public const string AllOrders = "ALL_ORDERS";
    public const string Issue = "ISSUE";
    public const string Return = "RETURN";
    public const string Stats = "STATS";
}

/// <summary>Запит клієнта: команда, маркер сесії і дані.</summary>
public sealed class Request
{
    public string Command { get; set; } = "";

    public string? Token { get; set; }

    public JsonElement? Payload { get; set; }

    public static Request Create(string command, object? payload = null, string? token = null) => new()
    {
        Command = command,
        Token = token,
        Payload = payload is null ? null : JsonSerializer.SerializeToElement(payload, payload.GetType(), Json.Options),
    };

    public T PayloadAs<T>()
        where T : class =>
        Payload is { ValueKind: not JsonValueKind.Null } payload
            ? payload.Deserialize<T>(Json.Options) ?? throw new LibraryException("Порожні дані запиту")
            : throw new LibraryException($"Команда {Command} потребує даних");
}

/// <summary>Відповідь сервера: ознака успіху, текст помилки або дані.</summary>
public sealed class Response
{
    public bool Ok { get; set; }

    public string? Error { get; set; }

    public JsonElement? Data { get; set; }

    public static Response Success(object? data = null) => new()
    {
        Ok = true,
        Data = data is null ? null : JsonSerializer.SerializeToElement(data, data.GetType(), Json.Options),
    };

    public static Response Fail(string error) => new() { Ok = false, Error = error };

    public T? DataAs<T>() => Data is { ValueKind: not JsonValueKind.Null } data ? data.Deserialize<T>(Json.Options) : default;
}

public sealed record LoginRequest(string Login, string Password);

public sealed record RegisterRequest(string Login, string Password, string FullName, string Email);

public sealed record LoginResult(string Token, Models.UserInfo User);

public sealed record SearchQuery(string? Text, string? Genre, int? YearFrom, int? YearTo, bool OnlyAvailable)
{
    public static SearchQuery All { get; } = new(null, null, null, null, false);
}

public sealed record OrderRequest(int BookId, DateTime PickupDate);

public sealed record IdRequest(int Id);

/// <summary>Помилка, текст якої можна показати користувачу.</summary>
public sealed class LibraryException : Exception
{
    public LibraryException(string message)
        : base(message)
    {
    }

    public LibraryException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
