using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Panel.Core;
using Panel.Core.ViewModels;
using SchoolExam.Api.Startup;

namespace SchoolExam.App;

// نقطه ورود پنل — سرور ASP.NET Core درون همین فرآیند اجرا می‌شود
public partial class App : Application
{
    private IHost? _serverHost;

    // v1.2.0: تونل ابری — چرخهٔ حیات هم‌گام با پنل؛ با بستن پنل تونل هم بسته می‌شود
    public static TunnelService Tunnel { get; private set; } = null!;

    public static MainViewModel Shell { get; private set; } = null!;
    public static bool IsDarkTheme { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // ۱) راه‌اندازی سرور درون‌فرآیندی روی شبکه داخلی
        StartServer();

        // ۲) کلاینت پنل به همان سرور وصل می‌شود (مسیر یکسان با موبایل)
        var api = ApiClient.Create("http://127.0.0.1:5000");

        // v1.2.0: تونل ابری — توکن خام از تنظیمات درون‌فرآیندی سرور خوانده می‌شود
        Tunnel = new TunnelService(async () =>
        {
            using var scope = _serverHost!.Services.CreateScope();
            var settings = scope.ServiceProvider.GetRequiredService<SchoolExam.Core.Interfaces.ISettingsService>();
            return await settings.GetRawTunnelTokenAsync();
        });
        var hub = new MonitorHubService();

        Shell = new MainViewModel(api, hub, key => key switch
        {
            PageKey.Dashboard => new DashboardViewModel(api),
            PageKey.Classes => new ClassesViewModel(api, CopyToClipboard, SaveTextFile),
            PageKey.Teachers => new TeachersViewModel(api),
            PageKey.Students => new StudentsViewModel(api),
            PageKey.Exams => new ExamsViewModel(api, ConfirmAsync, PickFile),
            PageKey.Monitor => new MonitorViewModel(api, Shell),
            PageKey.Reports => new ReportsViewModel(api, SaveFile),
            PageKey.Grades => new GradesViewModel(api),
            PageKey.Settings => new SettingsViewModel(api, CopyToClipboard, Tunnel),
            PageKey.Backup => new BackupViewModel(api),
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        });

        var window = new MainWindow();
        MainWindow = window;
        window.Show();

        // v1.2.0: اگر تونل قبلاً تنظیم شده، خودکار شروع شود
        _ = AutoStartTunnelAsync();
    }

    private async Task AutoStartTunnelAsync()
    {
        try
        {
            using var scope = _serverHost!.Services.CreateScope();
            var settings = scope.ServiceProvider.GetRequiredService<SchoolExam.Core.Interfaces.ISettingsService>();
            SchoolExam.Core.Dtos.TunnelSettingsDto t = default!;
            // صبر تا آماده شدن دیتابیس (مهاجرت در Start)
            for (var i = 0; i < 60; i++)
            {
                try { t = await settings.GetTunnelSettingsAsync(); break; }
                catch { await Task.Delay(500); }
            }
            if (t is { AutoStart: true, HasToken: true })
            {
                await Tunnel.EnsureDownloadedAsync();
                await Tunnel.StartSavedAsync();
            }
        }
        catch { /* تونل اختیاری است — نباید راه‌اندازی پنل را بشکند */ }
    }

    private static async Task<bool> ConfirmAsync(string title, string message)
    {
        return MessageBox.Show(message, title, MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
    }

    private static void CopyToClipboard(string text)
    {
        try { System.Windows.Clipboard.SetText(text); } catch { /* کلیپ‌بورد گاهی قفل است */ }
    }

    private static string? SaveTextFile(string title, string suggestedName, string? filter)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Title = title, FileName = suggestedName, Filter = filter ?? "همه فایل‌ها|*.*" };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    private static string? PickFile(string filter)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = filter + "|همه فایل‌ها|*.*" };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    private static string? SaveFile(string title, string suggestedName, string? filter)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = title,
            FileName = suggestedName,
            Filter = filter ?? "همه فایل‌ها|*.*"
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    private void StartServer()
    {
        try
        {
            // v1.3.0: سرور فقط روی localhost می‌شنود — دسترسی بیرونی فقط از راه تونل ابری
            _serverHost = ServerHostFactory.CreateHost(urls: "http://127.0.0.1:5000");
            _ = System.Threading.Tasks.Task.Run(() =>
            {
                try { _serverHost.Start(); }
                catch (Exception ex) { ShowServerStartError(ex); }
            });
        }
        catch (Exception ex) { ShowServerStartError(ex); }
    }

    // v1.1.1: پیام دقیق بر اساس نوع خطا + ثبت لاگ کامل (نه hint عمومی پورت)
    private static void ShowServerStartError(Exception ex)
    {
        var dataDir = SchoolExam.Infrastructure.Persistence.ExamPaths.GetDataDir();
        var logPath = StartupErrorLog.Write(ex, dataDir);
        var text = StartupError.Describe(ex, dataDir, logPath);
        MessageBox.Show(text, "SchoolExamSystem", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    public static void SwitchTheme(bool dark)
    {
        IsDarkTheme = dark;
        var uri = new Uri(dark ? "Themes/Dark.xaml" : "Themes/Light.xaml", UriKind.Relative);
        var dict = new ResourceDictionary { Source = uri };
        Application.Current.Resources.MergedDictionaries[0] = dict;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { Tunnel?.Stop(); } catch { }
        try { _serverHost?.StopAsync(TimeSpan.FromSeconds(3)).Wait(TimeSpan.FromSeconds(5)); } catch { }
        base.OnExit(e);
    }
}
