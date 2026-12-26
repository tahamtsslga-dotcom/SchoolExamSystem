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
            // v1.3.0: سرور فقط localhost می‌شنود — IP شبکه نمایش داده نمی‌شود
            ServerIp: "127.0.0.1",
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

    // ===== v1.2.0: تونل ابری =====
    public async Task<TunnelSettingsDto> GetTunnelSettingsAsync()
    {
        var token = await GetStrAsync("tunnel_token", "");
        var host = await GetStrAsync("tunnel_host", "");
        var auto = await GetIntAsync("tunnel_autostart", 0);
        return new TunnelSettingsDto(!string.IsNullOrWhiteSpace(token), MaskToken(token), host, auto == 1);
    }

    public async Task UpdateTunnelSettingsAsync(UpdateTunnelSettingsRequest req)
    {
        if (req.Token != null) await UpsertAsync("tunnel_token", req.Token.Trim());
        if (req.PublicHost != null) await UpsertAsync("tunnel_host", req.PublicHost.Trim());
        if (req.AutoStart != null) await UpsertAsync("tunnel_autostart", req.AutoStart.Value ? "1" : "0");
        _log.LogInformation("تنظیمات تونل ابری به‌روزرسانی شد");
    }

    public async Task<string?> GetRawTunnelTokenAsync()
    {
        var t = await GetStrAsync("tunnel_token", "");
        return string.IsNullOrWhiteSpace(t) ? null : t;
    }

    public static string MaskToken(string t)
        => string.IsNullOrWhiteSpace(t) ? "" : t.Length <= 10 ? "…" : $"{t[..5]}…{t[^4..]}";

    private async Task<string> GetStrAsync(string key, string def)
    {
        var s = await _db.Settings.FirstOrDefaultAsync(x => x.Key == key);
        return s?.Value ?? def;
    }

    private async Task UpsertAsync(string key, string value)
    {
        var s = await _db.Settings.FirstOrDefaultAsync(x => x.Key == key);
        if (s == null) _db.Settings.Add(new Core.Domain.AppSetting { Key = key, Value = value });
        else s.Value = value;
        await _db.SaveChangesAsync();
    }
}

// تشخیص IP محلی برای نمایش در پنل — دانش‌آموزان باید به همین آدرس وصل شوند.
// v1.1.2: آداپتورهای مجازی (WSL/Hyper-V/Docker/VPN/...) حذف و آداپتور دارای
// Gateway ترجیح داده می‌شود؛ انتخاب قبلی بر اساس مرتب‌سازی رشته‌ای گاهی IP
// غیرقابل‌دسترس (مثل vEthernet) نمایش می‌داد و گوشی تایم‌اوت می‌گرفت.
public static class ServerIpDetector
{
    private static readonly System.Text.RegularExpressions.Regex VirtualAdapterPattern =
        new("WSL|vEthernet|Hyper-V|VirtualBox|VMware|Docker|Loopback|TAP|TUN|VPN|Virtual|PangP|EasyTether",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    public static string GetPrimaryLanIp()
    {
        try
        {
            var candidates = new List<(string Ip, string Adapter, bool HasGateway)>();
            foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up) continue;
                if (n.NetworkInterfaceType == NetworkInterfaceType.Loopback
                    || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                var desc = n.Name + " " + n.Description;
                if (VirtualAdapterPattern.IsMatch(desc)) continue;
                var props = n.GetIPProperties();
                var hasGateway = props.GatewayAddresses.Count > 0;
                foreach (var a in props.UnicastAddresses)
                    if (a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                        candidates.Add((a.Address.ToString(), desc, hasGateway));
            }
            return PickBestLanIp(candidates);
        }
        catch
        {
            return "127.0.0.1";
        }
    }

    // انتخاب بهترین IP از فهرست کاندیدها — خالص و تست‌پذیر
    // اولویت: دارای Gateway > پیشوند خانگی (192.168 > 10 > 172.16-31) > عددی کوچکتر
    public static string PickBestLanIp(IEnumerable<(string Ip, string Adapter, bool HasGateway)> candidates)
    {
        bool IsPrivate(string ip) =>
            ip.StartsWith("192.168.") || ip.StartsWith("10.")
            || (ip.StartsWith("172.") && int.TryParse(ip.Split('.')[1], out var o) && o >= 16 && o <= 31);

        static int[] Octets(string ip) => ip.Split('.').Select(int.Parse).ToArray();

        var best = candidates
            .Where(c => IsPrivate(c.Ip) && !c.Ip.StartsWith("169.254."))
            .OrderByDescending(c => c.HasGateway ? 1 : 0)
            .ThenByDescending(c => c.Ip.StartsWith("192.168.") ? 3 : c.Ip.StartsWith("10.") ? 2 : 1)
            .ThenBy(c => Octets(c.Ip), System.Collections.Generic.Comparer<int[]>.Create((a, b) =>
            {
                for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
                    if (a[i] != b[i]) return a[i].CompareTo(b[i]);
                return a.Length.CompareTo(b.Length);
            }))
            .Select(c => c.Ip)
            .FirstOrDefault();
        return best ?? "127.0.0.1";
    }
}
