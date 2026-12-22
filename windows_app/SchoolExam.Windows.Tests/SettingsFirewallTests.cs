using Panel.Core;
using Panel.Core.ViewModels;
using Xunit;

// ===== وضعیت فایروال در تنظیمات پنل =====
public class SettingsFirewallTests
{
    private static SettingsViewModel MakeVm() => new(ApiClient.Create("http://127.0.0.1:1"));

    [Fact]
    public async Task CheckFirewall_ReflectsPlatformRuleState()
    {
        // هم روی لینوکس (قاعده فرضی فعال) و هم روی ویندوز CI (بدون قاعده) با سرویس هم‌نظر است
        var expected = FirewallService.RuleExists();
        var vm = MakeVm();
        await vm.CheckFirewallCommand.ExecuteAsync(null);
        Assert.Equal(expected, vm.FirewallOk);
        Assert.False(string.IsNullOrWhiteSpace(vm.FirewallStatus));
        Assert.Equal(expected, vm.FirewallStatus.Contains("فعال است"));
    }

    [Fact]
    public void CopyAddress_InvokesCallback_WithFullAddress()
    {
        string? copied = null;
        var vm = new SettingsViewModel(ApiClient.Create("http://127.0.0.1:1"), s => copied = s);
        typeof(SettingsViewModel).GetProperty("ServerIp")!.SetValue(vm, "192.168.1.10");
        vm.CopyAddressCommand.Execute(null);
        Assert.Equal("http://192.168.1.10:5000", copied);
    }
}
