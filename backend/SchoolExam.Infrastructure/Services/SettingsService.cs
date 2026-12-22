using System.Net.NetworkInformation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SchoolExam.Core.Dtos;
using SchoolExam.Infrastructure.Persistence;
using SchoolExam.Core.Interfaces;

namespace SchoolExam.Infrastructure.Services;

public class SettingsService : ISettingsService
{
    private readonly AppDbContext _db;
    private readonly ILogger<SettingsService> _log;
    private readonly string _jwtSecret;

    public SettingsService(AppDbContext db, ILogger<SettingsService> log, JwtSecret jwtSecret)
    {
        _db = db;
        _log = log;
        // v1.1.1: کلید JWT یک‌بار در راه‌اندازی خوانده و Singleton تزریق می‌شود —
        // خواندن فایل در هر درخواست باعث ناهماهنگی با کلید اعتبارسنجی می‌شد
        _jwtSecret = jwtSecret.Value;
    }

    public Task<string> GetOrCreateJwtSecretAsync() => Task.FromResult(_jwtSecret);

    private async Task<int> GetIntAsync(string key, int def)
    {
        var s = await _db.Settings.FirstOrDefaultAsync(x => x.Key == key);
        return s != null && int.TryParse(s.Value, out var v) ? v : def;
    }

    public Task<int> GetClockAnomalyThresholdAsync() => GetIntAsync("clock_anomaly_threshold_seconds", 90);
    public Task<int> GetHeartbeatTimeoutAsync() => GetIntAsync("heartbeat_timeout_seconds", 15);

    public async Task<ServerSettingsDto> GetServerSettingsAsync()
    {
        return new ServerSettingsDto(
            ServerIp: ServerIpDetector.GetPrimaryLanIp(),
            Port: await GetIntAsync("port", 5000),
            ClockAnomalyThresholdSeconds: await GetClockAnomalyThresholdAsync(),
            HeartbeatTimeoutSeconds: await GetHeartbeatTimeoutAsync());
    }

    public async Task UpdateServerSettingsAsync(UpdateServerSettingsRequest req)
    {
        if (req.ClockAnomalyThresholdSeconds is { } ca)
        {
            if (ca < 5 || ca > 3600) throw new ValidationException("آستانه تشخیص ساعت باید بین ۵ تا ۳۶۰۰ ثانیه باشد.");
            await UpsertAsync("clock_anomaly_threshold_seconds", ca.ToString());
        }
        if (req.HeartbeatTimeoutSeconds is { } hb)
        {
            if (hb < 3 || hb > 300) throw new ValidationException("مهلت ضربان باید بین ۳ تا ۳۰۰ ثانیه باشد.");
            await UpsertAsync("heartbeat_timeout_seconds", hb.ToString());
        }
        _log.LogInformation("تنظیمات سرور به‌روزرسانی شد");
    }

    private async Task UpsertAsync(string key, string value)
    {
        var s = await _db.Settings.FirstOrDefaultAsync(x => x.Key == key);
        if (s == null) _db.Settings.Add(new Core.Domain.AppSetting { Key = key, Value = value });
        else s.Value = value;
        await _db.SaveChangesAsync();
    }
}

// تشخیص IP محلی برای نمایش در پنل — دانش‌آموزان باید به همین آدرس وصل شوند
public static class ServerIpDetector
{
    public static string GetPrimaryLanIp()
    {
        try
        {
            var candidates = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                         && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                         && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => a.Address)
                .Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                .Select(a => a.ToString())
                .Where(ip => ip.StartsWith("192.168.") || ip.StartsWith("10.") || ip.StartsWith("172."))
                .OrderBy(ip => ip)
                .ToList();
            return candidates.FirstOrDefault() ?? "127.0.0.1";
        }
        catch
        {
            return "127.0.0.1";
        }
    }
}
