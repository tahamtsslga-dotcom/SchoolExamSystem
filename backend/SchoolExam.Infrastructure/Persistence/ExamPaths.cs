using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Interfaces;

namespace SchoolExam.Infrastructure.Persistence;

// مسیرهای داده سرور — قابل تنظیم با متغیر محیطی (برای تست‌ها و استقرار)
public static class ExamPaths
{
    public const string DataDirEnv = "SCHOOL_EXAM_DATA_DIR";

    public static string GetDataDir()
    {
        var env = Environment.GetEnvironmentVariable(DataDirEnv);
        if (!string.IsNullOrWhiteSpace(env)) return env;

        if (OperatingSystem.IsWindows())
        {
            // v1.1.1: داده‌ها در LocalAppData «کاربر جاری» نگهداری می‌شوند — همیشه قابل نوشتن.
            // (مسیر قبلی ProgramData بود؛ اگر برنامهٔ elevated بار اول آنجا را ساخته بود،
            //  کاربر عادی اجازهٔ نوشتن دیتابیس را نداشت → خطای SQLite readonly)
            var lad = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(lad, "SchoolExamSystem", "data");
        }
        return Path.Combine(Directory.GetCurrentDirectory(), "data");
    }

    // مسیر قدیمی (نسخه‌های 1.0.0 تا 1.1.0 روی ویندوز) — فقط برای مهاجرت خودکار
    public static string GetLegacyWindowsDataDir()
    {
        var pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        return Path.Combine(pd, "SchoolExamSystem", "data");
    }

    public static string GetDbPath() => Path.Combine(GetDataDir(), "school.db");
    public static string GetFilesDir() => Path.Combine(GetDataDir(), "files");
    public static string GetBackupsDir() => Path.Combine(GetDataDir(), "backups");

    public static void EnsureDirs()
    {
        Directory.CreateDirectory(GetDataDir());
        Directory.CreateDirectory(GetFilesDir());
        Directory.CreateDirectory(GetBackupsDir());
    }

    // ---------- مهاجرت خودکار از ProgramData به LocalAppData (ویندوز) ----------
    // اگر دیتای قدیمی هست و مقصد خالی است، همه‌چیز (دیتابیس، کلید JWT، فایل‌های آزمون، پشبان‌ها) کپی می‌شود.
    public static bool MigrateLegacyWindowsData()
    {
        if (!OperatingSystem.IsWindows()) return false;
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(DataDirEnv)))
            return false; // استقرار دستی — دست نمی‌زنیم

        var legacy = GetLegacyWindowsDataDir();
        if (!Directory.Exists(legacy)) return false;

        var target = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SchoolExamSystem", "data");
        if (File.Exists(Path.Combine(target, "school.db"))) return false; // قبلاً مهاجرت کرده

        try
        {
            CopyDirectoryTree(legacy, target);
            return true;
        }
        catch
        {
            // مهاجرت ناموفق → با مسیر قدیمی ادامه می‌دهیم (اگر قابل نوشتن باشد)
            return false;
        }
    }

    // کپی بازگشتی کل درخت یک پوشه — جدا از منطق مهاجرت تا تست‌پذیر باشد
    public static void CopyDirectoryTree(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(source, file);
            var dest = Path.Combine(target, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, overwrite: true);
        }
    }

    // ---------- اطمینان از نوشتن‌پذیری مسیر داده (قبل از باز کردن دیتابیس) ----------
    // ۱) مهاجرت از مسیر قدیمی ۲) ترمیم صفت ReadOnly دیتابیس ۳) probe نوشتن
    public static void EnsureWritableDataDir()
    {
        MigrateLegacyWindowsData();
        try
        {
            EnsureDirs();
        }
        catch (UnauthorizedAccessException ex) { throw new DataDirAccessDeniedException(GetDataDir(), ex); }
        catch (IOException ex) { throw new DataDirAccessDeniedException(GetDataDir(), ex); }

        var dbPath = GetDbPath();
        if (OperatingSystem.IsWindows() && File.Exists(dbPath))
        {
            var attrs = File.GetAttributes(dbPath);
            if ((attrs & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(dbPath, attrs & ~FileAttributes.ReadOnly); // ترمیم خودکار
        }

        try
        {
            var probe = Path.Combine(GetDataDir(), ".write-probe.tmp");
            File.WriteAllText(probe, DateTime.UtcNow.ToString("O"));
            File.Delete(probe);
        }
        catch (UnauthorizedAccessException ex) { throw new DataDirAccessDeniedException(GetDataDir(), ex); }
        catch (IOException ex) { throw new DataDirAccessDeniedException(GetDataDir(), ex); }
    }
}

// آماده‌سازی اولیه دیتابیس + داده اولیه (حساب معلم پیش‌فرض)
public static class DbInitializer
{
    public const string DefaultTeacherUsername = "admin";
    public const string DefaultTeacherPassword = "admin1234";

    public static async Task InitializeAsync(AppDbContext db)
    {
        ExamPaths.EnsureDirs();
        // نکته: EnsureCreated کافی نیست، چون EnsureJwtSecretSync قبلاً فایل دیتابیس را
        // با جدول Settings ساخته است و EnsureCreated آن را «آماده» فرض می‌کند.
        // پس صریحاً وجود جدول‌های مدل را بررسی و در صورت نیاز می‌سازیم.
        var creator = db.GetService<Microsoft.EntityFrameworkCore.Storage.IRelationalDatabaseCreator>();
        if (!await creator.HasTablesAsync())
            await creator.CreateTablesAsync();
        // ارتقای امن از نسخه 1.0.0: جدول رمزهای ورود کلاس — اجرای idempotent است
        // (در دیتابیس تازه CreateTablesAsync آن را ساخته و این دستور بی‌اثر می‌ماند)
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS ClassCodes (
                Id TEXT NOT NULL CONSTRAINT PK_ClassCodes PRIMARY KEY,
                ClassId TEXT NOT NULL,
                Code TEXT NOT NULL,
                PasswordHash TEXT NULL,
                Label TEXT NULL,
                MaxUses INTEGER NOT NULL DEFAULT 0,
                UsedCount INTEGER NOT NULL DEFAULT 0,
                IsActive INTEGER NOT NULL DEFAULT 1,
                CreatedBy TEXT NOT NULL,
                CreatedAtUtc TEXT NOT NULL,
                CONSTRAINT FK_ClassCodes_Classrooms_ClassId FOREIGN KEY (ClassId) REFERENCES Classrooms (Id) ON DELETE RESTRICT
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_ClassCodes_Code ON ClassCodes (Code);
            CREATE INDEX IF NOT EXISTS IX_ClassCodes_ClassId ON ClassCodes (ClassId);
            """);
        await SeedDefaultTeacherAsync(db);
    }

    private static async Task SeedDefaultTeacherAsync(AppDbContext db)
    {
        var exists = await db.Users.AnyAsync(u => u.Username == DefaultTeacherUsername);
        if (exists) return;

        // حساب اولیه معلم — رمز آن در مستندات ذکر شده و باید تغییر داده شود
        db.Users.Add(new User
        {
            Username = DefaultTeacherUsername,
            FullName = "مدیر سامانه",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(DefaultTeacherPassword),
            Role = UserRole.Teacher
        });
        await db.SaveChangesAsync();
    }

    // خواندن/ساخت کلید JWT — در فایل جداگانه نگهداری می‌شود نه در دیتابیس،
    // تا ترتیب راه‌اندازی (ساخت جدول‌ها توسط EF) با دریافت کلید تداخل نکند.
    public static string EnsureJwtSecretSync()
    {
        ExamPaths.EnsureDirs();
        var path = Path.Combine(ExamPaths.GetDataDir(), "jwt_secret.key");

        if (File.Exists(path))
        {
            var existing = File.ReadAllText(path).Trim();
            if (existing.Length > 0) return existing;
        }

        // کلید تصادفی ۶۴ بایتی — فقط یک بار در اولین اجرا ساخته و ذخیره می‌شود
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(64);
        var secret = Convert.ToBase64String(bytes);
        File.WriteAllText(path, secret);
        try { File.SetUnixFileMode(path, System.IO.UnixFileMode.UserRead | System.IO.UnixFileMode.UserWrite); }
        catch { /* روی ویندوز این فراخوانی معنا ندارد */ }
        return secret;
    }
}
