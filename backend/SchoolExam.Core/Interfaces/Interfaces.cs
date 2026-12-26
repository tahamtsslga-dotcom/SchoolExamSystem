using SchoolExam.Core.Domain;
using SchoolExam.Core.Dtos;

namespace SchoolExam.Core.Interfaces;

// ===== احراز هویت =====
public interface IAuthService
{
    Task<AuthResponse> LoginAsync(string username, string password, UserRole role);
    Task<UserDto> RegisterStudentAsync(string fullName, string username, string password);
    Task<UserDto> CreateTeacherAsync(string fullName, string username, string password);
    // v1.3.0: مدیریت دانش‌آموزان توسط معلم — جای ثبت‌نام باز
    Task ResetStudentPasswordAsync(Guid studentId, string newPassword);
    Task ChangePasswordAsync(Guid userId, string currentPassword, string newPassword);
}

// ===== موتور مرکزی مدیریت آزمون =====
public interface IExamSessionEngine
{
    Task<ExamDto> StartExamAsync(Guid examId, Guid teacherId, int? durationMinutesOverride);
    Task StopExamAsync(Guid examId, Guid teacherId);
    Task<JoinExamResponse> JoinSessionAsync(Guid examId, Guid studentId);
    Task<EventsBatchResponse> ProcessEventsAsync(Guid sessionId, Guid studentId, List<ClientEventDto> events);
    Task FinishSessionAsync(Guid sessionId, Guid studentId);
    Task SendHeartbeatAsync(Guid sessionId, Guid studentId, string status);
    Task<ExamMonitorDto> GetMonitorAsync(Guid examId);
    Task<List<ExamDto>> GetActiveExamsForStudentAsync(Guid studentId);
    Task<ExamPaperDto> GetPaperAsync(Guid examId, Guid studentId);
    // ارسال فریم اشتراک صفحه به پنل معلم
    Task RelayScreenFrameAsync(Guid studentId, Guid examId, string data, int width, int height, long seq, DateTime clientTimeUtc);
}

public class ExamLockedException : Exception
{
    public ExamLockedException(string message) : base(message) { }
}

// خطای اختصاصی: مسیر داده قابل نوشتن نیست — پیام آن راهنمای گام‌به‌گام دارد
public class DataDirAccessDeniedException : Exception
{
    public string DataDir { get; }
    private readonly string _full;
    public override string Message => _full;

    public DataDirAccessDeniedException(string dataDir, Exception inner)
        : base(BuildMessage(dataDir), inner)
    {
        DataDir = dataDir;
        _full = BuildMessage(dataDir) + (inner?.Message ?? "");
    }

    private static string BuildMessage(string dataDir) =>
        "مسیر دادهٔ برنامه قابل نوشتن نیست:\n" + dataDir + "\n" +
        "این مشکل معمولاً وقتی پیش می‌آید که بار اول برنامه با دسترسی مدیریتی اجرا شده باشد یا آنتی‌ویروس پوشه را قفل کرده باشد.\n" +
        "راه‌حل (یکی از این‌ها):\n" +
        "۱) یک‌بار برنامه را با Run as administrator اجرا کنید و ببندید، سپس به‌صورت عادی اجرا کنید.\n" +
        "۲) پوشهٔ بالا را در آنتی‌ویروس استثنا کنید.\n" +
        "۳) روی پوشهٔ بالا راست‌کلیک → Properties → تیک ReadOnly را بردارید." ;
}

// کلید امضای JWT — یک‌بار در راه‌اندازی خوانده و Singleton تزریق می‌شود (تک‌منبعی بودن امضا/اعتبارسنجی)
public record JwtSecret(string Value);

public class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message) { }
}

public class ForbiddenException : Exception
{
    public ForbiddenException(string message) : base(message) { }
}

public class ValidationException : Exception
{
    public ValidationException(string message) : base(message) { }
}

// ===== ذخیره فایل =====
public interface IFileStorageService
{
    Task<FileUploadResponse> SaveAsync(Stream content, string fileName, string contentType, Guid uploadedBy);
    Task<(StoredFile Meta, Stream Content)> OpenAsync(Guid fileId);
    Task<StoredFile?> GetMetaAsync(Guid fileId);
}

// ===== گزارش‌ها =====
public interface IReportService
{
    Task<StudentReportDto> GetStudentReportAsync(Guid examId, Guid studentId);
    Task<ClassReportDto> GetExamReportAsync(Guid examId);
    Task<List<StudentHistoryItem>> GetStudentHistoryAsync(Guid studentId);
}

// ===== پشتیبان‌گیری =====
public interface IBackupService
{
    Task<(string FileName, long Size)> CreateBackupAsync();
    Task<List<(string FileName, long Size, DateTime CreatedAtUtc)>> ListBackupsAsync();
}

// ===== تنظیمات =====
public interface ISettingsService
{
    Task<int> GetClockAnomalyThresholdAsync();
    Task<int> GetHeartbeatTimeoutAsync();
    Task<ServerSettingsDto> GetServerSettingsAsync();
    Task UpdateServerSettingsAsync(UpdateServerSettingsRequest req);

    // v1.2.0: تونل ابری — اتصال دانش‌آموز از خارج از شبکهٔ مدرسه
    Task<TunnelSettingsDto> GetTunnelSettingsAsync();
    Task UpdateTunnelSettingsAsync(UpdateTunnelSettingsRequest req);
    // توکن خام فقط برای پروسهٔ خود سرور (راه‌اندازی cloudflared) — هرگز از API بیرون نمی‌رود
    Task<string?> GetRawTunnelTokenAsync();
    Task<string> GetOrCreateJwtSecretAsync();
}

// ===== داشبورد =====
public interface IDashboardService
{
    Task<DashboardDto> GetDashboardAsync(Guid teacherId);
}

// ===== رمزهای ورود کلاس =====
public interface IClassCodeService
{
    Task<List<ClassCodeDto>> ListAsync(Guid classId, Guid teacherId);
    Task<ClassCodeCreatedDto> CreateAsync(Guid classId, Guid teacherId, CreateClassCodeRequest req);
    Task<ClassCodeCreatedDto> ResetPasswordAsync(Guid classId, Guid codeId, Guid teacherId, string? password);
    Task SetActiveAsync(Guid classId, Guid codeId, Guid teacherId, bool active);
    Task DeleteAsync(Guid classId, Guid codeId, Guid teacherId);
    // عضویت با کد اصلی کلاس یا رمز ورود اختصاصی
    Task<ClassDto> JoinAsync(Guid studentId, string code, string password);
}
