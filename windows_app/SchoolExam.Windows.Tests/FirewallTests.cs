using Panel.Core;
using Xunit;

// ===== سرویس فایروال — بخش‌های خالص و مسیرهای غیرویندوز =====
public class FirewallTests
{
    [Fact]
    public void AddRuleArgs_ContainsRuleNameAndPort()
    {
        var args = FirewallService.BuildAddRuleArgs();
        Assert.Contains(FirewallService.RuleName, args);
        Assert.Contains("5000", args);
        Assert.Contains("dir=in", args);
        Assert.Contains("protocol=TCP", args);
        Assert.Contains("action=allow", args);
    }

    [Fact]
    public void ShowRuleArgs_QuotedRuleName()
    {
        var args = FirewallService.BuildShowRuleArgs();
        Assert.Contains("\"SchoolExamSystem\"", args);
    }

    [Fact]
    public void ParseRuleExists_DetectsByName_RegardlessOfLocalizedMessages()
    {
        Assert.True(FirewallService.ParseRuleExists("Rule Name: SchoolExamSystem\r\nEnabled: Yes"));
        Assert.False(FirewallService.ParseRuleExists(""));
        // پیام فارسی/انگلیسی «یافت نشد» نباید قاعده‌ای غیرموجود را تأیید کند
        Assert.False(FirewallService.ParseRuleExists("هیچ قاعده‌ای مطابقت ندارد. No rules match the specified criteria."));
    }

    [Fact]
    public async Task EnsureRule_OnNonWindows_ReturnsAlreadyOk()
    {
        // فقط روی غیرویندوز معنا دارد؛ روی ویندوز واقعی (CI) netsh و UAC اجرا نمی‌شود
        if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)) return;
        var result = await FirewallService.EnsureRuleAsync();
        Assert.Equal(FirewallFixResult.AlreadyOk, result);
    }
}
