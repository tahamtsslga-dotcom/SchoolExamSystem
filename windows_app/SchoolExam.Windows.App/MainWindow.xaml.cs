using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Panel.Core.ViewModels;
using SchoolExam.App.Views;

namespace SchoolExam.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = App.Shell;
        App.Shell.PropertyChanged += OnMainPropertyChanged;
        SyncLoginVisibility();
    }

    private void OnMainPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsLoggedIn))
            SyncLoginVisibility();
        if (e.PropertyName == nameof(MainViewModel.ActiveVm) && App.Shell.ActiveVm is not null)
        {
            OnPageLoaded(App.Shell.ActiveVm);
            HookMonitorRequest(App.Shell.ActiveVm);
        }
    }

    private ExamsViewModel? _examsVm;

    // دکمه «نظارت» در لیست آزمون‌ها → پرش به صفحه نظارت زنده با آزمون انتخابی
    private void HookMonitorRequest(object vm)
    {
        if (_examsVm != null) _examsVm.PropertyChanged -= OnExamsPropertyChanged;
        _examsVm = vm as ExamsViewModel;
        if (_examsVm != null) _examsVm.PropertyChanged += OnExamsPropertyChanged;
    }

    private void OnExamsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExamsViewModel.MonitorRequest) && _examsVm?.MonitorRequest != null)
        {
            App.Shell.NavigateCommand.Execute(PageKey.Monitor);
        }
    }

    private void SyncLoginVisibility()
    {
        LoginOverlay.Visibility = App.Shell.IsLoggedIn ? Visibility.Collapsed : Visibility.Visible;
        MainLayout.Visibility = App.Shell.IsLoggedIn ? Visibility.Visible : Visibility.Collapsed;
        if (!App.Shell.IsLoggedIn)
        {
            // پس از خروج، فرم ورود آماده می‌شود
            UserBox.Text = "";
            PassBox.Clear();
            LoginError.Text = "";
        }
    }

    // بارگذاری داده صفحه پس از ناوبری
    private static void OnPageLoaded(object vm)
    {
        switch (vm)
        {
            case DashboardViewModel d: _ = d.LoadAsync(); break;
            case ClassesViewModel c: _ = c.RefreshAsync(); break;
            case TeachersViewModel t: _ = t.LoadAsync(); break;
            case ExamsViewModel ex: _ = ex.RefreshAsync(); break;
            case MonitorViewModel m: _ = m.LoadAsync(); break;
            case ReportsViewModel r: _ = r.LoadAsync(); break;
            case GradesViewModel g: _ = g.LoadAsync(); break;
            case SettingsViewModel s: _ = s.LoadAsync(); break;
            case BackupViewModel b: _ = b.LoadAsync(); break;
        }
    }

    private void OnLoginClick(object sender, RoutedEventArgs e)
    {
        var login = App.Shell.Login;
        login.Username = UserBox.Text;
        login.Password = PassBox.Password;
        _ = login.LoginCommand.ExecuteAsync(null);
    }

    private void OnToggleTheme(object sender, RoutedEventArgs e)
    {
        App.SwitchTheme(!App.IsDarkTheme);
    }

    private void OnLogout(object sender, RoutedEventArgs e)
    {
        App.Shell.IsLoggedIn = false;
        App.Shell.ActiveVm = null;
    }
}

// تبدیل بایت‌های JPEG به ImageSource برای کاشی‌های مانیتورینگ
public class BytesToImageConverter : System.Windows.Data.IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        if (value is not byte[] bytes || bytes.Length == 0) return null;
        try
        {
            var image = new BitmapImage();
            using var ms = new MemoryStream(bytes);
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = ms;
            image.EndInit();
            image.Freeze(); // تردهای UI موازی امن می‌شوند
            return image;
        }
        catch
        {
            return null;
        }
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}
