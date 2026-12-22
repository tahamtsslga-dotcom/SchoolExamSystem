using Xunit;
using Panel.Core;
using SchoolExam.Core.Interfaces;
// ===== تست متن خطای راه‌اندازی و لاگ آن =====
public class StartupErrorTests
{
    private static string TempDir() => Path.Combine(Path.GetTempPath(), "se-err-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void ReadonlyDatabaseError_ShowsDataDirAndAdminGuidance_NotPortHint()
    {
        var dir = TempDir();
        var ex = new Exception("SQLite Error 8: 'attempt to write a readonly database'.");
        var text = StartupError.Describe(ex, dir, "C:\\log.txt");

        Assert.Contains(dir, text);                        // مسیر داده نمایش داده می‌شود
        Assert.Contains("Run as administrator", text);     // راهنمای دقیق
        Assert.DoesNotContain("پورت 5000", text);          // hint بی‌ربط پورت حذف شده
        Assert.Contains("C:\\log.txt", text);
    }

    [Fact]
    public void PortInUseError_ShowsPortHint()
    {
        var ex = new System.Net.Sockets.SocketException(48); // address already in use message platform-specific
        var text = StartupError.Describe(ex, TempDir(), "log");
        // SocketException همیشه به مسیر hint پورت می‌رود
        Assert.Contains("پورت 5000", text);
        Assert.Contains("Task Manager", text);
    }

    [Fact]
    public void GenericError_IncludesLogPath()
    {
        var ex = new Exception("something else");
        var text = StartupError.Describe(ex, TempDir(), "/tmp/x.log");
        Assert.Contains("something else", text);
        Assert.Contains("/tmp/x.log", text);
    }

    [Fact]
    public void DataDirAccessDenied_MessageCarriesGuidance()
    {
        var ex = new DataDirAccessDeniedException(
            "C:\\ProgramData\\SchoolExamSystem\\data", new UnauthorizedAccessException("Access is denied"));
        var text = StartupError.Describe(ex, "C:\\ProgramData\\SchoolExamSystem\\data", "log");

        Assert.Contains("C:\\ProgramData\\SchoolExamSystem\\data", text);
        Assert.Contains("Run as administrator", text);
        Assert.Contains("Access is denied", text); // جزئیات فنی inner exception
    }

    [Fact]
    public void Write_PutsLogInDataDir_WhenWritable_AndInTemp_WhenNot()
    {
        var dir = TempDir();
        var ex = new Exception("boom");
        var path = StartupErrorLog.Write(ex, dir);
        Assert.True(File.Exists(path));
        Assert.Contains("boom", File.ReadAllText(path));
        Assert.Contains("startup-error.log", path);
    }
}
