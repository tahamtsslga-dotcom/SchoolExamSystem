using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using SchoolExam.Core.Domain;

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
            // روی ویندوز داده‌ها در ProgramData نگهداری می‌شوند تا بدون دسترسی مدیریتی قابل نوشتن باشند
            var pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            return Path.Combine(pd, "SchoolExamSystem", "data");
        }
        return Path.Combine(Directory.GetCurrentDirectory(), "data");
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
