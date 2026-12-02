using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Library.Shared;
using Library.Shared.Models;
using Library.Shared.Protocol;

namespace Library.Server;

/// <summary>
/// Обробник команд протоколу: перевіряє права, викликає репозиторій і формує відповідь.
/// Не залежить від мережі, тому його можна тестувати окремо від TCP.
/// </summary>
public sealed class CommandDispatcher
{
    private readonly LibraryRepository _repository;
    private readonly Func<DateTime> _today;
    private readonly ConcurrentDictionary<string, UserInfo> _sessions = new();

    public CommandDispatcher(LibraryRepository repository, Func<DateTime>? today = null)
    {
        _repository = repository;
        _today = today ?? (() => DateTime.Today);
    }

    public int ActiveSessions => _sessions.Count;

    /// <summary>Повертає відповідь на запит; винятки перетворюються на відповідь із помилкою.</summary>
    public Response Handle(Request request)
    {
        try
        {
            return request.Command switch
            {
                Commands.Ping => Response.Success("pong"),
                Commands.Register => Register(request),
                Commands.Login => Login(request),
                Commands.Logout => Logout(request),
                Commands.Genres => Response.Success(_repository.Genres()),
                Commands.Search => Search(request),
                Commands.GetBook => GetBook(request),
                Commands.Order => CreateOrder(request),
                Commands.MyOrders => Response.Success(_repository.ReaderOrders(RequireUser(request).Id)),
                Commands.CancelOrder => CancelOrder(request),
                Commands.AllOrders => AllOrders(request),
                Commands.Issue => Issue(request),
                Commands.Return => Return(request),
                Commands.Stats => Response.Success(_repository.Stats()),
                _ => Response.Fail($"Невідома команда «{request.Command}»"),
            };
        }
        catch (LibraryException e)
        {
            return Response.Fail(e.Message);
        }
        catch (JsonException)
        {
            return Response.Fail("Некоректний формат даних запиту");
        }
    }

    private Response Register(Request request)
    {
        var data = request.PayloadAs<RegisterRequest>();
        var clean = data with { Login = data.Login.Trim(), FullName = data.FullName.Trim(), Email = data.Email.Trim() };
        string? error = Validation.CheckRegistration(clean);
        if (error is not null)
        {
            return Response.Fail(error);
        }

        int id = _repository.CreateUser(clean.Login, clean.Password, clean.FullName, clean.Email);
        _repository.LogEvent(clean.Login, "REGISTER", clean.FullName);
        return Response.Success(new IdRequest(id));
    }

    private Response Login(Request request)
    {
        var data = request.PayloadAs<LoginRequest>();
        var user = _repository.VerifyUser(data.Login.Trim(), data.Password);
        if (user is null)
        {
            _repository.LogEvent(data.Login, "LOGIN_FAILED");
            return Response.Fail("Невірний логін або пароль");
        }

        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        _sessions[token] = user;
        _repository.LogEvent(user.Login, "LOGIN", user.Role);
        return Response.Success(new LoginResult(token, user));
    }

    private Response Logout(Request request)
    {
        if (request.Token is not null && _sessions.TryRemove(request.Token, out var user))
        {
            _repository.LogEvent(user.Login, "LOGOUT");
        }

        return Response.Success();
    }

    private Response Search(Request request)
    {
        var query = request.PayloadAs<SearchQuery>();
        string? error = Validation.CheckSearch(query);
        return error is null ? Response.Success(_repository.Search(query)) : Response.Fail(error);
    }

    private Response GetBook(Request request)
    {
        var id = request.PayloadAs<IdRequest>().Id;
        var book = _repository.GetBook(id);
        return book is null ? Response.Fail($"Книгу №{id} не знайдено") : Response.Success(book);
    }

    private Response CreateOrder(Request request)
    {
        var user = RequireRole(request, Roles.Reader, "Замовляти книги можуть лише читачі");
        var data = request.PayloadAs<OrderRequest>();
        var order = _repository.CreateOrder(user.Id, data.BookId, data.PickupDate, _today());
        _repository.LogEvent(user.Login, "ORDER", $"№{order.Id}: {order.BookTitle}, отримання {order.PickupDate:dd.MM.yyyy}");
        return Response.Success(order);
    }

    private Response CancelOrder(Request request)
    {
        var user = RequireUser(request);
        var order = _repository.CancelOrder(request.PayloadAs<IdRequest>().Id, user.Id);
        _repository.LogEvent(user.Login, "CANCEL", $"№{order.Id}: {order.BookTitle}");
        return Response.Success(order);
    }

    private Response AllOrders(Request request)
    {
        RequireRole(request, Roles.Librarian, "Список усіх замовлень доступний лише бібліотекарю");
        return Response.Success(_repository.AllOrders());
    }

    private Response Issue(Request request)
    {
        var user = RequireRole(request, Roles.Librarian, "Видавати книги може лише бібліотекар");
        var order = _repository.IssueOrder(request.PayloadAs<IdRequest>().Id);
        _repository.LogEvent(user.Login, "ISSUE", $"№{order.Id}: {order.BookTitle} → {order.ReaderName}");
        return Response.Success(order);
    }

    private Response Return(Request request)
    {
        var user = RequireRole(request, Roles.Librarian, "Приймати повернення може лише бібліотекар");
        var order = _repository.ReturnOrder(request.PayloadAs<IdRequest>().Id);
        _repository.LogEvent(user.Login, "RETURN", $"№{order.Id}: {order.BookTitle} ← {order.ReaderName}");
        return Response.Success(order);
    }

    private UserInfo RequireUser(Request request) =>
        request.Token is not null && _sessions.TryGetValue(request.Token, out var user)
            ? user
            : throw new LibraryException("Потрібно увійти в систему");

    private UserInfo RequireRole(Request request, string role, string message)
    {
        var user = RequireUser(request);
        return user.Role == role ? user : throw new LibraryException(message);
    }
}
