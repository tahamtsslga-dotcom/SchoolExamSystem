using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Dtos;
using SchoolExam.Core.Interfaces;
using SchoolExam.Infrastructure.Persistence;

namespace SchoolExam.Infrastructure.Services;

// ===== رمزهای ورود کلاس =====
// معلم می‌تواند برای هر کلاس به تعداد دلخواه «رمز ورود» بسازد؛ هر رمز یک کد یکتا،
// یک رمز عبور اختصاصی اختیاری، سهمیه مصرف و قابلیت ابطال دارد.
// دانش‌آموز با «کد اصلی کلاس» یا هر «رمز ورود» فعال وارد کلاس می‌شود.
public class ClassCodeService : IClassCodeService
{
    private readonly AppDbContext _db;
    private readonly ILogger<ClassCodeService> _log;

    // عضویت و شمارش مصرف سریال می‌شوند تا سهمیه در هم‌زمانی رد نشود
    private static readonly SemaphoreSlim JoinLock = new(1, 1);

    // حروف بدون ابهام (بدون O/0/1/I) برای کد و رمز تولیدی
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const string PasswordAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";

    public ClassCodeService(AppDbContext db, ILogger<ClassCodeService> log)
    {
        _db = db;
        _log = log;
    }

    private static string RandomChars(string alphabet, int length)
    {
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(length);
        return new string(bytes.Select(b => alphabet[b % alphabet.Length]).ToArray());
    }

    private async Task<string> GenerateUniqueCodeAsync()
    {
        // کد ۸ کاراکتری — یکتا در جدول رمزها و بدون تداخل با کدهای اصلی کلاس‌ها
        while (true)
        {
            var code = RandomChars(CodeAlphabet, 8);
            var clash = await _db.ClassCodes.AnyAsync(c => c.Code == code)
                     || await _db.Classrooms.AnyAsync(c => c.Code == code);
            if (!clash) return code;
        }
    }

    public async Task<List<ClassCodeDto>> ListAsync(Guid classId, Guid teacherId)
    {
        await EnsureOwnedClassAsync(classId, teacherId);
        var codes = await _db.ClassCodes
            .Where(c => c.ClassId == classId)
            .OrderBy(c => c.CreatedAtUtc)
            .ToListAsync();
        return codes.Select(ClassCodeDto.From).ToList();
    }

    public async Task<ClassCodeCreatedDto> CreateAsync(Guid classId, Guid teacherId, CreateClassCodeRequest req)
    {
        var classroom = await EnsureOwnedClassAsync(classId, teacherId);
        if (req.MaxUses < 0 || req.MaxUses > 1000)
            throw new ValidationException("سهمیه مصرف باید بین ۰ تا ۱۰۰۰ باشد.");
        if (!string.IsNullOrWhiteSpace(req.Password) && req.Password.Trim().Length < 4)
            throw new ValidationException("رمز ورود باید حداقل ۴ کاراکتر باشد.");

        var code = new ClassCode
        {
            ClassId = classId,
            Code = await GenerateUniqueCodeAsync(),
            Label = string.IsNullOrWhiteSpace(req.Label) ? null : req.Label.Trim(),
            // رمز اختیاری است؛ اگر داده نشود ورود فقط با کد انجام می‌شود
            PasswordHash = string.IsNullOrWhiteSpace(req.Password)
                ? null
                : BCrypt.Net.BCrypt.HashPassword(req.Password.Trim()),
            MaxUses = req.MaxUses,
            CreatedBy = teacherId
        };
        _db.ClassCodes.Add(code);
        await _db.SaveChangesAsync();
        _log.LogInformation("رمز ورود {Code} برای کلاس {ClassId} ساخته شد (سهمیه {MaxUses})", code.Code, classId, req.MaxUses);

        return new ClassCodeCreatedDto(code.Id, code.Code, req.Password?.Trim(), code.Label,
            code.PasswordHash != null, code.MaxUses);
    }

    public async Task<ClassCodeCreatedDto> ResetPasswordAsync(Guid classId, Guid codeId, Guid teacherId, string? password)
    {
        await EnsureOwnedClassAsync(classId, teacherId);
        var code = await GetOwnedCodeAsync(classId, codeId, teacherId);
        if (!string.IsNullOrWhiteSpace(password) && password.Trim().Length < 4)
            throw new ValidationException("رمز ورود باید حداقل ۴ کاراکتر باشد.");

        // رمز خالی → حذف رمز (ورود فقط با کد)
        code.PasswordHash = string.IsNullOrWhiteSpace(password)
            ? null
            : BCrypt.Net.BCrypt.HashPassword(password.Trim());
        await _db.SaveChangesAsync();
        _log.LogInformation("رمز کد {Code} ریست شد", code.Code);

        return new ClassCodeCreatedDto(code.Id, code.Code, string.IsNullOrWhiteSpace(password) ? null : password.Trim(),
            code.Label, code.PasswordHash != null, code.MaxUses);
    }

    public async Task SetActiveAsync(Guid classId, Guid codeId, Guid teacherId, bool active)
    {
        await EnsureOwnedClassAsync(classId, teacherId);
        var code = await GetOwnedCodeAsync(classId, codeId, teacherId);
        code.IsActive = active;
        await _db.SaveChangesAsync();
        _log.LogInformation("کد {Code} {State}", code.Code, active ? "فعال شد" : "ابطال شد");
    }

    public async Task DeleteAsync(Guid classId, Guid codeId, Guid teacherId)
    {
        await EnsureOwnedClassAsync(classId, teacherId);
        var code = await GetOwnedCodeAsync(classId, codeId, teacherId);
        _db.ClassCodes.Remove(code);
        await _db.SaveChangesAsync();
    }

    // ---------- عضویت: کد اصلی کلاس یا رمز ورود اختصاصی ----------
    public async Task<ClassDto> JoinAsync(Guid studentId, string code, string password)
    {
        if (string.IsNullOrWhiteSpace(code)) throw new ValidationException("کد کلاس الزامی است.");
        var normalized = code.Trim().ToUpperInvariant();

        await JoinLock.WaitAsync();
        try
        {
            // ۱) کد اصلی کلاس — رمز کلاس الزامی
            var classroom = await _db.Classrooms.FirstOrDefaultAsync(c => c.Code == normalized);
            if (classroom != null)
            {
                if (string.IsNullOrWhiteSpace(password))
                    throw new ForbiddenException("رمز کلاس الزامی است.");
                if (!BCrypt.Net.BCrypt.Verify(password, classroom.PasswordHash))
                    throw new ForbiddenException("رمز کلاس اشتباه است.");
                return await EnrollAsync(classroom, studentId, null);
            }

            // ۲) رمز ورود اختصاصی (چند رمز برای هر کلاس)
            var classCode = await _db.ClassCodes.FirstOrDefaultAsync(cc => cc.Code == normalized);
            if (classCode == null)
                throw new NotFoundException("کلاسی با این کد پیدا نشد.");
            if (!classCode.IsActive)
                throw new ForbiddenException("این رمز ورود ابطال شده است.");
            if (classCode.MaxUses > 0 && classCode.UsedCount >= classCode.MaxUses)
                throw new ValidationException("سهمیه این رمز ورود به پایان رسیده است.");
            if (classCode.PasswordHash != null)
            {
                if (string.IsNullOrWhiteSpace(password))
                    throw new ForbiddenException("رمز این کد ورود الزامی است.");
                if (!BCrypt.Net.BCrypt.Verify(password, classCode.PasswordHash))
                    throw new ForbiddenException("رمز ورود اشتباه است.");
            }

            classroom = await _db.Classrooms.FirstOrDefaultAsync(c => c.Id == classCode.ClassId)
                        ?? throw new NotFoundException("کلاس این رمز یافت نشد.");
            return await EnrollAsync(classroom, studentId, classCode);
        }
        finally { JoinLock.Release(); }
    }

    private async Task<ClassDto> EnrollAsync(Classroom classroom, Guid studentId, ClassCode? usedCode)
    {
        var exists = await _db.Enrollments.AnyAsync(e => e.ClassId == classroom.Id && e.StudentId == studentId);
        if (!exists)
        {
            _db.Enrollments.Add(new Enrollment { ClassId = classroom.Id, StudentId = studentId });
            // شمارش مصرف فقط برای عضویت واقعی جدید — سهمیه ۰ یعنی نامحدود ولی آمار ثبت می‌شود
            if (usedCode != null) usedCode.UsedCount++;
            await _db.SaveChangesAsync();
        }
        var students = await _db.Enrollments.CountAsync(e => e.ClassId == classroom.Id);
        return ClassDto.From(classroom, students, 0);
    }

    private async Task<Classroom> EnsureOwnedClassAsync(Guid classId, Guid teacherId) =>
        await _db.Classrooms.FirstOrDefaultAsync(c => c.Id == classId && c.TeacherId == teacherId)
        ?? throw new NotFoundException("کلاس یافت نشد.");

    private async Task<ClassCode> GetOwnedCodeAsync(Guid classId, Guid codeId, Guid teacherId) =>
        await _db.ClassCodes.FirstOrDefaultAsync(c => c.Id == codeId && c.ClassId == classId)
        ?? throw new NotFoundException("رمز ورود یافت نشد.");
}
