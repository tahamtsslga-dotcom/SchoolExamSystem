using SchoolExam.Core.Domain;

namespace SchoolExam.Core.Dtos;

// ===== احراز هویت =====
public record LoginRequest(string Username, string Password, UserRole Role);
public record RegisterStudentRequest(string FullName, string Username, string Password);
public record CreateTeacherRequest(string FullName, string Username, string Password);
// v1.3.0: حساب دانش‌آموز فقط توسط معلم ساخته می‌شود — ثبت‌نام خودکار حذف شد
public record CreateStudentRequest(string FullName, string Username, string Password);
public record ResetStudentPasswordRequest(string NewPassword);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public record AuthResponse(string Token, DateTime ExpiresAtUtc, UserDto User);

public record UserDto(Guid Id, string Username, string FullName, UserRole Role)
{
    public static UserDto From(User u) => new(u.Id, u.Username, u.FullName, u.Role);
}

// ===== کلاس =====
public record ClassDto(Guid Id, string Name, string Code, Guid TeacherId, DateTime CreatedAtUtc, int StudentCount, int ExamCount)
{
    public static ClassDto From(Classroom c, int students, int exams) =>
        new(c.Id, c.Name, c.Code, c.TeacherId, c.CreatedAtUtc, students, exams);
}

public record StudentDto(Guid Id, string FullName, string Username, DateTime JoinedAtUtc);

public record CreateClassRequest(string Name, string Password);
public record UpdateClassRequest(string Name, string? Password);
public record JoinClassRequest(string Code, string? Password); // رمز برای کدهای رمزدار اجباری و بقیه اختیاری است

// ===== آزمون =====
public record QuestionInput(string? Text, Guid? ImageFileId, Guid? PdfFileId, decimal Score);
public record CreateExamRequest(string Title, string? Description, Guid ClassId, int DurationMinutes, List<QuestionInput> Questions);
public record UpdateExamRequest(string Title, string? Description, int DurationMinutes, List<QuestionInput> Questions);
public record StartExamRequest(int? DurationMinutesOverride);
public record ExamDto(Guid Id, string Title, string? Description, Guid ClassId, string ClassName,
    int DurationMinutes, string Status, int QuestionCount, DateTime CreatedAtUtc,
    DateTime? StartedAtUtc, DateTime? EndAtUtc);

public record ExamPaperQuestion(int Order, string? Text, Guid? ImageFileId, Guid? PdfFileId, decimal Score);
public record ExamPaperDto(Guid ExamId, string Title, string? Description, DateTime EndAtUtc, DateTime ServerTimeUtc, List<ExamPaperQuestion> Questions);

// ===== نشست و رویداد =====
public record JoinExamResponse(Guid SessionId, DateTime EndAtUtc, DateTime ServerTimeUtc, int DurationRemainingSeconds);

public record ClientEventDto(string EventId, ExamEventType Type, DateTime ClientTimeUtc, string? Payload);
public record EventsBatchRequest(List<ClientEventDto> Events);
public record EventsBatchResponse(int Accepted, int Duplicated);

public record HeartbeatRequest(string Status);

// مانیتورینگ زنده برای پنل معلم
public record StudentMonitorDto(Guid StudentId, string FullName, string Status, bool Online,
    bool ScreenShareActive, DateTime? LastHeartbeatAtUtc, DateTime? LastFrameAtUtc,
    DateTime? FirstJoinAtUtc, int EventCount);

public record ExamMonitorDto(Guid ExamId, string Title, string Status, DateTime? EndAtUtc,
    DateTime ServerTimeUtc, int RemainingSeconds, List<StudentMonitorDto> Students);

// ===== رمزهای ورود کلاس =====
public record ClassCodeDto(Guid Id, Guid ClassId, string Code, string? Label, bool HasPassword,
    int MaxUses, int UsedCount, bool IsActive, DateTime CreatedAtUtc)
{
    public static ClassCodeDto From(Core.Domain.ClassCode c) => new(c.Id, c.ClassId, c.Code, c.Label,
        c.PasswordHash != null, c.MaxUses, c.UsedCount, c.IsActive, c.CreatedAtUtc);
}

public record CreateClassCodeRequest(string? Label, string? Password, int MaxUses);

// رمز عبور فقط در لحظه ساخت/ریست یک‌بار به‌صورت متن ساده برگردانده می‌شود (ذخیره: BCrypt)
public record ClassCodeCreatedDto(Guid Id, string Code, string? Password, string? Label, bool HasPassword, int MaxUses);

public record ResetClassCodePasswordRequest(string? Password);
