using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Library.Shared.Protocol;

namespace Library.Server;

/// <summary>
/// TCP-сервер: приймає з'єднання і для кожного клієнта в окремій задачі читає пакети-запити,
/// передає їх диспетчеру й надсилає пакети-відповіді.
/// </summary>
public sealed class LibraryServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CommandDispatcher _dispatcher;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _cts = new();
    private Task? _acceptLoop;
    private int _clients;

    public LibraryServer(CommandDispatcher dispatcher, int port, Action<string>? log = null, IPAddress? address = null)
    {
        _dispatcher = dispatcher;
        _log = log ?? (_ => { });
        _listener = new TcpListener(address ?? IPAddress.Any, port);
    }

    /// <summary>Фактичний порт (важливо, якщо сервер запущено з портом 0).</summary>
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public int ConnectedClients => Volatile.Read(ref _clients);

    public void Start()
    {
        _listener.Start();
        _acceptLoop = AcceptLoopAsync(_cts.Token);
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        if (_acceptLoop is not null)
        {
            await _acceptLoop.ConfigureAwait(false);
        }

        _cts.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException && ct.IsCancellationRequested)
            {
                break;
            }

            _ = Task.Run(() => HandleClientAsync(client, ct), CancellationToken.None);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        string endpoint = client.Client.RemoteEndPoint?.ToString() ?? "?";
        int active = Interlocked.Increment(ref _clients);
        _log($"Підключено клієнта {endpoint} (активних: {active})");
        try
        {
            using (client)
            {
                client.NoDelay = true;
                var stream = client.GetStream();
                while (!ct.IsCancellationRequested)
                {
                    Request? request;
                    try
                    {
                        request = await Frame.ReadAsync<Request>(stream, ct).ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is JsonException or InvalidDataException)
                    {
                        _log($"{endpoint}: некоректний пакет — {e.Message}");
                        await Frame.WriteAsync(stream, Response.Fail("Некоректний пакет протоколу"), ct).ConfigureAwait(false);
                        break;
                    }

                    if (request is null)
                    {
                        break;
                    }

                    var watch = Stopwatch.StartNew();
                    var response = _dispatcher.Handle(request);
                    watch.Stop();
                    string result = response.Ok ? $"OK{Describe(response)}" : $"ВІДМОВА: {response.Error}";
                    _log($"{endpoint} → {request.Command,-12} {result} ({watch.ElapsedMilliseconds} мс)");
                    await Frame.WriteAsync(stream, response, ct).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // сервер зупиняється
        }
        catch (IOException e)
        {
            _log($"{endpoint}: з'єднання перервано ({e.Message})");
        }
        catch (Exception e)
        {
            _log($"{endpoint}: помилка обробки — {e}");
        }
        finally
        {
            int left = Interlocked.Decrement(ref _clients);
            _log($"Клієнт {endpoint} відключився (активних: {left})");
        }
    }

    private static string Describe(Response response) =>
        response.Data is { ValueKind: JsonValueKind.Array } data ? $", записів: {data.GetArrayLength()}" : "";
}
