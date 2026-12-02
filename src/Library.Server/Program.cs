using System.Net;
using System.Text;
using Library.Server;

Console.OutputEncoding = Encoding.UTF8;

int port = 5050;
string database = "library.db";
bool seed = false;
bool reset = false;

try
{
    for (int i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--port":
                port = int.Parse(args[++i]);
                break;
            case "--db":
                database = args[++i];
                break;
            case "--seed":
                seed = true;
                break;
            case "--reset":
                reset = true;
                break;
            case "-h":
            case "--help":
                Console.WriteLine("LibraryServer [--port 5050] [--db library.db] [--seed] [--reset]");
                Console.WriteLine("  --seed   заповнити порожню БД демонстраційними даними");
                Console.WriteLine("  --reset  видалити файл БД перед запуском");
                return 0;
            default:
                Console.Error.WriteLine($"Невідомий параметр: {args[i]} (див. --help)");
                return 2;
        }
    }
}
catch (Exception e) when (e is FormatException or IndexOutOfRangeException)
{
    Console.Error.WriteLine("Некоректні параметри запуску (див. --help)");
    return 2;
}

if (reset && File.Exists(database))
{
    File.Delete(database);
}

var repository = new LibraryRepository(database);
repository.EnsureSchema();
if (seed && DemoSeeder.SeedIfEmpty(repository, DateTime.Today))
{
    Log("БД заповнено демонстраційними даними");
}

var dispatcher = new CommandDispatcher(repository);
await using var server = new LibraryServer(dispatcher, port, Log, IPAddress.Any);
try
{
    server.Start();
}
catch (System.Net.Sockets.SocketException e)
{
    Console.Error.WriteLine($"Не вдалося відкрити порт {port}: {e.Message}");
    return 1;
}

var stats = repository.Stats();
Log($"LibraryServer слухає TCP-порт {server.Port}; БД: {Path.GetFullPath(database)}");
Log($"Фонд: {stats.Books} книг, {stats.Copies} примірників (вільних {stats.Available}); читачів: {stats.Readers}; активних замовлень: {stats.ActiveOrders}");
Log("Ctrl+C — зупинка сервера");

var stop = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.TrySetResult();
};
await stop.Task;
Log("Сервер зупинено");
return 0;

static void Log(string message) => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {message}");
