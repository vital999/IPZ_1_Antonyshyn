using System.Net.Sockets;
using System.Text.Json;
using Library.Shared.Models;
using Library.Shared.Protocol;

namespace Library.Shared.Client;

/// <summary>
/// Клієнт TCP-протоколу бібліотеки. Тримає одне з'єднання з сервером і маркер сесії;
/// кожен метод надсилає один пакет-запит і чекає один пакет-відповідь.
/// </summary>
public sealed class LibraryApi : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private TcpClient? _tcp;
    private NetworkStream? _stream;

    public LibraryApi(string host = "127.0.0.1", int port = 5050)
    {
        Host = host;
        Port = port;
    }

    public string Host { get; }

    public int Port { get; }

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    public string? Token { get; private set; }

    public UserInfo? User { get; private set; }

    public bool IsConnected => _tcp?.Connected == true;

    /// <summary>Надсилає команду і повертає відповідь сервера як є.</summary>
    public async Task<Response> SendAsync(string command, object? payload = null, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(Timeout);
            if (!IsConnected)
            {
                Disconnect();
                _tcp = new TcpClient { NoDelay = true };
                await _tcp.ConnectAsync(Host, Port, timeout.Token).ConfigureAwait(false);
                _stream = _tcp.GetStream();
            }

            await Frame.WriteAsync(_stream!, Request.Create(command, payload, Token), timeout.Token).ConfigureAwait(false);
            return await Frame.ReadAsync<Response>(_stream!, timeout.Token).ConfigureAwait(false)
                ?? throw new IOException("сервер закрив з'єднання");
        }
        catch (Exception e) when (IsNetworkError(e) && !ct.IsCancellationRequested)
        {
            Disconnect();
            throw new LibraryException($"Немає зв'язку з сервером {Host}:{Port} — {Describe(e)}", e);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Надсилає команду; у разі відмови сервера кидає LibraryException з його поясненням.</summary>
    public async Task<T> CallAsync<T>(string command, object? payload = null, CancellationToken ct = default)
    {
        var response = await SendAsync(command, payload, ct).ConfigureAwait(false);
        if (!response.Ok)
        {
            throw new LibraryException(response.Error ?? "Сервер відхилив запит");
        }

        return response.DataAs<T>() ?? throw new LibraryException("Сервер повернув порожню відповідь");
    }

    public async Task CallAsync(string command, object? payload = null, CancellationToken ct = default)
    {
        var response = await SendAsync(command, payload, ct).ConfigureAwait(false);
        if (!response.Ok)
        {
            throw new LibraryException(response.Error ?? "Сервер відхилив запит");
        }
    }

    public Task<string> PingAsync() => CallAsync<string>(Commands.Ping);

    public async Task<UserInfo> LoginAsync(string login, string password)
    {
        var result = await CallAsync<LoginResult>(Commands.Login, new LoginRequest(login, password)).ConfigureAwait(false);
        Token = result.Token;
        User = result.User;
        return result.User;
    }

    public Task RegisterAsync(RegisterRequest request) => CallAsync(Commands.Register, request);

    /// <summary>Завершує сесію; локальний стан очищається навіть без зв'язку з сервером.</summary>
    public async Task LogoutAsync()
    {
        try
        {
            if (Token is not null)
            {
                await CallAsync(Commands.Logout).ConfigureAwait(false);
            }
        }
        catch (LibraryException)
        {
            // сесія все одно завершується на боці клієнта
        }
        finally
        {
            Token = null;
            User = null;
        }
    }

    public Task<List<string>> GetGenresAsync() => CallAsync<List<string>>(Commands.Genres);

    public Task<List<Book>> SearchAsync(SearchQuery query) => CallAsync<List<Book>>(Commands.Search, query);

    public Task<Book> GetBookAsync(int id) => CallAsync<Book>(Commands.GetBook, new IdRequest(id));

    public Task<Order> OrderAsync(int bookId, DateTime pickupDate) =>
        CallAsync<Order>(Commands.Order, new OrderRequest(bookId, pickupDate.Date));

    public Task<List<Order>> MyOrdersAsync() => CallAsync<List<Order>>(Commands.MyOrders);

    public Task CancelOrderAsync(int orderId) => CallAsync(Commands.CancelOrder, new IdRequest(orderId));

    public Task<List<Order>> AllOrdersAsync() => CallAsync<List<Order>>(Commands.AllOrders);

    public Task IssueAsync(int orderId) => CallAsync(Commands.Issue, new IdRequest(orderId));

    public Task ReturnAsync(int orderId) => CallAsync(Commands.Return, new IdRequest(orderId));

    public Task<LibraryStats> StatsAsync() => CallAsync<LibraryStats>(Commands.Stats);

    public void Disconnect()
    {
        _stream?.Dispose();
        _tcp?.Dispose();
        _stream = null;
        _tcp = null;
    }

    public ValueTask DisposeAsync()
    {
        Disconnect();
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }

    private static bool IsNetworkError(Exception e) =>
        e is IOException or SocketException or InvalidDataException or JsonException or OperationCanceledException or ObjectDisposedException;

    private static string Describe(Exception e) => e switch
    {
        OperationCanceledException => "час очікування вичерпано",
        SocketException { SocketErrorCode: SocketError.ConnectionRefused } => "сервер не запущено або порт закрито",
        _ => e.Message,
    };
}
