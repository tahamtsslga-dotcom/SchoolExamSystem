using System.IO.Compression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using SchoolExam.Core.Dtos;
using SchoolExam.Core.Interfaces;
using SchoolExam.Infrastructure.Persistence;

namespace SchoolExam.Infrastructure.Services;

// پشتیبان‌گیری: دیتابیس با VACUUM INTO به‌صورت سازگار (حتی هنگام کار سرور) + کل پوشه فایل‌ها در یک Zip
public class BackupService : IBackupService
{
    private readonly ILogger<BackupService> _log;

    public BackupService(ILogger<BackupService> log) => _log = log;

    public async Task<(string FileName, long Size)> CreateBackupAsync()
    {
        ExamPaths.EnsureDirs();
        var name = $"backup-{DateTime.UtcNow:yyyyMMdd-HHmmss}.zip";
        var zipPath = Path.Combine(ExamPaths.GetBackupsDir(), name);
        var staging = Path.Combine(Path.GetTempPath(), $"seb-{Guid.NewGuid():N}");
        var dbBak = Path.Combine(staging, "school.db");

        try
        {
            Directory.CreateDirectory(staging);

            // VACUUM INTO یک کپی سازگار از دیتابیس فعال می‌سازد
            var cs = new SqliteConnectionStringBuilder { DataSource = ExamPaths.GetDbPath() }.ToString();
            await using (var conn = new SqliteConnection(cs))
            {
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = $"VACUUM INTO '{dbBak.Replace("'", "''")}'";
                await cmd.ExecuteNonQueryAsync();
            }

            var filesDir = ExamPaths.GetFilesDir();
            if (Directory.Exists(filesDir))
            {
                foreach (var f in Directory.EnumerateFiles(filesDir, "*", SearchOption.AllDirectories))
                {
                    var rel = Path.GetRelativePath(filesDir, f);
                    var dest = Path.Combine(staging, "files", rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    File.Copy(f, dest);
                }
            }

            ZipFile.CreateFromDirectory(staging, zipPath, CompressionLevel.Optimal, includeBaseDirectory: false);
            _log.LogInformation("پشتیبان {Name} ساخته شد", name);
            return (name, new FileInfo(zipPath).Length);
        }
        finally
        {
            try { Directory.Delete(staging, recursive: true); } catch { /* پاک‌سازی بهترین تلاش */ }
        }
    }

    public Task<List<(string FileName, long Size, DateTime CreatedAtUtc)>> ListBackupsAsync()
    {
        var dir = ExamPaths.GetBackupsDir();
        var list = Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "backup-*.zip")
                .Select(f => (Path.GetFileName(f), new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)))
                .OrderByDescending(x => x.Item3)
                .ToList()
            : new List<(string, long, DateTime)>();
        return Task.FromResult(list);
    }
}
