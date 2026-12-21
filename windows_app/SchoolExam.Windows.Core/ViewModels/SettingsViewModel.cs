using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SchoolExam.Core.Dtos;

namespace Panel.Core.ViewModels;

// ===== تنظیمات شبکه و سرور =====
public partial class SettingsViewModel : ObservableObject
{
    private readonly ApiClient _api;

    [ObservableProperty] private string _serverIp = "—";
    [ObservableProperty] private int _port = 5000;
    [ObservableProperty] private string _clockThresholdText = "90";
    [ObservableProperty] private string _heartbeatTimeoutText = "15";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;

    // آدرس اتصال گوشی‌ها — مستقیماً از تنظیمات سرور خوانده می‌شود
    public string ClientAddress => $"http://{ServerIp}:{Port}";

    public SettingsViewModel(ApiClient api) => _api = api;

    public async Task LoadAsync()
    {
        try
        {
            var s = await _api.GetServerSettingsAsync();
            ServerIp = s.ServerIp;
            Port = s.Port;
            ClockThresholdText = s.ClockAnomalyThresholdSeconds.ToString();
            HeartbeatTimeoutText = s.HeartbeatTimeoutSeconds.ToString();
            OnPropertyChanged(nameof(ClientAddress));
        }
        catch (Exception ex) { Message = "خطا: " + ex.Message; }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (!int.TryParse(ClockThresholdText, out var ca) || !int.TryParse(HeartbeatTimeoutText, out var hb))
        { Message = "مقادیر عددی نامعتبر است."; return; }
        Busy = true;
        try
        {
            await _api.UpdateServerSettingsAsync(ca, hb);
            await LoadAsync();
            Message = "تنظیمات ذخیره شد.";
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }
}

// ===== پشتیبان‌گیری =====
public partial class BackupViewModel : ObservableObject
{
    private readonly ApiClient _api;

    public ObservableCollection<BackupRow> Backups { get; } = new();
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;

    public BackupViewModel(ApiClient api) => _api = api;

    public async Task LoadAsync()
    {
        try
        {
            Backups.Clear();
            foreach (var b in await _api.ListBackupsAsync())
                Backups.Add(new BackupRow(b.Name, FormatSize(b.Size), b.CreatedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss")));
        }
        catch (Exception ex) { Message = "خطا: " + ex.Message; }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        Busy = true;
        try
        {
            var (name, size) = await _api.CreateBackupAsync();
            Message = $"پشتیبان ساخته شد: {name} ({FormatSize(size)})";
            await LoadAsync();
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }

    private static string FormatSize(long b) =>
        b > 1024 * 1024 ? $"{b / 1024 / 1024.0:F1} MB" : $"{b / 1024.0:F1} KB";
}

public record BackupRow(string Name, string Size, string CreatedAt);
