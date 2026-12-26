using System.Collections.ObjectModel;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SchoolExam.Core.Dtos;

namespace Panel.Core.ViewModels;

// ===== ناوبری اصلی پنل =====
public enum PageKey
{
    Dashboard, Classes, Teachers, Students, Exams, Monitor, Reports, Grades, Settings, Backup
}

public partial class MainViewModel : ObservableObject
{
    public ApiClient Api { get; }
    public MonitorHubService Hub { get; }

    public ObservableCollection<PageItem> Pages { get; } = new()
    {
        new("داشبورد", PageKey.Dashboard, "▦"),
        new("کلاس‌ها", PageKey.Classes, "▧"),
        new("معلمان", PageKey.Teachers, "☖"),
        new("دانش‌آموزان", PageKey.Students, "☰"),
        new("آزمون‌ها", PageKey.Exams, "✎"),
        new("نظارت زنده", PageKey.Monitor, "◉"),
        new("گزارش‌ها", PageKey.Reports, "☰"),
        new("نمرات", PageKey.Grades, "٧"),
        new("تنظیمات", PageKey.Settings, "⚙"),
        new("پشتیبان‌گیری", PageKey.Backup, "⇪"),
    };

    [ObservableProperty] private PageItem? _currentPage = null;
    [ObservableProperty] private ObservableObject? _activeVm;
    [ObservableProperty] private bool _isLoggedIn;
    [ObservableProperty] private string _teacherName = "";
    [ObservableProperty] private string _hubState = "قطع";
    [ObservableProperty] private string _serverUrl = "http://127.0.0.1:5000";

    private readonly Func<PageKey, ObservableObject> _pageFactory;
    private readonly Dictionary<PageKey, ObservableObject> _pageCache = new();

    public LoginViewModel Login { get; }

    public MainViewModel(ApiClient api, MonitorHubService hub, Func<PageKey, ObservableObject> pageFactory)
    {
        Api = api;
        Hub = hub;
        Login = new LoginViewModel(api, this);
        _pageFactory = pageFactory;
        hub.StateChanged += s =>
        {
            HubState = s == HubConnectionState.Connected ? "متصل" :
                       s == HubConnectionState.Connecting ? "در حال اتصال…" : "قطع";
        };
    }

    public ObservableObject ResolvePage(PageKey key)
    {
        if (!_pageCache.TryGetValue(key, out var vm))
        {
            vm = _pageFactory(key);
            _pageCache[key] = vm;
        }
        return vm;
    }

    [RelayCommand]
    private void Navigate(PageKey key)
    {
        CurrentPage = Pages.First(p => p.Key == key);
        ActiveVm = ResolvePage(key);
    }
}

public record PageItem(string Title, PageKey Key, string Icon);

// ===== ورود معلم =====
public partial class LoginViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly MainViewModel _main;

    [ObservableProperty] private string _username = "";
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private string _error = "";
    [ObservableProperty] private bool _busy;

    public LoginViewModel(ApiClient api, MainViewModel main)
    {
        _api = api;
        _main = main;
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        Error = "";
        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(Password))
        {
            Error = "نام کاربری و رمز عبور را وارد کنید.";
            return;
        }
        Busy = true;
        try
        {
            var user = await _api.LoginAsync(Username.Trim(), Password);
            _main.TeacherName = user.FullName;
            _main.IsLoggedIn = true;
            _main.NavigateCommand.Execute(PageKey.Dashboard);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally { Busy = false; }
    }
}

// ===== داشبورد =====
public partial class DashboardViewModel : ObservableObject
{
    private readonly ApiClient _api;

    [ObservableProperty] private int _classCount;
    [ObservableProperty] private int _studentCount;
    [ObservableProperty] private int _examCount;
    [ObservableProperty] private int _activeExams;
    [ObservableProperty] private int _sessionsToday;
    [ObservableProperty] private bool _loading;

    public ObservableCollection<RecentExamRow> RecentExams { get; } = new();

    public DashboardViewModel(ApiClient api) => _api = api;

    public async Task LoadAsync()
    {
        Loading = true;
        try
        {
            var d = await _api.GetDashboardAsync();
            ClassCount = d.ClassCount;
            StudentCount = d.StudentCount;
            ExamCount = d.ExamCount;
            ActiveExams = d.ActiveExams;
            SessionsToday = d.SessionsToday;
            RecentExams.Clear();
            foreach (var e in d.RecentExams)
                RecentExams.Add(new RecentExamRow(e.Title, e.ClassName, StatusFa(e.Status), e.CreatedAtUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm")));
        }
        finally { Loading = false; }
    }

    private static string StatusFa(string s) => s switch
    {
        "Draft" => "پیش‌نویس",
        "Published" => "منتشرشده",
        "Active" => "در حال اجرا",
        "Ended" => "پایان‌یافته",
        _ => s
    };
}

public record RecentExamRow(string Title, string ClassName, string Status, string CreatedAt);

// ===== v1.3.0: دانش‌آموزان — ساخت حساب و ریست رمز فقط توسط معلم =====
public partial class StudentsViewModel : ObservableObject
{
    private readonly ApiClient _api;

    public ObservableCollection<UserDto> Students { get; } = new();
    [ObservableProperty] private UserDto? _selectedStudent;
    [ObservableProperty] private string _newFullName = "";
    [ObservableProperty] private string _newUsername = "";
    [ObservableProperty] private string _newPassword = "";
    [ObservableProperty] private string _resetPassword = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;

    public StudentsViewModel(ApiClient api) => _api = api;

    public async Task LoadAsync()
    {
        try
        {
            Students.Clear();
            SelectedStudent = null;
            foreach (var s in await _api.GetStudentsAsync()) Students.Add(s);
        }
        catch (Exception ex) { Message = "خطا در دریافت دانش‌آموزان: " + ex.Message; }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        Message = "";
        if (string.IsNullOrWhiteSpace(NewFullName) || string.IsNullOrWhiteSpace(NewUsername) || string.IsNullOrWhiteSpace(NewPassword))
        { Message = "همه فیلدها الزامی است."; return; }
        Busy = true;
        try
        {
            await _api.CreateStudentAsync(NewFullName.Trim(), NewUsername.Trim().ToLowerInvariant(), NewPassword);
            Message = $"حساب دانش‌آموز «{NewUsername.Trim()}» ساخته شد — نام کاربری و رمز را به دانش‌آموز بدهید.";
            NewFullName = NewUsername = NewPassword = "";
            await LoadAsync();
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task ResetAsync()
    {
        Message = "";
        if (SelectedStudent == null) { Message = "اول یک دانش‌آموز از فهرست انتخاب کنید."; return; }
        if (string.IsNullOrWhiteSpace(ResetPassword)) { Message = "رمز جدید را وارد کنید."; return; }
        Busy = true;
        try
        {
            await _api.ResetStudentPasswordAsync(SelectedStudent.Id, ResetPassword);
            Message = $"رمز «{SelectedStudent.Username}» بازنشانی شد.";
            ResetPassword = "";
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }
}

// ===== معلمان =====
public partial class TeachersViewModel : ObservableObject
{
    private readonly ApiClient _api;

    public ObservableCollection<UserDto> Teachers { get; } = new();
    [ObservableProperty] private string _newFullName = "";
    [ObservableProperty] private string _newUsername = "";
    [ObservableProperty] private string _newPassword = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;

    public TeachersViewModel(ApiClient api) => _api = api;

    public async Task LoadAsync()
    {
        try
        {
            Teachers.Clear();
            foreach (var t in await _api.GetTeachersAsync()) Teachers.Add(t);
        }
        catch (Exception ex) { Message = "خطا در دریافت معلمان: " + ex.Message; }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        Message = "";
        if (string.IsNullOrWhiteSpace(NewFullName) || string.IsNullOrWhiteSpace(NewUsername) || string.IsNullOrWhiteSpace(NewPassword))
        { Message = "همه فیلدها الزامی است."; return; }
        Busy = true;
        try
        {
            await _api.CreateTeacherAsync(NewFullName.Trim(), NewUsername.Trim().ToLowerInvariant(), NewPassword);
            NewFullName = NewUsername = NewPassword = "";
            Message = "حساب معلم ساخته شد.";
            await LoadAsync();
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }
}
