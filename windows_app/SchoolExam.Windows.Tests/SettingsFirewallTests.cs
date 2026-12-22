using Panel.Core;
using Panel.Core.ViewModels;
using Xunit;

// ===== وضعیت فایروال در تنظیمات پنل =====
public class SettingsFirewallTests
{
    private static SettingsViewModel MakeVm() => new(ApiClient.Create("http://127.0.0.1:1"));

    [Fact]
    public async Task CheckFirewall_OnNonWindows_ShowsOkStatus()
    {
        var vm = MakeVm();
        await vm.CheckFirewallCommand.ExecuteAsync(null);
        Assert.True(vm.FirewallOk);
        Assert.Contains("فعال است", vm.FirewallStatus);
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
