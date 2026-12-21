using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Dtos;
using SchoolExam.Core.Interfaces;
using SchoolExam.Infrastructure.Persistence;

namespace SchoolExam.Infrastructure.Services;

// ذخیره فایل روی دیسک سرور — فقط تصویر و PDF، با محدودیت حجم و ثبت SHA256
public class FileStorageService : IFileStorageService
{
    private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".pdf" };
    private const long MaxSizeBytes = 30 * 1024 * 1024; // ۳۰ مگابایت

    private readonly AppDbContext _db;
    private readonly ILogger<FileStorageService> _log;

    public FileStorageService(AppDbContext db, ILogger<FileStorageService> log)
    {
        _db = db;
        _log = log;
    }

    public async Task<FileUploadResponse> SaveAsync(Stream content, string fileName, string contentType, Guid uploadedBy)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
            throw new ValidationException("فرمت فایل مجاز نیست. فقط تصویر (jpg/png/webp) و PDF پذیرفته می‌شود.");

        using var ms = new MemoryStream();
        await content.CopyToAsync(ms);
        if (ms.Length > MaxSizeBytes) throw new ValidationException("حجم فایل باید کمتر از ۳۰ مگابایت باشد.");
        if (ms.Length == 0) throw new ValidationException("فایل خالی است.");

        var bytes = ms.ToArray();
        var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));

        ExamPaths.EnsureDirs();
        var monthDir = Path.Combine(ExamPaths.GetFilesDir(), DateTime.UtcNow.ToString("yyyy-MM"));
        Directory.CreateDirectory(monthDir);
        var storedName = $"{Guid.NewGuid():N}{ext}";
        var storedPath = Path.Combine(monthDir, storedName);
        await File.WriteAllBytesAsync(storedPath, bytes);

        var meta = new StoredFile
        {
            FileName = fileName,
            ContentType = contentType,
            Size = bytes.Length,
            Sha256 = sha,
            StoredPath = storedPath,
            UploadedBy = uploadedBy
        };
        _db.StoredFiles.Add(meta);
        await _db.SaveChangesAsync();
        _log.LogInformation("فایل {File} ذخیره شد ({Size} بایت)", fileName, bytes.Length);
        return new FileUploadResponse(meta.Id, meta.FileName, meta.Size, $"/api/files/{meta.Id}");
    }

    public async Task<(StoredFile Meta, Stream Content)> OpenAsync(Guid fileId)
    {
        var meta = await GetMetaAsync(fileId) ?? throw new NotFoundException("فایل یافت نشد.");
        if (!File.Exists(meta.StoredPath)) throw new NotFoundException("فایل روی دیسک موجود نیست.");
        return (meta, File.OpenRead(meta.StoredPath));
    }

    public Task<StoredFile?> GetMetaAsync(Guid fileId) =>
        _db.StoredFiles.FirstOrDefaultAsync(f => f.Id == fileId);
}
