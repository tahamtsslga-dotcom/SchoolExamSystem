using Panel.Core;
using Xunit;

// ===== v1.2.0: سرویس تونل ابری — بخش‌های خالص و مسیرهای غیرویندوز =====
public class TunnelServiceTests
{
    [Fact]
    public void MaskToken_ShowsOnlyEdges()
    {
        var t = TunnelService.MaskToken("cfut_Example0123456789abcdefghijTEST000000000000000fake");
        Assert.StartsWith("cfut_", t);
        Assert.EndsWith("fake", t);
        Assert.Contains("…", t);
        Assert.True(t.Length < 20);
        Assert.Equal("", TunnelService.MaskToken(""));
        Assert.Equal("…", TunnelService.MaskToken("short"));
    }

    [Fact]
    public void ClassifyLine_ConnectedErrorInfo()
    {
        Assert.Equal(TunnelLineKind.Connected,
            TunnelService.ClassifyLine("2025-01-01 Registered tunnel connection connIndex=0"));
        Assert.Equal(TunnelLineKind.Error, TunnelService.ClassifyLine("INF error=bad_token"));
        Assert.Equal(TunnelLineKind.Error, TunnelService.ClassifyLine("failed to authenticate"));
        Assert.Equal(TunnelLineKind.Info, TunnelService.ClassifyLine("Starting tunnel"));
        Assert.Equal(TunnelLineKind.Info, TunnelService.ClassifyLine(""));
    }

    [Fact]
    public void HandleLine_UpdatesStatusText()
    {
        var svc = new TunnelService();
        svc.HandleLine("Registered tunnel connection connIndex=1");
        Assert.Contains("متصل", svc.StatusText);
        svc.HandleLine("error connecting");
        Assert.Contains("خطای تونل", svc.StatusText);
    }

    [Fact]
    public async Task StartSaved_WithoutSavedToken_ShowsClearError()
    {
        // بدون provider — یعنی توکن ذخیره نشده
        var svc = new TunnelService();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.StartSavedAsync());
        Assert.Contains("توکن", ex.Message);
    }

    [Fact]
    public async Task StartSaved_OnNonWindows_DoesNotSpawnProcess()
    {
        // لینوکس/CI — provider خوانده می‌شود ولی پروسه‌ای ساخته نمی‌شود
        var providerCalled = false;
        var svc = new TunnelService(() => { providerCalled = true; return Task.FromResult<string?>("cfut_token_x"); });
        await svc.StartSavedAsync();
        Assert.True(providerCalled);
        Assert.False(svc.IsRunning);
        // پیام وضعیت بسته به پلتفرم: غیرویندوز «فقط روی ویندوز»، ویندوز بدون فایل cloudflared خطای اجرا
        if (!System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
            Assert.Contains("ویندوز", svc.StatusText);
        Assert.False(string.IsNullOrWhiteSpace(svc.StatusText));
    }

    [Fact]
    public async Task StartSaved_WithNullFromProvider_ClearError()
    {
        var svc = new TunnelService(() => Task.FromResult<string?>(null));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.StartSavedAsync());
        Assert.Contains("ذخیره نشده", ex.Message);
    }
}
