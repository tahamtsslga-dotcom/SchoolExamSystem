namespace SchoolExam.Core.Domain;

public abstract class Entity
{
    public Guid Id { get; set; } = Guid.NewGuid();
}

public class User : Entity
{
    public string Username { get; set; } = default!;
    public string FullName { get; set; } = default!;
    public string PasswordHash { get; set; } = default!;
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastSeenAtUtc { get; set; }
}

public class Classroom : Entity
{
    public string Name { get; set; } = default!;
    // کد اختصاصی کلاس — تولید خودکار و یکتا
    public string Code { get; set; } = default!;
    public string PasswordHash { get; set; } = default!;
    public Guid TeacherId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
}

public class Enrollment : Entity
{
    public Guid ClassId { get; set; }
    public Guid StudentId { get; set; }
    public DateTime JoinedAtUtc { get; set; } = DateTime.UtcNow;
}

public class Exam : Entity
{
    public string Title { get; set; } = default!;
    public string? Description { get; set; }
    public Guid ClassId { get; set; }
    public Guid CreatedBy { get; set; }
    public int DurationMinutes { get; set; }
    public ExamStatus Status { get; set; } = ExamStatus.Draft;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime? StartedAtUtc { get; set; }
    // زمان پایان روی سرور قفل می‌شود و هیچ کلاینتی نمی‌تواند آن را تغییر دهد
    public DateTime? EndAtUtc { get; set; }

    public ICollection<Question> Questions { get; set; } = new List<Question>();
}

public class Question : Entity
{
    public Guid ExamId { get; set; }
    public int Order { get; set; }
    public string? Text { get; set; }
    // شناسه فایل تصویر سوال (ذخیره روی دیسک سرور)
    public Guid? ImageFileId { get; set; }
    public Guid? PdfFileId { get; set; }
    public decimal Score { get; set; } = 1;
}

public class StoredFile : Entity
{
    public string FileName { get; set; } = default!;
    public string ContentType { get; set; } = default!;
    public long Size { get; set; }
    public string Sha256 { get; set; } = default!;
    public string StoredPath { get; set; } = default!;
    public Guid UploadedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class ExamSession : Entity
{
    public Guid ExamId { get; set; }
    public Guid StudentId { get; set; }
    public SessionStatus Status { get; set; } = SessionStatus.NotStarted;
    public DateTime? FirstJoinAtUtc { get; set; }
    public DateTime? LastHeartbeatAtUtc { get; set; }
    public DateTime? EndedAtUtc { get; set; }
    // وضعیت اشتراک صفحه بر اساس آخرین رویدادها
    public bool ScreenShareActive { get; set; }
    public DateTime? LastScreenFrameAtUtc { get; set; }
}

// رویداد آزمون — هر رکورد شناسه یکتا دارد؛ ذخیره دو زمان مجزا: زمان کلاینت و زمان دریافت سرور
public class ExamEvent : Entity
{
    public Guid SessionId { get; set; }
    public Guid ExamId { get; set; }
    public Guid StudentId { get; set; }
    public ExamEventType Type { get; set; }
    public string EventId { get; set; } = default!;   // GUID ساخته‌شده توسط کلاینت
    public DateTime ClientTimeUtc { get; set; }
    public DateTime ReceivedAtUtc { get; set; } = DateTime.UtcNow;
    public string? Payload { get; set; }               // جزئیات اختیاری (JSON)
}

public class Grade : Entity
{
    public Guid ExamId { get; set; }
    public Guid StudentId { get; set; }
    public decimal Score { get; set; }
    public string? Note { get; set; }
    public Guid GradedBy { get; set; }
    public DateTime GradedAtUtc { get; set; } = DateTime.UtcNow;
}

// رمز ورود اختصاصی کلاس — معلم می‌تواند برای یک کلاس چندین رمز بسازد (مثلاً یک رمز برای هر گروه)
// هر رمز: کد یکتای ۸ کاراکتری + رمز عبور اختصاصی اختیاری + سهمیه مصرف + قابلیت ابطال
public class ClassCode : Entity
{
    public Guid ClassId { get; set; }
    public string Code { get; set; } = default!;
    public string? PasswordHash { get; set; }   // null = ورود بدون رمز، فقط با کد
    public string? Label { get; set; }          // برچسب فارسی (مثلاً «پسران» یا «گروه ۲»)
    public int MaxUses { get; set; }            // ۰ = نامحدود
    public int UsedCount { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

// تنظیمات سرور — key/value
public class AppSetting : Entity
{
    public string Key { get; set; } = default!;
    public string Value { get; set; } = default!;
}
