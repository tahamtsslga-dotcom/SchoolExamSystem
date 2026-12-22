namespace SchoolExam.Core.Dtos;

// ===== گزارش‌ها =====
public record ReportEventDto(string EventId, string Type, DateTime ClientTimeUtc, DateTime ReceivedAtUtc, string? Payload);

public record StudentReportDto(Guid ExamId, Guid StudentId, string StudentName, string SessionStatus,
    DateTime? FirstJoinAtUtc, DateTime? EndedAtUtc, int InternetLostCount, int AppExitCount,
    int ScreenShareStopCount, int ClockAnomalyCount, List<ReportEventDto> Events);

public record ClassReportDto(Guid ExamId, string Title, List<StudentReportDto> Students);

public record StudentHistoryItem(Guid ExamId, string Title, string Status, DateTime? StartedAtUtc,
    DateTime? EndAtUtc, string SessionStatus, int InternetLostCount, int AppExitCount);

public record GradeDto(Guid Id, Guid ExamId, Guid StudentId, string StudentName, decimal Score, string? Note, DateTime GradedAtUtc);
public record SaveGradeRequest(Guid ExamId, Guid StudentId, decimal Score, string? Note);

// ===== فایل‌ها =====
public record FileUploadResponse(Guid FileId, string FileName, long Size, string Url);

// ===== تنظیمات =====
public record ServerSettingsDto(string ServerIp, int Port, int ClockAnomalyThresholdSeconds, int HeartbeatTimeoutSeconds);
public record UpdateServerSettingsRequest(int? ClockAnomalyThresholdSeconds, int? HeartbeatTimeoutSeconds);

// v1.2.0: تونل ابری — توکن فقط ماسک‌شده برمی‌گردد
public record TunnelSettingsDto(bool HasToken, string TokenMasked, string PublicHost, bool AutoStart);
public record UpdateTunnelSettingsRequest(string? Token, string? PublicHost, bool? AutoStart);

// ===== داشبورد =====
public record DashboardDto(int ClassCount, int StudentCount, int TeacherCount, int ExamCount,
    int ActiveExams, int ExamsToday, int SessionsToday, List<RecentExamDto> RecentExams);
public record RecentExamDto(Guid Id, string Title, string ClassName, string Status, DateTime CreatedAtUtc, int StudentCount);
