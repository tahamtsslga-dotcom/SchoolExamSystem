using Panel.Tests;
using Panel.Core;
using Xunit;

// ===== v1.2.0: کلاینت پنل برای تنظیمات تونل =====
public class TunnelApiTests
{
    [Fact]
    public async Task GetTunnelSettings_ParsesMaskedResponse()
    {
        var handler = new FakeServerHandler();
        handler.Map("/api/settings/tunnel", new
        {
            hasToken = true,
            tokenMasked = "cfut_…11af",
            publicHost = "exam.myschool.ir",
            autoStart = true
        });
        var api = new ApiClient(new System.Net.Http.HttpClient(handler) { BaseAddress = new Uri("http://test/") });

        var t = await api.GetTunnelSettingsAsync();

        Assert.True(t.HasToken);
        Assert.Equal("cfut_…11af", t.TokenMasked);
        Assert.Equal("exam.myschool.ir", t.PublicHost);
        Assert.True(t.AutoStart);
    }

    [Fact]
    public async Task UpdateTunnelSettings_HitsPutEndpoint_AndReturnsResult()
    {
        var handler = new FakeServerHandler();
        handler.Map("/api/settings/tunnel",
            new { hasToken = false, tokenMasked = "", publicHost = "x.y.ir", autoStart = false },
            method: "PUT");
        var api = new ApiClient(new System.Net.Http.HttpClient(handler) { BaseAddress = new Uri("http://test/") });

        var t = await api.UpdateTunnelSettingsAsync(null, "x.y.ir", false);

        Assert.Contains("PUT /api/settings/tunnel", handler.Calls);
        Assert.Equal("x.y.ir", t.PublicHost);
    }
}
