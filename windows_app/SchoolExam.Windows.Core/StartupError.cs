using System.IO;

namespace Panel.Core;

// ساخت متن دیالوگ خطای راه‌اندازی سرور — دسته‌بندی بر اساس نوع خطا (تست‌پذیر، بدون UI)
public static class StartupError
{
    public static string Describe(Exception ex, string dataDir, string logPath)
    {
        var head = "راه‌اندازی سرور ناموفق بود:\n" + ex.Message;
        var log = $"\n\nلاگ کامل: {logPath}";
        var msg = ex.Message;

        // SQLite Error 8 — دیتابیس/پوشه داده قابل نوشتن نیست
        if (msg.Contains("readonly database", StringComparison.OrdinalIgnoreCase))
            return head +
                $"\n\nدیتابیس قابل نوشتن نیست — مسیر داده:\n{dataDir}\n" +
                "معمولاً بار اول برنامه با Run as administrator اجرا شده و پوشهٔ داده با دسترسی مدیریتی قفل شده است.\n" +
                "راه‌حل:\n" +
                "۱) یک‌بار برنامه را با Run as administrator اجرا کنید و ببندید، سپس به‌صورت عادی اجرا کنید.\n" +
                "۲) یا روی پوشهٔ بالا راست‌کلیک → Properties → تیک ReadOnly را بردارید.\n" +
                "۳) یا پوشهٔ برنامه را در آنتی‌ویروس استثنا کنید." + log;

        // پورت اشغال
        if (ex is System.Net.Sockets.SocketException
            || msg.Contains("address already in use", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("EADDRINUSE", StringComparison.OrdinalIgnoreCase))
            return head +
                "\n\nپورت 5000 اشغال است — معمولاً یک نسخهٔ دیگر از برنامه باز است." +
                "\nآن را در Task Manager (فرآیند SchoolExam) خاتمه دهید و برنامه را دوباره اجرا کنید." + log;

        return head + log;
    }
}

// ثبت خطای راه‌اندازی در فایل لاگ — ابتدا در مسیر داده، در نبودِ دسترسی در %TEMP%
public static class StartupErrorLog
{
    public static string Write(Exception ex, string dataDir)
    {
        var primary = Path.Combine(dataDir, "startup-error.log");
        if (TryAppend(primary, ex)) return primary;
        var fallback = Path.Combine(Path.GetTempPath(), "SchoolExamSystem-startup-error.log");
        if (TryAppend(fallback, ex)) return fallback;
        return primary;
    }

    private static bool TryAppend(string path, Exception ex)
    {
        try
        {
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
            return true;
        }
        catch { return false; }
    }
}
