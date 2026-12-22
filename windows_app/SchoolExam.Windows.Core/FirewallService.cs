using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Panel.Core;

// v1.1.2: قاعدهٔ فایروال برای پورت ۵۰۰۰ — بدون آن، درخواست گوشی بی‌پاسخ می‌ماند
// و اپ موبایل «زمان اتصال به پایان رسید» نشان می‌دهد.
// netsh برای خواندن قاعده دسترسی مدیریتی نمی‌خواهد؛ برای افزودن UAC می‌پرسد.
public static class FirewallService
{
    public const string RuleName = "SchoolExamSystem";
    public const int ServerPort = 5000;

    public static string BuildShowRuleArgs() => $"advfirewall firewall show rule name=\"{RuleName}\"";
    public static string BuildAddRuleArgs() =>
        $"advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow protocol=TCP localport={ServerPort}";

    // نام قاعدهٔ تعریف‌شده در خروجی netsh یعنی قاعده موجود است
    // (پیام «یافت نشد» بسته به زبان ویندوز متنوع است و قابل اتکا نیست)
    public static bool ParseRuleExists(string output)
        => !string.IsNullOrEmpty(output) && output.Contains(RuleName, StringComparison.OrdinalIgnoreCase);

    public static bool RuleExists()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return true; // غیرویندوز — تست‌ها
        try
        {
            var (ok, output) = RunNetsh(BuildShowRuleArgs(), timeoutMs: 8000);
            return ok && ParseRuleExists(output);
        }
        catch { return false; }
    }

    // ۱) تلاش بی‌صدا (فقط با دسترسی مدیریتی جواب می‌دهد) ۲) درخواست ارتقا با UAC
    public static async Task<FirewallFixResult> EnsureRuleAsync()
    {
        if (RuleExists()) return FirewallFixResult.AlreadyOk;
        await Task.CompletedTask;

        var (silentOk, _) = RunNetsh(BuildAddRuleArgs(), timeoutMs: 8000);
        if (silentOk && RuleExists()) return FirewallFixResult.Added;

        if (TryAddElevated() && RuleExists()) return FirewallFixResult.AddedElevated;
        if (RuleExists()) return FirewallFixResult.UnknownVerifyManually;
        return FirewallFixResult.CancelledOrDenied;
    }

    private static bool TryAddElevated()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return false;
        try
        {
            var psi = new ProcessStartInfo("netsh", BuildAddRuleArgs())
            {
                UseShellExecute = true,
                Verb = "runas" // پرامپت UAC — کاربر «بله» بزند قاعده اضافه می‌شود
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            p.WaitForExit(20000);
            return true;
        }
        catch (System.ComponentModel.Win32Exception) { return false; } // کاربر UAC را لغو کرد
        catch { return false; }
    }

    private static (bool Ok, string Output) RunNetsh(string args, int timeoutMs)
    {
        try
        {
            var psi = new ProcessStartInfo("netsh", args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return (false, "");
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(timeoutMs);
            return (p.ExitCode == 0, output);
        }
        catch { return (false, ""); }
    }
}

public enum FirewallFixResult
{
    AlreadyOk,
    Added,
    AddedElevated,
    UnknownVerifyManually,
    CancelledOrDenied
}
