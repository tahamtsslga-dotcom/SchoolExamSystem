namespace SchoolExam.Core.Domain;

// ===== نقش‌های کاربری =====
public enum UserRole
{
    Teacher = 1,
    Student = 2
}

// ===== وضعیت آزمون =====
public enum ExamStatus
{
    Draft = 0,
    Published = 1,   // منتشرشده به کلاس، هنوز شروع نشده
    Active = 2,      // در حال اجرا — تایمر روی سرور قفل شده
    Ended = 3        // پایان‌یافته (با زمان یا دستی معلم)
}

// ===== وضعیت نشست دانش‌آموز =====
public enum SessionStatus
{
    NotStarted = 0,
    Active = 1,
    Finished = 2,    // دانش‌آموز خودش اعلام پایان کرد
    Locked = 3       // قفل‌شده پس از پایان مهلت — دیگر قابل استفاده نیست
}

// ===== کدهای رویداد آزمون =====
// شناسه یکتای هر رویداد (Guid) در سطح کلاینت ساخته می‌شود تا همگام‌سازی چندباره گزارش تکراری نسازد.
public enum ExamEventType
{
    SessionJoined = 1,
    PaperReceived = 2,
    AppExit = 3,
    AppReturn = 4,
    InternetLost = 5,
    InternetRestored = 6,
    Reconnected = 7,
    ScreenShareStarted = 8,
    ScreenShareStopped = 9,
    OfflineImageCaptured = 10,
    SyncCompleted = 11,
    ClockAnomaly = 12,
    ExamEndedByTime = 13,
    ExamEndedByTeacher = 14,
    SessionFinished = 15,
    Heartbeat = 16
}

// ===== وضعیت اتصال از نگاه کلاینت =====
public enum ConnectionStatus
{
    Online = 0,
    Reconnecting = 1,
    Offline = 2
}
