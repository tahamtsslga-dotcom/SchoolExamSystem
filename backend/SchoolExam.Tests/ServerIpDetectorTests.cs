using SchoolExam.Infrastructure.Services;
using Xunit;

namespace SchoolExam.Tests;

// ===== انتخاب IP نمایش‌داده‌شده در پنل =====
public class ServerIpDetectorTests
{
    private static (string Ip, string Adapter, bool HasGateway) C(string ip, string adapter = "Wi-Fi", bool gw = true)
        => (ip, adapter, gw);

    [Fact]
    public void Prefers_GatewayAdapter_OverVirtual()
    {
        // vEthernet (WSL) بدون gateway مقابل Wi-Fi واقعی با gateway
        var ip = ServerIpDetector.PickBestLanIp(new[] {
            C("172.28.100.1", "vEthernet (WSL)", gw: false),
            C("192.168.1.5", "Intel Wi-Fi", gw: true),
        });
        Assert.Equal("192.168.1.5", ip);
    }

    [Fact]
    public void Prefers_192_168_Over_10()
    {
        var ip = ServerIpDetector.PickBestLanIp(new[] {
            C("10.0.0.8", "VPN TAP", gw: true),
            C("192.168.1.5", "Ethernet", gw: true),
        });
        Assert.Equal("192.168.1.5", ip);
    }

    [Fact]
    public void NumericOctetOrdering()
    {
        var ip = ServerIpDetector.PickBestLanIp(new[] {
            C("192.168.1.10", "Wi-Fi", gw: true),
            C("192.168.1.2", "Ethernet", gw: true),
        });
        Assert.Equal("192.168.1.2", ip); // مرتب‌سازی رشته‌ای برعکس می‌داد
    }

    [Fact]
    public void Excludes_NonPrivate_And_LinkLocal()
    {
        var ip = ServerIpDetector.PickBestLanIp(new[] {
            C("8.8.8.8", "WAN", gw: true),
            C("169.254.12.5", "APIPA", gw: false),
            C("100.64.8.1", "CGNAT", gw: true),
        });
        Assert.Equal("127.0.0.1", ip);
    }

    [Fact]
    public void FallsBack_ToGatewayLessPrivate()
    {
        var ip = ServerIpDetector.PickBestLanIp(new[] {
            C("192.168.45.20", "Wi-Fi", gw: false),
        });
        Assert.Equal("192.168.45.20", ip);
    }

    [Fact]
    public void Excludes_172_OutsidePrivateRange()
    {
        var ip = ServerIpDetector.PickBestLanIp(new[] {
            C("172.32.0.1", "Public", gw: true),
            C("172.20.1.5", "Ethernet", gw: true),
        });
        Assert.Equal("172.20.1.5", ip);
    }
}
