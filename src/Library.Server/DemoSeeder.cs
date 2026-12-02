using Library.Shared.Models;

namespace Library.Server;

/// <summary>Заповнює порожню БД даними для демонстрації роботи системи.</summary>
public static class DemoSeeder
{
    public const string ReaderPassword = "reader123";
    public const string LibrarianPassword = "admin123";

    private static readonly (string Title, string Author, string Genre, int Year, string Isbn, int Copies, string Description)[] Catalog =
    {
        ("Кобзар", "Тарас Шевченко", "Поезія", 1840, "978-966-03-4561-0", 5, "Збірка поетичних творів, з якої почалася нова українська література."),
        ("Лісова пісня", "Леся Українка", "Драма", 1911, "978-966-03-4562-7", 4, "Драма-феєрія про кохання Мавки й Лукаша та зіткнення світу природи і людей."),
        ("Тигролови", "Іван Багряний", "Роман", 1944, "978-966-03-4563-4", 3, "Пригодницький роман про втечу Григорія Многогрішного з ешелону на Далекому Сході."),
        ("Сад Гетсиманський", "Іван Багряний", "Роман", 1950, "978-966-03-4564-1", 2, "Автобіографічний роман про слідство і в'язниці НКВС."),
        ("Intermezzo", "Михайло Коцюбинський", "Новела", 1908, "978-966-03-4565-8", 3, "Психологічна новела про втомленого митця, що відновлює сили серед природи."),
        ("Тіні забутих предків", "Михайло Коцюбинський", "Повість", 1911, "978-966-03-4566-5", 4, "Повість про кохання Івана й Марічки на тлі гуцульських звичаїв і вірувань."),
        ("Захар Беркут", "Іван Франко", "Повість", 1883, "978-966-03-4567-2", 3, "Історична повість про оборону Тухольської громади від монголів."),
        ("Украдене щастя", "Іван Франко", "Драма", 1894, "978-966-03-4568-9", 2, "Соціально-психологічна драма з життя галицького села."),
        ("Земля", "Ольга Кобилянська", "Роман", 1902, "978-966-03-4569-6", 2, "Роман про владу землі над людиною і братовбивство в буковинській родині."),
        ("Місто", "Валер'ян Підмогильний", "Роман", 1928, "978-966-03-4570-2", 3, "Урбаністичний роман про сільського юнака Степана Радченка в Києві."),
        ("Майстер корабля", "Юрій Яновський", "Роман", 1928, "978-966-03-4571-9", 1, "Роман-спогад про зйомки фільму й будівництво вітрильника."),
        ("Вершники", "Юрій Яновський", "Роман", 1935, "978-966-03-4572-6", 2, "Роман у новелах про громадянську війну в Україні."),
        ("Сонячна машина", "Володимир Винниченко", "Фантастика", 1928, "978-966-03-4573-3", 2, "Утопічний роман про винахід, що звільняє людство від потреби в праці."),
        ("Історія України-Руси", "Михайло Грушевський", "Історія", 1898, "978-966-03-4574-0", 2, "Фундаментальна праця з історії України від найдавніших часів."),
        ("Інтернат", "Сергій Жадан", "Роман", 2017, "978-966-03-4575-7", 3, "Роман про три дні вчителя Паші, який забирає небожа з інтернату під час війни."),
        ("Мій дід танцював краще за всіх", "Катерина Бабкіна", "Роман", 2021, "978-966-03-4576-4", 2, "Сімейна сага про кілька поколінь однієї родини."),
    };

    /// <summary>Повертає true, якщо дані додано (БД була порожня).</summary>
    public static bool SeedIfEmpty(LibraryRepository repository, DateTime today)
    {
        if (repository.Stats().Books > 0)
        {
            return false;
        }

        repository.CreateUser("librarian", LibrarianPassword, "Бойко Ірина Степанівна", "library@lpnu.ua", Roles.Librarian);
        int roman = repository.CreateUser("roman", ReaderPassword, "Антонишин Роман Андрійович", "roman.antonyshyn@lpnu.ua");
        int olena = repository.CreateUser("olena", ReaderPassword, "Коваль Олена Ігорівна", "olena.koval@gmail.com");
        int petro = repository.CreateUser("petro", ReaderPassword, "Мельник Петро Васильович", "petro.melnyk@ukr.net");

        var ids = new Dictionary<string, int>();
        foreach (var item in Catalog)
        {
            ids[item.Title] = repository.AddBook(new Book
            {
                Title = item.Title,
                Author = item.Author,
                Genre = item.Genre,
                Year = item.Year,
                Isbn = item.Isbn,
                TotalCopies = item.Copies,
                Description = item.Description,
            });
        }

        Order Pending(int reader, string title, int days) => repository.CreateOrder(reader, ids[title], today.AddDays(days), today);
        Order Issued(int reader, string title) => repository.IssueOrder(Pending(reader, title, 0).Id);

        Pending(roman, "Кобзар", 2);
        Issued(roman, "Тіні забутих предків");
        repository.ReturnOrder(Issued(roman, "Земля").Id);
        repository.CancelOrder(Pending(roman, "Місто", 5).Id, roman);
        Issued(olena, "Кобзар");
        Issued(olena, "Сад Гетсиманський");
        Issued(olena, "Земля");
        Pending(olena, "Тіні забутих предків", 1);
        Issued(petro, "Сад Гетсиманський");
        Issued(petro, "Тигролови");
        Pending(petro, "Тіні забутих предків", 3);
        Pending(petro, "Інтернат", 4);
        repository.LogEvent(null, "SEED", "демонстраційні дані");
        return true;
    }
}
