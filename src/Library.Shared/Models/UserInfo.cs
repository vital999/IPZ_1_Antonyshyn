namespace Library.Shared.Models;

/// <summary>Ролі користувачів системи.</summary>
public static class Roles
{
    public const string Reader = "reader";
    public const string Librarian = "librarian";
}

/// <summary>Відомості про користувача, які сервер повертає після входу (без пароля).</summary>
public sealed class UserInfo
{
    public int Id { get; set; }

    public string Login { get; set; } = "";

    public string FullName { get; set; } = "";

    public string Email { get; set; } = "";

    public string Role { get; set; } = Roles.Reader;
}

/// <summary>Зведення по фонду бібліотеки.</summary>
public sealed class LibraryStats
{
    public int Books { get; set; }

    public int Copies { get; set; }

    public int Available { get; set; }

    public int Readers { get; set; }

    public int ActiveOrders { get; set; }
}
