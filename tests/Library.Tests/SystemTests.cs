using System.Buffers.Binary;
using System.Net.Sockets;
using Library.Server;
using Library.Shared;
using Library.Shared.Client;
using Library.Shared.Models;
using Library.Shared.Protocol;

namespace Library.Tests;

/// <summary>
/// Тестові процедури ЛР4: кожен тест піднімає власний TCP-сервер із демо-БД
/// і працює через той самий клієнтський API, що й WPF-застосунок.
/// </summary>
public sealed class SystemTests : IAsyncLifetime
{
    private TestServer _server = null!;

    public Task InitializeAsync()
    {
        _server = TestServer.Start();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _server.DisposeAsync();

    // T01
    [Fact]
    public async Task Ping_ServerAnswersOverTcp()
    {
        var api = _server.Client();
        Assert.Equal("pong", await api.PingAsync());
        Assert.True(api.IsConnected);
    }

    // T02
    [Fact]
    public async Task Register_ThenLogin_ReturnsReaderSession()
    {
        var api = _server.Client();
        await api.RegisterAsync(new RegisterRequest("ivan_k", "secret1", "Коваленко Іван Петрович", "ivan@gmail.com"));
        var user = await api.LoginAsync("ivan_k", "secret1");
        Assert.Equal("Коваленко Іван Петрович", user.FullName);
        Assert.Equal(Roles.Reader, user.Role);
        Assert.NotNull(api.Token);
    }

    // T03
    [Fact]
    public async Task Register_DuplicateLogin_IsRejected()
    {
        var api = _server.Client();
        var error = await Assert.ThrowsAsync<LibraryException>(() =>
            api.RegisterAsync(new RegisterRequest("ROMAN", "secret1", "Інший Роман", "other@gmail.com")));
        Assert.Contains("уже зайнятий", error.Message);
    }

    // T04
    [Theory]
    [InlineData("ab", "secret1", "Іван Петренко", "ivan@gmail.com", "Логін")]
    [InlineData("ivan_p", "123", "Іван Петренко", "ivan@gmail.com", "Пароль")]
    [InlineData("ivan_p", "secret1", "  ", "ivan@gmail.com", "прізвище")]
    [InlineData("ivan_p", "secret1", "Іван Петренко", "ivan.gmail.com", "e-mail")]
    public async Task Register_InvalidData_IsRejectedByServer(string login, string password, string name, string email, string expected)
    {
        var api = _server.Client();
        var error = await Assert.ThrowsAsync<LibraryException>(() => api.RegisterAsync(new RegisterRequest(login, password, name, email)));
        Assert.Contains(expected, error.Message);
    }

    // T05
    [Fact]
    public async Task Login_WrongPassword_IsRejected_AndPasswordIsStoredHashed()
    {
        var api = _server.Client();
        var error = await Assert.ThrowsAsync<LibraryException>(() => api.LoginAsync("roman", "wrong-password"));
        Assert.Equal("Невірний логін або пароль", error.Message);
        Assert.Null(api.Token);
        string? stored = _server.Repository.StoredPasswordHash("roman");
        Assert.NotNull(stored);
        Assert.DoesNotContain(DemoSeeder.ReaderPassword, stored);
        Assert.Equal(64, stored!.Length);
        Assert.Equal(1, _server.Repository.CountEvents("LOGIN_FAILED"));
    }

    // T06
    [Fact]
    public async Task Search_ByAuthor_IgnoresCyrillicCase()
    {
        var api = _server.Client();
        var books = await api.SearchAsync(new SearchQuery("коцюбинський", null, null, null, false));
        Assert.Equal(new[] { "Intermezzo", "Тіні забутих предків" }, books.Select(b => b.Title).OrderBy(t => t, StringComparer.Ordinal));
        Assert.Equal(16, (await api.SearchAsync(SearchQuery.All)).Count);
    }

    // T07
    [Fact]
    public async Task Search_CombinesGenreYearsAndAvailability()
    {
        var api = _server.Client();
        var books = await api.SearchAsync(new SearchQuery(null, "Роман", 1940, 1955, true));
        Assert.Equal("Тигролови", Assert.Single(books).Title);
        var all = await api.SearchAsync(new SearchQuery(null, "Роман", 1940, 1955, false));
        Assert.Equal(2, all.Count);
        var error = await Assert.ThrowsAsync<LibraryException>(() => api.SearchAsync(new SearchQuery(null, null, 1990, 1900, false)));
        Assert.Contains("більший", error.Message);
    }

    // T08
    [Fact]
    public async Task Order_ReservesCopy_AndAppearsInMyOrders()
    {
        var api = await _server.LoginAsync("roman");
        var book = await FindAsync(api, "Лісова пісня");
        var order = await api.OrderAsync(book.Id, DateTime.Today.AddDays(3));
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal(DateTime.Today.AddDays(3), order.PickupDate);
        Assert.Equal(book.AvailableCopies - 1, (await api.GetBookAsync(book.Id)).AvailableCopies);
        var mine = await api.MyOrdersAsync();
        Assert.Equal(order.Id, mine.First().Id);
        Assert.All(mine, o => Assert.Equal("Антонишин Роман Андрійович", o.ReaderName));
    }

    // T09
    [Fact]
    public async Task Order_Rejected_WhenNoCopies_Duplicate_OrBadDate()
    {
        var api = await _server.LoginAsync("roman");
        var none = await FindAsync(api, "Сад Гетсиманський");
        Assert.Equal(0, none.AvailableCopies);
        var noCopies = await Assert.ThrowsAsync<LibraryException>(() => api.OrderAsync(none.Id, DateTime.Today));
        Assert.Contains("Немає вільних примірників", noCopies.Message);

        var kobzar = await FindAsync(api, "Кобзар");
        var duplicate = await Assert.ThrowsAsync<LibraryException>(() => api.OrderAsync(kobzar.Id, DateTime.Today.AddDays(1)));
        Assert.Contains("активних замовленнях", duplicate.Message);

        var song = await FindAsync(api, "Лісова пісня");
        var past = await Assert.ThrowsAsync<LibraryException>(() => api.OrderAsync(song.Id, DateTime.Today.AddDays(-1)));
        Assert.Contains("минулому", past.Message);
        var tooLate = await Assert.ThrowsAsync<LibraryException>(() => api.OrderAsync(song.Id, DateTime.Today.AddDays(Validation.MaxPickupDays + 1)));
        Assert.Contains("не пізніше", tooLate.Message);
        Assert.Equal(song.AvailableCopies, (await api.GetBookAsync(song.Id)).AvailableCopies);
    }

    // T10
    [Fact]
    public async Task Cancel_OwnPendingOrder_ReturnsCopy_ButNotForeignOrIssued()
    {
        var roman = await _server.LoginAsync("roman");
        var olena = await _server.LoginAsync("olena");
        var book = await FindAsync(roman, "Захар Беркут");
        var order = await roman.OrderAsync(book.Id, DateTime.Today.AddDays(2));

        var foreign = await Assert.ThrowsAsync<LibraryException>(() => olena.CancelOrderAsync(order.Id));
        Assert.Contains("не знайдено", foreign.Message);

        await roman.CancelOrderAsync(order.Id);
        Assert.Equal(book.AvailableCopies, (await roman.GetBookAsync(book.Id)).AvailableCopies);
        Assert.Equal(OrderStatus.Cancelled, (await roman.MyOrdersAsync()).Single(o => o.Id == order.Id).Status);

        var issued = (await roman.MyOrdersAsync()).First(o => o.Status == OrderStatus.Issued);
        var notPending = await Assert.ThrowsAsync<LibraryException>(() => roman.CancelOrderAsync(issued.Id));
        Assert.Contains("ще не видано", notPending.Message);
    }

    // T11
    [Fact]
    public async Task Librarian_IssuesAndAcceptsReturn()
    {
        var reader = await _server.LoginAsync("petro");
        var librarian = await _server.LoginAsync("librarian", DemoSeeder.LibrarianPassword);
        var book = await FindAsync(reader, "Вершники");
        var order = await reader.OrderAsync(book.Id, DateTime.Today);

        await librarian.IssueAsync(order.Id);
        Assert.Equal(OrderStatus.Issued, (await librarian.AllOrdersAsync()).Single(o => o.Id == order.Id).Status);
        Assert.Equal(book.AvailableCopies - 1, (await reader.GetBookAsync(book.Id)).AvailableCopies);

        var twice = await Assert.ThrowsAsync<LibraryException>(() => librarian.IssueAsync(order.Id));
        Assert.Contains("очікує видачі", twice.Message);

        await librarian.ReturnAsync(order.Id);
        Assert.Equal(OrderStatus.Returned, (await reader.MyOrdersAsync()).Single(o => o.Id == order.Id).Status);
        Assert.Equal(book.AvailableCopies, (await reader.GetBookAsync(book.Id)).AvailableCopies);
    }

    // T12
    [Fact]
    public async Task Permissions_GuestAndReaderCannotUseProtectedCommands()
    {
        var guest = _server.Client();
        Assert.NotEmpty(await guest.SearchAsync(SearchQuery.All));
        var anonymous = await Assert.ThrowsAsync<LibraryException>(() => guest.MyOrdersAsync());
        Assert.Equal("Потрібно увійти в систему", anonymous.Message);

        var reader = await _server.LoginAsync("olena");
        var forbidden = await Assert.ThrowsAsync<LibraryException>(() => reader.AllOrdersAsync());
        Assert.Contains("лише бібліотекарю", forbidden.Message);
        var issue = await Assert.ThrowsAsync<LibraryException>(() => reader.IssueAsync(1));
        Assert.Contains("лише бібліотекар", issue.Message);

        var librarian = await _server.LoginAsync("librarian", DemoSeeder.LibrarianPassword);
        var book = await FindAsync(librarian, "Кобзар");
        var order = await Assert.ThrowsAsync<LibraryException>(() => librarian.OrderAsync(book.Id, DateTime.Today));
        Assert.Contains("лише читачі", order.Message);

        await reader.LogoutAsync();
        Assert.Null(reader.Token);
        await Assert.ThrowsAsync<LibraryException>(() => reader.MyOrdersAsync());
    }

    // T13
    [Fact]
    public async Task LastCopy_ConcurrentOrders_OnlyOneSucceeds()
    {
        var readers = new List<LibraryApi>();
        for (int i = 0; i < 6; i++)
        {
            var api = _server.Client();
            await api.RegisterAsync(new RegisterRequest($"reader{i}", "secret1", $"Читач {i}", $"reader{i}@gmail.com"));
            await api.LoginAsync($"reader{i}", "secret1");
            readers.Add(api);
        }

        var book = await FindAsync(readers[0], "Майстер корабля");
        Assert.Equal(1, book.AvailableCopies);
        var attempts = readers.Select(async api =>
        {
            try
            {
                await api.OrderAsync(book.Id, DateTime.Today.AddDays(1));
                return true;
            }
            catch (LibraryException)
            {
                return false;
            }
        });

        bool[] results = await Task.WhenAll(attempts);
        Assert.Equal(1, results.Count(ok => ok));
        Assert.Equal(0, (await readers[0].GetBookAsync(book.Id)).AvailableCopies);
    }

    // T14
    [Fact]
    public async Task MalformedPacket_IsRejected_AndServerKeepsWorking()
    {
        using (var raw = new TcpClient())
        {
            await raw.ConnectAsync("127.0.0.1", _server.Server.Port);
            var stream = raw.GetStream();
            byte[] header = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(header, int.MaxValue);
            await stream.WriteAsync(header);
            var answer = await Frame.ReadAsync<Response>(stream);
            Assert.NotNull(answer);
            Assert.False(answer!.Ok);
            Assert.Equal("Некоректний пакет протоколу", answer.Error);
        }

        var api = _server.Client();
        var unknown = await api.SendAsync("DROP_TABLE");
        Assert.False(unknown.Ok);
        Assert.Contains("Невідома команда", unknown.Error);
        Assert.Equal("pong", await api.PingAsync());
    }

    // T15
    [Fact]
    public async Task ServerDown_ClientReportsConnectionError()
    {
        var api = new LibraryApi("127.0.0.1", 1) { Timeout = TimeSpan.FromSeconds(3) };
        var error = await Assert.ThrowsAsync<LibraryException>(() => api.PingAsync());
        Assert.StartsWith("Немає зв'язку з сервером", error.Message);
        await api.DisposeAsync();
    }

    // T16
    [Fact]
    public async Task Stats_ReflectDemoData()
    {
        var stats = await _server.Client().StatsAsync();
        Assert.Equal(16, stats.Books);
        Assert.Equal(43, stats.Copies);
        Assert.Equal(3, stats.Readers);
        Assert.Equal(10, stats.ActiveOrders);
        Assert.Equal(stats.Copies - stats.ActiveOrders, stats.Available);
    }

    private static async Task<Book> FindAsync(LibraryApi api, string title) =>
        (await api.SearchAsync(new SearchQuery(title, null, null, null, false))).Single(b => b.Title == title);
}
