using System.Text.RegularExpressions;
using Library.Shared.Protocol;

namespace Library.Shared;

/// <summary>
/// Правила перевірки введених даних. Клієнт перевіряє їх до відправлення,
/// сервер — повторно, бо не довіряє даним з мережі.
/// </summary>
public static partial class Validation
{
    /// <summary>На скільки днів уперед можна замовити книгу.</summary>
    public const int MaxPickupDays = 14;

    public const int MinYear = 1450;

    public const int MaxYear = 2100;

    public static string? CheckLogin(string? login) =>
        string.IsNullOrWhiteSpace(login) ? "Введіть логін"
        : LoginRegex().IsMatch(login.Trim()) ? null
        : "Логін: 3–20 латинських літер, цифр або _";

    public static string? CheckPassword(string? password) =>
        string.IsNullOrEmpty(password) || password.Length < 6 ? "Пароль має містити щонайменше 6 символів" : null;

    public static string? CheckFullName(string? fullName) =>
        string.IsNullOrWhiteSpace(fullName) ? "Введіть прізвище, ім'я та по батькові"
        : fullName.Trim().Length > 100 ? "ПІБ задовге (до 100 символів)"
        : null;

    public static string? CheckEmail(string? email) =>
        string.IsNullOrWhiteSpace(email) ? "Введіть e-mail"
        : EmailRegex().IsMatch(email.Trim()) ? null
        : "Некоректний e-mail";

    public static string? CheckRegistration(RegisterRequest request) =>
        CheckLogin(request.Login)
        ?? CheckPassword(request.Password)
        ?? CheckFullName(request.FullName)
        ?? CheckEmail(request.Email);

    public static string? CheckPickupDate(DateTime date, DateTime today) =>
        date.Date < today.Date ? "Дата отримання не може бути в минулому"
        : date.Date > today.Date.AddDays(MaxPickupDays) ? $"Дата отримання — не пізніше ніж через {MaxPickupDays} днів"
        : null;

    public static string? CheckSearch(SearchQuery query)
    {
        if (query.YearFrom is < MinYear or > MaxYear || query.YearTo is < MinYear or > MaxYear)
        {
            return $"Рік видання має бути в межах {MinYear}–{MaxYear}";
        }

        return query.YearFrom > query.YearTo ? "Рік «від» більший за рік «до»" : null;
    }

    [GeneratedRegex("^[A-Za-z0-9_]{3,20}$")]
    private static partial Regex LoginRegex();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRegex();
}
