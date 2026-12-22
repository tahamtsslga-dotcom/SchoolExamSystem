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
    [ObservableProperty] private string _firewallStatus = "";
    [ObservableProperty] private bool _firewallOk = true;

    // v1.2.0: تونل ابری
    [ObservableProperty] private string _tunnelHostBox = "";
    [ObservableProperty] private string _tunnelTokenBox = "";
    [ObservableProperty] private string _tunnelTokenInfo = "";
    [ObservableProperty] private bool _tunnelAutoStart;
    [ObservableProperty] private string _tunnelStatus = "";
    [ObservableProperty] private bool _tunnelBusy;

    public string RemoteAddress => string.IsNullOrWhiteSpace(TunnelHostBox)
        ? "" : $"https://{TunnelHostBox.Trim()}";
    public bool HasRemoteAddress => !string.IsNullOrWhiteSpace(RemoteAddress);
    partial void OnTunnelHostBoxChanged(string value)
    {
        OnPropertyChanged(nameof(RemoteAddress));
        OnPropertyChanged(nameof(HasRemoteAddress));
    }

    private readonly Action<string>? _copyToClipboard;
    private readonly TunnelService? _tunnel;

    // آدرس اتصال گوشی‌ها — مستقیماً از تنظیمات سرور خوانده می‌شود
    public string ClientAddress => $"http://{ServerIp}:{Port}";

    public SettingsViewModel(ApiClient api, Action<string>? copyToClipboard = null, TunnelService? tunnel = null)
    {
        _api = api;
        _copyToClipboard = copyToClipboard;
        _tunnel = tunnel;
        if (_tunnel != null)
        {
            _tunnel.StatusChanged += () => TunnelStatus = _tunnel.StatusText;
            TunnelStatus = _tunnel.StatusText;
        }
    }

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
        await CheckFirewallAsync();
        await LoadTunnelAsync();
    }

    // v1.2.0: بارگذاری تنظیمات تونل (توکن ماسک‌شده)
    private async Task LoadTunnelAsync()
    {
        try
        {
            var t = await _api.GetTunnelSettingsAsync();
            TunnelHostBox = t.PublicHost;
            TunnelAutoStart = t.AutoStart;
            TunnelTokenInfo = t.HasToken ? $"توکن ذخیره‌شده: {t.TokenMasked}" : "توکن ذخیره نشده — از داشبورد Cloudflare کپی کنید";
        }
        catch { TunnelTokenInfo = "تنظیمات تونل خوانده نشد"; }
        OnPropertyChanged(nameof(RemoteAddress));
        OnPropertyChanged(nameof(HasRemoteAddress));
    }

    [RelayCommand]
    private async Task SaveTunnelAsync()
    {
        TunnelBusy = true;
        try
        {
            var t = await _api.UpdateTunnelSettingsAsync(
                string.IsNullOrWhiteSpace(TunnelTokenBox) ? null : TunnelTokenBox.Trim(),
                string.IsNullOrWhiteSpace(TunnelHostBox) ? null : TunnelHostBox.Trim(),
                TunnelAutoStart);
            TunnelTokenInfo = t.HasToken ? $"توکن ذخیره‌شده: {t.TokenMasked}" : "توکن ذخیره نشده";
            TunnelTokenBox = "";
            Message = "تنظیمات تونل ذخیره شد.";
            OnPropertyChanged(nameof(RemoteAddress));
            OnPropertyChanged(nameof(HasRemoteAddress));
        }
        catch (Exception ex) { Message = "خطا در ذخیرهٔ تونل: " + ex.Message; }
        finally { TunnelBusy = false; }
    }

    [RelayCommand]
    private async Task StartTunnelAsync()
    {
        if (_tunnel == null) { TunnelStatus = "سرویس تونل در دسترس نیست"; return; }
        TunnelBusy = true;
        try
        {
            await _tunnel.EnsureDownloadedAsync();
            await _tunnel.StartSavedAsync();
            TunnelStatus = _tunnel.StatusText;
        }
        catch (Exception ex) { TunnelStatus = "خطا: " + ex.Message; }
        finally { TunnelBusy = false; }
    }

    [RelayCommand]
    private void StopTunnel()
    {
        _tunnel?.Stop();
        TunnelStatus = _tunnel?.StatusText ?? "خاموش";
    }

    [RelayCommand]
    private void CopyRemoteAddress()
    {
        if (string.IsNullOrEmpty(RemoteAddress)) return;
        try { _copyToClipboard?.Invoke(RemoteAddress); Message = "آدرس عمومی کپی شد: " + RemoteAddress; }
        catch { /* کلیپ‌بورد گاهی قفل است */ }
    }

    // v1.1.2: وضعیت قاعدهٔ فایروال — رایج‌ترین علت تایم‌اوت گوشی
    [RelayCommand]
    private Task CheckFirewallAsync()
    {
        var ok = FirewallService.RuleExists();
        FirewallOk = ok;
        FirewallStatus = ok
            ? "فایروال: قاعدهٔ دسترسی موبایل فعال است ✓"
            : "فایروال: قاعدهٔ پورت ۵۰۰۰ یافت نشد — گوشی‌ها «زمان اتصال به پایان رسید» می‌گیرند. دکمهٔ «رفع مشکل فایروال» را بزنید.";
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task FixFirewallAsync()
    {
        Busy = true;
        try
        {
            var r = await FirewallService.EnsureRuleAsync();
            FirewallOk = r is FirewallFixResult.AlreadyOk or FirewallFixResult.Added or FirewallFixResult.AddedElevated;
            FirewallStatus = r switch
            {
                FirewallFixResult.AlreadyOk => "فایروال از قبل درست بود ✓",
                FirewallFixResult.Added => "قاعدهٔ فایروال اضافه شد — از گوشی دوباره وارد شوید ✓",
                FirewallFixResult.AddedElevated => "قاعدهٔ فایروال (با اجازهٔ UAC) اضافه شد — از گوشی دوباره وارد شوید ✓",
                FirewallFixResult.UnknownVerifyManually => "دستور اجرا شد؛ وضعیت فایروال را دوباره بررسی کنید",
                _ => "تغییر فایروال انجام نشد (لغو پنجرهٔ UAC). یک‌بار برنامه را با Run as administrator اجرا کنید و دوباره تلاش کنید."
            };
        }
        catch (Exception ex) { FirewallStatus = "خطا در تغییر فایروال: " + ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private void CopyAddress()
    {
        try
        {
            _copyToClipboard?.Invoke(ClientAddress);
            Message = "آدرس کپی شد: " + ClientAddress;
        }
        catch { /* کلیپ‌بورد گاهی قفل است */ }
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
