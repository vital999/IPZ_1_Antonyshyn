using System.Net;
using Library.Server;
using Library.Shared.Client;

namespace Library.Tests;

/// <summary>Справжній TCP-сервер на вільному порту з окремою тимчасовою БД і демо-даними.</summary>
public sealed class TestServer : IAsyncDisposable
{
    private readonly List<LibraryApi> _clients = new();

    private TestServer(string databasePath, LibraryRepository repository, LibraryServer server)
    {
        DatabasePath = databasePath;
        Repository = repository;
        Server = server;
    }

    public string DatabasePath { get; }

    public LibraryRepository Repository { get; }

    public LibraryServer Server { get; }

    public static TestServer Start()
    {
        string path = Path.Combine(Path.GetTempPath(), $"library-test-{Guid.NewGuid():N}.db");
        var repository = new LibraryRepository(path);
        repository.EnsureSchema();
        DemoSeeder.SeedIfEmpty(repository, DateTime.Today);
        var server = new LibraryServer(new CommandDispatcher(repository), 0, null, IPAddress.Loopback);
        server.Start();
        return new TestServer(path, repository, server);
    }

    public LibraryApi Client()
    {
        var api = new LibraryApi("127.0.0.1", Server.Port);
        _clients.Add(api);
        return api;
    }

    public async Task<LibraryApi> LoginAsync(string login, string password = DemoSeeder.ReaderPassword)
    {
        var api = Client();
        await api.LoginAsync(login, password);
        return api;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients)
        {
            await client.DisposeAsync();
        }

        await Server.DisposeAsync();
        try
        {
            File.Delete(DatabasePath);
        }
        catch (IOException)
        {
            // тимчасовий файл видалить ОС
        }
    }
}
