using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Dtos;
using SchoolExam.Infrastructure.Persistence;
using SchoolExam.Core.Interfaces;

namespace SchoolExam.Infrastructure.Services;

public class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly ILogger<AuthService> _log;

    public AuthService(AppDbContext db, ISettingsService settings, ILogger<AuthService> log)
    {
        _db = db;
        _settings = settings;
        _log = log;
    }

    public async Task<AuthResponse> LoginAsync(string username, string password, UserRole role)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == username && u.IsActive);
        // رمز نامعتبر یا کاربر ناموجود — پیام یکسان برای جلوگیری از افشای وجود حساب
        if (user == null || !BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
        {
            _log.LogWarning("ورود ناموفق برای {Username}", username);
            throw new ForbiddenException("نام کاربری یا رمز عبور اشتباه است.");
        }

        // v1.1.2: حساب وجود دارد و رمز درست است ولی نقش با مسیر ورود نمی‌خواند —
        // پیام گمراه‌کنندهٔ «رمز اشتباه» نباید داده شود؛ راهنمای درست نشان می‌دهیم
        if (user.Role != role)
        {
            _log.LogWarning("عدم تطابق نقش برای {Username}: حساب {Actual}، ورود از {Requested}", username, user.Role, role);
            throw new ForbiddenException(user.Role == UserRole.Teacher
                ? "این حساب معلم است و فقط از پنل ویندوز وارد می‌شود. روی گوشی، حساب دانش‌آموز را با «ثبت‌نام» بسازید."
                : "این حساب دانش‌آموز است و با برنامهٔ گوشی وارد می‌شود، نه پنل ویندوز.");
        }

        user.LastSeenAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var secret = await _settings.GetOrCreateJwtSecretAsync();
        var (token, expires) = GenerateToken(user, secret);
        _log.LogInformation("ورود موفق {Username} ({Role})", username, role);
        return new AuthResponse(token, expires, UserDto.From(user));
    }

    public async Task<UserDto> RegisterStudentAsync(string fullName, string username, string password)
    {
        ValidateUsernamePassword(username, password);
        if (string.IsNullOrWhiteSpace(fullName)) throw new ValidationException("نام و نام خانوادگی الزامی است.");

        var exists = await _db.Users.AnyAsync(u => u.Username == username);
        if (exists) throw new ValidationException("این نام کاربری قبلاً ثبت شده است.");

        var user = new User
        {
            FullName = fullName.Trim(),
            Username = username.Trim().ToLowerInvariant(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Role = UserRole.Student
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        _log.LogInformation("دانش‌آموز جدید ثبت‌شد: {Username}", user.Username);
        return UserDto.From(user);
    }

    public async Task<UserDto> CreateTeacherAsync(string fullName, string username, string password)
    {
        ValidateUsernamePassword(username, password);
        if (string.IsNullOrWhiteSpace(fullName)) throw new ValidationException("نام و نام خانوادگی الزامی است.");

        var exists = await _db.Users.AnyAsync(u => u.Username == username);
        if (exists) throw new ValidationException("این نام کاربری قبلاً ثبت شده است.");

        var user = new User
        {
            FullName = fullName.Trim(),
            Username = username.Trim().ToLowerInvariant(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Role = UserRole.Teacher
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        _log.LogInformation("حساب معلم جدید ساخته شد: {Username}", user.Username);
        return UserDto.From(user);
    }

    // v1.3.0: ریست رمز دانش‌آموز توسط معلم — فقط حساب‌های دانش‌آموزی
    public async Task ResetStudentPasswordAsync(Guid studentId, string newPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            throw new ValidationException("رمز عبور باید حداقل ۶ کاراکتر باشد.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == studentId);
        if (user == null || user.Role != UserRole.Student)
            throw new ValidationException("دانش‌آموز یافت نشد.");

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        user.IsActive = true; // حساب غیرفعال با ریست رمز دوباره فعال می‌شود
        await _db.SaveChangesAsync();
        _log.LogInformation("رمز دانش‌آموز {Username} توسط معلم بازنشانی شد", user.Username);
    }

    public async Task ChangePasswordAsync(Guid userId, string currentPassword, string newPassword)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId)
                   ?? throw new NotFoundException("کاربر یافت نشد.");
        if (!BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
            throw new ForbiddenException("رمز فعلی اشتباه است.");
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            throw new ValidationException("رمز جدید باید حداقل ۶ کاراکتر باشد.");

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        await _db.SaveChangesAsync();
        _log.LogInformation("رمز کاربر {Username} تغییر کرد", user.Username);
    }

    private static void ValidateUsernamePassword(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || username.Trim().Length < 3)
            throw new ValidationException("نام کاربری باید حداقل ۳ کاراکتر باشد.");
        if (string.IsNullOrWhiteSpace(password) || password.Length < 6)
            throw new ValidationException("رمز عبور باید حداقل ۶ کاراکتر باشد.");
        if (!username.All(c => char.IsLetterOrDigit(c) || c == '.' || c == '_'))
            throw new ValidationException("نام کاربری فقط حروف، رقم، نقطه و زیرخط می‌پذیرد.");
    }

    public static (string Token, DateTime ExpiresAt) GenerateToken(User user, string secret)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new("fullName", user.FullName),
            new(ClaimTypes.Role, user.Role.ToString())
        };
        var key = new SymmetricSecurityKey(Convert.FromBase64String(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expires = DateTime.UtcNow.AddHours(24);
        var token = new JwtSecurityToken("SchoolExamSystem", "SchoolExamSystem", claims, expires: expires, signingCredentials: creds);
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
