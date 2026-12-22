using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using SchoolExam.Core.Interfaces;
using SchoolExam.Infrastructure.Persistence;
using System.Net.Http.Json;
using Xunit;

namespace SchoolExam.Tests;

// ===== تست مسیر داده: نوشتن‌پذیری، ترمیم، مهاجرت از مسیر قدیمی =====
// در همان Collection سرور مشترک — متغیر محیطی global در این تست‌ها با سرور موازی تداخل نکند
[Collection("api")]
public class ExamPathsTests
{
    private static string TempDir(string prefix) => Path.Combine(Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N"));

    [Fact]
    public void CopyDirectoryTree_CopiesNestedStructure_Overwrites()
    {
        var src = TempDir("se-src-");
        var dst = TempDir("se-dst-");
        Directory.CreateDirectory(Path.Combine(src, "files"));
        Directory.CreateDirectory(Path.Combine(src, "backups"));
        File.WriteAllText(Path.Combine(src, "school.db"), "v1");
        File.WriteAllText(Path.Combine(src, "jwt_secret.key"), "k");
        File.WriteAllText(Path.Combine(src, "files", "a.bin"), "bin");
        File.WriteAllText(Path.Combine(src, "backups", "b.zip"), "zip");

        ExamPaths.CopyDirectoryTree(src, dst);

        Assert.True(File.Exists(Path.Combine(dst, "school.db")));
        Assert.True(File.Exists(Path.Combine(dst, "jwt_secret.key")));
        Assert.True(File.Exists(Path.Combine(dst, "files", "a.bin")));
        Assert.True(File.Exists(Path.Combine(dst, "backups", "b.zip")));

        // اجرای دوم → بازنویسی (مهاجرت idempotent)
        File.WriteAllText(Path.Combine(src, "school.db"), "v2");
        ExamPaths.CopyDirectoryTree(src, dst);
        Assert.Equal("v2", File.ReadAllText(Path.Combine(dst, "school.db")));
    }

    [Fact]
    public void EnsureWritableDataDir_CreatesStructure_AndPasses()
    {
        var dir = TempDir("se-wr-");
        var original = Environment.GetEnvironmentVariable(ExamPaths.DataDirEnv);
        Environment.SetEnvironmentVariable(ExamPaths.DataDirEnv, dir);
        try
        {
            ExamPaths.EnsureWritableDataDir();
            Assert.True(Directory.Exists(Path.Combine(dir, "files")));
            Assert.True(Directory.Exists(Path.Combine(dir, "backups")));
            Assert.False(File.Exists(Path.Combine(dir, ".write-probe.tmp"))); // probe حذف می‌شود
        }
        finally { Environment.SetEnvironmentVariable(ExamPaths.DataDirEnv, original); }
    }

    [Fact]
    public void EnsureWritableDataDir_ThrowsWithGuidance_WhenDirNotWritable()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;      // سناریوی لینوکس
        if (Environment.UserName == "root") return;                          // ریشه قید chmod را نادیده می‌گیرد

        var dir = TempDir("se-ro-");
        var original = Environment.GetEnvironmentVariable(ExamPaths.DataDirEnv);
        Environment.SetEnvironmentVariable(ExamPaths.DataDirEnv, dir);
        try
        {
            Directory.CreateDirectory(dir);
            // پوشه فقط-خواندنی → probe نوشتن باید با پیام راهنما شکست بخورد
            File.SetUnixFileMode(dir, System.IO.UnixFileMode.UserRead | System.IO.UnixFileMode.UserExecute);
            var ex = Assert.Throws<DataDirAccessDeniedException>(() => ExamPaths.EnsureWritableDataDir());
            Assert.Contains(dir, ex.Message);
            Assert.Contains("Run as administrator", ex.Message);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ExamPaths.DataDirEnv, original);
            try { File.SetUnixFileMode(dir, System.IO.UnixFileMode.UserRead | System.IO.UnixFileMode.UserWrite | System.IO.UnixFileMode.UserExecute); } catch { }
        }
    }

    [Fact]
    public void EnsureWritableDataDir_RepairsReadOnlyDbFile_OnWindows()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;    // صفت ReadOnly فقط ویندوزی است — CI ویندوز اجرا می‌کند
        var dir = TempDir("se-attr-");
        var original = Environment.GetEnvironmentVariable(ExamPaths.DataDirEnv);
        Environment.SetEnvironmentVariable(ExamPaths.DataDirEnv, dir);
        try
        {
            Directory.CreateDirectory(dir);
            var db = Path.Combine(dir, "school.db");
            File.WriteAllText(db, "x");
            File.SetAttributes(db, File.GetAttributes(db) | FileAttributes.ReadOnly);

            ExamPaths.EnsureWritableDataDir();

            Assert.False((File.GetAttributes(db) & FileAttributes.ReadOnly) != 0); // ترمیم شد
        }
        finally { Environment.SetEnvironmentVariable(ExamPaths.DataDirEnv, original); }
    }
}
