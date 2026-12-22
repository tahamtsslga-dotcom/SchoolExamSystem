using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Panel.Core;

// v1.2.0: تونل ابری cloudflared — دسترسی دانش‌آموز از خارج از شبکهٔ مدرسه
// توکن از طریق متغیر محیطی TUNNEL_TOKEN پاس داده می‌شود تا در خط فرمان/Task Manager دیده نشود
public class TunnelService : IDisposable
{
    private readonly Func<Task<string?>>? _rawTokenProvider;
    private Process? _proc;
    private CancellationTokenSource? _pumpCts;

    public TunnelService(Func<Task<string?>>? rawTokenProvider = null) => _rawTokenProvider = rawTokenProvider;

    public static string ExePath
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SchoolExamSystem");
            return Path.Combine(dir, "cloudflared.exe");
        }
    }

    public const string DownloadUrl =
        "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe";
    private const long MinExeSize = 10_000_000; // بایت — فایل ناقص دانلود را رد می‌کند

    public bool IsRunning => _proc is { HasExited: false };
    public string StatusText { get; private set; } = "خاموش";
    public event Action? StatusChanged;

    // نمایش امن توکن در UI — فقط ابتدا و انتها
    public static string MaskToken(string t)
        => string.IsNullOrWhiteSpace(t) ? "" : t.Length <= 10 ? "…" : $"{t[..5]}…{t[^4..]}";

    // ---- بخش خالص: طبقه‌بندی خطوط خروجی cloudflared ----
    public static TunnelLineKind ClassifyLine(string line)
    {
        if (string.IsNullOrEmpty(line)) return TunnelLineKind.Info;
        if (line.Contains("Registered tunnel connection", StringComparison.OrdinalIgnoreCase)) return TunnelLineKind.Connected;
        if (line.Contains("error", StringComparison.OrdinalIgnoreCase)
            || line.Contains("failed", StringComparison.OrdinalIgnoreCase)
            || line.Contains("ERR_", StringComparison.OrdinalIgnoreCase)) return TunnelLineKind.Error;
        return TunnelLineKind.Info;
    }

    public async Task EnsureDownloadedAsync()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return; // غیرویندوز — تست‌ها
        if (File.Exists(ExePath) && new FileInfo(ExePath).Length > MinExeSize) return;
        Directory.CreateDirectory(Path.GetDirectoryName(ExePath)!);
        StatusText = "در حال دانلود cloudflared (~30MB)…";
        StatusChanged?.Invoke();
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        var bytes = await http.GetByteArrayAsync(DownloadUrl);
        if (bytes.Length < MinExeSize) throw new InvalidOperationException("دانلود cloudflared ناقص بود؛ اتصال اینترنت را بررسی کنید.");
        await File.WriteAllBytesAsync(ExePath, bytes);
        StatusText = "cloudflared دانلود شد";
        StatusChanged?.Invoke();
    }

    // شروع با توکن ذخیره‌شده در تنظیمات سرور — توکن خام از provider خوانده می‌شود
    public async Task StartSavedAsync()
    {
        if (IsRunning) return;
        var raw = _rawTokenProvider == null ? null : await _rawTokenProvider();
        if (string.IsNullOrWhiteSpace(raw)) throw new InvalidOperationException("توکن تونل ذخیره نشده است؛ اول در تنظیمات توکن را ذخیره کنید.");
        Start(raw);
    }

    public void Start(string token)
    {
        if (IsRunning) return;
        if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("توکن تونل خالی است.");
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            StatusText = "اجرای تونل فقط روی ویندوز پشتیبانی می‌شود";
            StatusChanged?.Invoke();
            return;
        }

        var psi = new ProcessStartInfo
        {
            FileName = ExePath,
            Arguments = "tunnel run",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(ExePath)!
        };
        // توکن فقط در محیط پروسه — نه در آرگومان‌ها که در Task Manager دیده می‌شوند
        psi.EnvironmentVariables["TUNNEL_TOKEN"] = token.Trim();

        try { _proc = Process.Start(psi); }
        catch (Exception ex)
        {
            // فایل cloudflared در دسترس نیست یا اجرا مسدود شد — خطا به وضعیت، نه پرتاب
            StatusText = "اجرای cloudflared ناموفق بود: " + ex.Message;
            StatusChanged?.Invoke();
            return;
        }
        StatusText = "در حال اتصال…";
        _pumpCts = new CancellationTokenSource();
        var ct = _pumpCts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                var so = PumpStreamAsync(_proc!.StandardOutput, ct);
                var se = PumpStreamAsync(_proc!.StandardError, ct);
                await Task.WhenAll(so, se);
            }
            catch { /* پروسه پایان یافته */ }
            if (!ct.IsCancellationRequested && _proc != null)
            {
                StatusText = $"پروسهٔ تونل پایان یافت (کد {(_proc.HasExited ? _proc.ExitCode : 0)}) — دوباره «شروع تونل» را بزنید";
                StatusChanged?.Invoke();
            }
        }, ct);
        StatusChanged?.Invoke();
    }

    private async Task PumpStreamAsync(StreamReader reader, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line == null) break;
            HandleLine(line);
        }
    }

    // خط خروجی cloudflared → وضعیت UI
    public void HandleLine(string line)
    {
        var kind = ClassifyLine(line);
        if (kind == TunnelLineKind.Connected)
            StatusText = "متصل شد ✓ — دانش‌آموزان از آدرس عمومی وصل می‌شوند";
        else if (kind == TunnelLineKind.Error)
        {
            var shortLine = line.Length > 220 ? line[..220] + "…" : line;
            StatusText = "خطای تونل: " + shortLine;
        }
        StatusChanged?.Invoke();
    }

    public void Stop()
    {
        _pumpCts?.Cancel();
        if (_proc != null && !_proc.HasExited)
        {
            try { _proc.Kill(entireProcessTree: true); } catch { /* قبلاً خارج شده */ }
        }
        try { _proc?.Dispose(); } catch { }
        _proc = null;
        StatusText = "خاموش";
        StatusChanged?.Invoke();
    }

    public void Dispose() => Stop();
}

public enum TunnelLineKind { Connected, Error, Info }
