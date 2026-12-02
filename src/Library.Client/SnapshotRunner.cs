using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Library.Client;

/// <summary>
/// Режим --snapshot: проходить типовий сценарій роботи з живим сервером і зберігає
/// знімок кожного вікна в PNG (для звітів і перевірки в CI). Вікна працюють через
/// ті самі методи, що й під час кліків користувача.
/// </summary>
public static class SnapshotRunner
{
    public static async Task<int> RunAsync(string directory)
    {
        Directory.CreateDirectory(directory);
        try
        {
            // ЛР2: вікно входу, помилка входу, реєстрація з перевіркою полів
            var login = new LoginWindow();
            login.Model.Login = "roman";
            await ShotAsync(login, directory, "01_login", close: false);
            login.Password = "wrong-pass";
            await login.TryLoginAsync();
            await ShotAsync(login, directory, "02_login_error");

            var register = new RegisterWindow();
            register.Model.FullName = "Коваленко Іван Петрович";
            register.Model.Email = "ivan.kovalenko@";
            register.Model.Login = "ivan_k";
            register.SetPasswords("secret1", "secret1");
            register.Show();
            await register.SubmitAsync();
            await ShotAsync(register, directory, "03_register_error", close: false);
            register.Model.Email = "ivan.kovalenko@gmail.com";
            register.Model.Error = null;
            await ShotAsync(register, directory, "04_register", close: false);
            Require(await register.SubmitAsync(), "реєстрація", register.Model.Error);
            register.Close();

            // ЛР2/ЛР4: головне вікно читача, пошук і фільтри
            await App.Api.LoginAsync("roman", "reader123");
            var main = new MainWindow();
            main.Show();
            await main.LoadAsync();
            main.SelectBook("Лісова пісня");
            await ShotAsync(main, directory, "05_main", close: false);

            main.Model.SearchText = "коцюбинський";
            await main.SearchAsync();
            main.SelectBook("Тіні забутих предків");
            await ShotAsync(main, directory, "06_search_author", close: false);

            main.Model.SearchText = "";
            main.Model.SelectedGenre = "Роман";
            main.Model.YearFrom = "1920";
            main.Model.YearTo = "1950";
            main.Model.OnlyAvailable = true;
            await main.SearchAsync();
            main.SelectBook("Тигролови");
            await ShotAsync(main, directory, "07_search_filters", close: false);

            main.Model.YearFrom = "19x0";
            await main.SearchAsync();
            await ShotAsync(main, directory, "08_search_error", close: false);

            main.Model.ResetFilters();
            await main.SearchAsync();
            main.SelectBook("Сад Гетсиманський");
            await ShotAsync(main, directory, "09_unavailable", close: false);

            // Замовлення книги
            var book = main.SelectBook("Лісова пісня") ?? throw new InvalidOperationException("Немає книги «Лісова пісня»");
            var order = new OrderDialog(book);
            order.Model.PickupDate = DateTime.Today.AddDays(30);
            order.Show();
            await order.SubmitAsync();
            await ShotAsync(order, directory, "10_order_error", close: false);
            order.Model.PickupDate = DateTime.Today.AddDays(3);
            order.Model.Error = null;
            await ShotAsync(order, directory, "11_order", close: false);
            Require(await order.SubmitAsync(), "замовлення", order.Model.Error);
            order.Close();
            var created = order.CreatedOrder!;

            await main.SearchAsync();
            main.SelectBook("Лісова пісня");
            main.Model.StatusText = $"Замовлення №{created.Id} на «{created.BookTitle}» оформлено; отримання {created.PickupDate:dd.MM.yyyy}";
            await ShotAsync(main, directory, "12_after_order", close: false);

            var mine = new MyOrdersWindow();
            mine.Show();
            await mine.LoadAsync();
            mine.Model.SelectedOrder = mine.Model.Orders.FirstOrDefault(o => o.Id == created.Id);
            await ShotAsync(mine, directory, "13_my_orders", close: false);
            mine.Model.SelectedOrder = mine.Model.Orders.FirstOrDefault(o => o.BookTitle == "Кобзар");
            Require(await mine.CancelSelectedAsync(), "скасування", mine.Model.StatusText);
            await ShotAsync(mine, directory, "14_cancelled");
            main.Close();

            // Бібліотекар: видача і повернення
            await App.Api.LogoutAsync();
            await App.Api.LoginAsync("librarian", "admin123");
            var librarian = new LibrarianWindow();
            librarian.Show();
            await librarian.LoadAsync();
            await ShotAsync(librarian, directory, "15_librarian", close: false);
            Require(await librarian.IssueAsync(created.Id), "видача", librarian.Model.StatusText);
            await ShotAsync(librarian, directory, "16_issued", close: false);
            librarian.Model.SelectedFilter = LibrarianViewModelFilters.Issued;
            int returned = librarian.Model.Orders.First(o => o.BookTitle == "Земля").Id;
            Require(await librarian.ReturnAsync(returned), "повернення", librarian.Model.StatusText);
            librarian.Model.SelectedFilter = LibrarianViewModelFilters.All;
            librarian.Model.SelectedOrder = librarian.Model.Orders.FirstOrDefault(o => o.Id == returned);
            await ShotAsync(librarian, directory, "17_returned", close: false);
            var adminMain = new MainWindow();
            adminMain.Show();
            await adminMain.LoadAsync();
            adminMain.SelectBook("Земля");
            await ShotAsync(adminMain, directory, "18_librarian_main");
            librarian.Close();

            // Гість
            await App.Api.LogoutAsync();
            var guest = new MainWindow();
            guest.Show();
            await guest.LoadAsync();
            guest.SelectBook("Кобзар");
            await ShotAsync(guest, directory, "19_guest");
            return 0;
        }
        catch (Exception e)
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "error.txt"), e.ToString());
            return 1;
        }
    }

    private static void Require(bool ok, string step, string? details)
    {
        if (!ok)
        {
            throw new InvalidOperationException($"Крок «{step}» не виконано: {details}");
        }
    }

    private static async Task ShotAsync(Window window, string directory, string name, bool close = true)
    {
        if (!window.IsVisible)
        {
            window.Show();
        }

        window.Activate();
        window.UpdateLayout();
        await Task.Delay(700);
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

        BitmapSource image = ScreenCapture.Capture(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        await using (var file = File.Create(Path.Combine(directory, name + ".png")))
        {
            encoder.Save(file);
        }

        if (close)
        {
            window.Close();
        }
    }
}

/// <summary>Короткі посилання на фільтри панелі бібліотекаря.</summary>
internal static class LibrarianViewModelFilters
{
    public static KeyValuePair<string, Shared.Models.OrderStatus?> All => ViewModels.LibrarianViewModel.Filters[0];

    public static KeyValuePair<string, Shared.Models.OrderStatus?> Issued => ViewModels.LibrarianViewModel.Filters[2];
}

/// <summary>Знімок вікна разом із рамкою (PrintWindow); запасний варіант — рендер вмісту WPF.</summary>
internal static class ScreenCapture
{
    private const uint RenderFullContent = 2;

    public static BitmapSource Capture(Window window)
    {
        try
        {
            var image = CaptureWithFrame(window);
            if (!IsBlank(image))
            {
                return image;
            }
        }
        catch (Exception e) when (e is ExternalException or InvalidOperationException or ArgumentException)
        {
            // перейти до запасного варіанта
        }

        return RenderContent(window);
    }

    private static BitmapSource CaptureWithFrame(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (!GetWindowRect(hwnd, out var rect))
        {
            throw new InvalidOperationException("GetWindowRect");
        }

        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr memory = CreateCompatibleDC(screen);
        IntPtr bitmap = CreateCompatibleBitmap(screen, width, height);
        IntPtr old = SelectObject(memory, bitmap);
        try
        {
            if (!PrintWindow(hwnd, memory, RenderFullContent))
            {
                throw new InvalidOperationException("PrintWindow");
            }

            SelectObject(memory, old);
            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    private static BitmapSource RenderContent(Window window)
    {
        var content = (FrameworkElement)window.Content;
        int width = Math.Max(1, (int)Math.Ceiling(content.ActualWidth));
        int height = Math.Max(1, (int)Math.Ceiling(content.ActualHeight));
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(window.Background ?? Brushes.White, null, new Rect(0, 0, width, height));
            context.DrawRectangle(new VisualBrush(content), null, new Rect(0, 0, width, height));
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static bool IsBlank(BitmapSource image)
    {
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int stride = converted.PixelWidth * 4;
        byte[] pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);
        int first = BitConverter.ToInt32(pixels, 0);
        for (int i = 0; i + 4 <= pixels.Length; i += 4 * 97)
        {
            if (BitConverter.ToInt32(pixels, i) != first)
            {
                return false;
            }
        }

        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect32 rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr hdc);
}
