using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SchoolExam.Core.Dtos;
using SchoolExam.Core.Interfaces;
using SchoolExam.Infrastructure.Persistence;
using SchoolExam.Infrastructure.Services;
using Xunit;

// ===== v1.2.0: تنظیمات تونل ابری =====
public class TunnelSettingsTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly SettingsService _settings;

    public TunnelSettingsTests()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        _db.Database.EnsureCreated();
        _settings = new SettingsService(_db,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SettingsService>.Instance,
            new JwtSecret(Convert.ToBase64String(new byte[64])));
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task DefaultState_NoToken_NoHost()
    {
        var t = await _settings.GetTunnelSettingsAsync();
        Assert.False(t.HasToken);
        Assert.Equal("", t.TokenMasked);
        Assert.Equal("", t.PublicHost);
        Assert.False(t.AutoStart);
    }

    [Fact]
    public async Task Upsert_TokenAndHost_ArePersisted()
    {
        await _settings.UpdateTunnelSettingsAsync(new UpdateTunnelSettingsRequest(
            Token: "cfut_Example0123456789abcdefghijTEST000000000000000fake",
            PublicHost: "exam.myschool.ir", AutoStart: true));

        var t = await _settings.GetTunnelSettingsAsync();
        Assert.True(t.HasToken);
        Assert.Equal("exam.myschool.ir", t.PublicHost);
        Assert.True(t.AutoStart);

        // ماسک: ابتدا و انتهای توکن، نه کل آن
        Assert.StartsWith("cfut_", t.TokenMasked);
        Assert.EndsWith("fake", t.TokenMasked);
        Assert.Contains("…", t.TokenMasked);
        Assert.True(t.TokenMasked.Length < 20);
        Assert.DoesNotContain("0123456789abcdefgh", t.TokenMasked); // وسط توکن هرگز نمایش داده نمی‌شود

        // توکن خام فقط برای خود سرور
        var raw = await _settings.GetRawTunnelTokenAsync();
        Assert.NotNull(raw);
        Assert.StartsWith("cfut_Example0", raw);
    }

    [Fact]
    public async Task Update_NullFields_KeepOldValues()
    {
        await _settings.UpdateTunnelSettingsAsync(new UpdateTunnelSettingsRequest(Token: "tok_value_123456", PublicHost: "a.b.ir", AutoStart: null));
        await _settings.UpdateTunnelSettingsAsync(new UpdateTunnelSettingsRequest(Token: null, PublicHost: "c.d.ir", AutoStart: false));

        var t = await _settings.GetTunnelSettingsAsync();
        Assert.Equal("c.d.ir", t.PublicHost);
        Assert.False(t.AutoStart);
        var raw = await _settings.GetRawTunnelTokenAsync();
        Assert.Equal("tok_value_123456", raw); // توکن دست‌نخورده ماند
    }

    [Fact]
    public async Task ClearToken_HasTokenBecomesFalse()
    {
        await _settings.UpdateTunnelSettingsAsync(new UpdateTunnelSettingsRequest(Token: "some_long_token_value", PublicHost: null, AutoStart: null));
        await _settings.UpdateTunnelSettingsAsync(new UpdateTunnelSettingsRequest(Token: "", PublicHost: null, AutoStart: null));
        Assert.False((await _settings.GetTunnelSettingsAsync()).HasToken);
        Assert.Null(await _settings.GetRawTunnelTokenAsync());
    }
}
