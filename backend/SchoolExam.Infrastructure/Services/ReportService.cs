using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Dtos;
using SchoolExam.Infrastructure.Persistence;
using SchoolExam.Core.Interfaces;

namespace SchoolExam.Infrastructure.Services;

// ساخت گزارش مستقل هر دانش‌آموز — رویدادها با دو زمان مجزا (زمان کلاینت / زمان دریافت سرور)
public class ReportService : IReportService
{
    private readonly AppDbContext _db;
    private readonly ILogger<ReportService> _log;

    public ReportService(AppDbContext db, ILogger<ReportService> log)
    {
        _db = db;
        _log = log;
    }

    private static string TypeFa(ExamEventType t) => t switch
    {
        ExamEventType.SessionJoined => "ورود به آزمون",
        ExamEventType.PaperReceived => "دریافت برگه",
        ExamEventType.AppExit => "خروج از برنامه",
        ExamEventType.AppReturn => "بازگشت به برنامه",
        ExamEventType.InternetLost => "قطع اینترنت",
        ExamEventType.InternetRestored => "اتصال مجدد اینترنت",
        ExamEventType.Reconnected => "اتصال مجدد به سرور",
        ExamEventType.ScreenShareStarted => "شروع اشتراک صفحه",
        ExamEventType.ScreenShareStopped => "توقف اشتراک صفحه",
        ExamEventType.OfflineImageCaptured => "ثبت تصویر آفلاین",
        ExamEventType.SyncCompleted => "همگام‌سازی",
        ExamEventType.ClockAnomaly => "ناهنجاری ساعت دستگاه",
        ExamEventType.ExamEndedByTime => "پایان آزمون (زمان)",
        ExamEventType.ExamEndedByTeacher => "پایان آزمون (معلم)",
        ExamEventType.SessionFinished => "پایان نشست",
        _ => "ضربان"
    };

    public async Task<StudentReportDto> GetStudentReportAsync(Guid examId, Guid studentId)
    {
        var session = await _db.ExamSessions.FirstOrDefaultAsync(s => s.ExamId == examId && s.StudentId == studentId)
                      ?? throw new NotFoundException("نشست آزمون برای این دانش‌آموز وجود ندارد.");
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == studentId)
                   ?? throw new NotFoundException("دانش‌آموز یافت نشد.");

        var events = await _db.ExamEvents
            .Where(e => e.SessionId == session.Id)
            .OrderBy(e => e.ReceivedAtUtc)
            .ToListAsync();

        return new StudentReportDto(examId, studentId, user.FullName,
            session.Status.ToString(),
            session.FirstJoinAtUtc, session.EndedAtUtc,
            events.Count(e => e.Type == ExamEventType.InternetLost),
            events.Count(e => e.Type == ExamEventType.AppExit),
            events.Count(e => e.Type == ExamEventType.ScreenShareStopped),
            events.Count(e => e.Type == ExamEventType.ClockAnomaly),
            events.Select(e => new ReportEventDto(e.EventId, TypeFa(e.Type), e.ClientTimeUtc, e.ReceivedAtUtc, e.Payload)).ToList());
    }

    public async Task<ClassReportDto> GetExamReportAsync(Guid examId)
    {
        var exam = await _db.Exams.FirstOrDefaultAsync(e => e.Id == examId)
                   ?? throw new NotFoundException("آزمون یافت نشد.");
        var sessions = await _db.ExamSessions.Where(s => s.ExamId == examId).ToListAsync();
        var studentIds = sessions.Select(s => s.StudentId).ToHashSet();
        var users = await _db.Users.Where(u => studentIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id);
        var events = await _db.ExamEvents.Where(e => e.ExamId == examId).OrderBy(e => e.ReceivedAtUtc).ToListAsync();
        var eventsBySession = events.ToLookup(e => e.SessionId);

        var students = sessions.OrderBy(s =>
            users.GetValueOrDefault(s.StudentId)?.FullName ?? "?").Select(s =>
        {
            users.TryGetValue(s.StudentId, out var user);
            var evts = eventsBySession[s.Id].ToList();
            return new StudentReportDto(examId, s.StudentId, user?.FullName ?? "?", s.Status.ToString(),
                s.FirstJoinAtUtc, s.EndedAtUtc,
                evts.Count(e => e.Type == ExamEventType.InternetLost),
                evts.Count(e => e.Type == ExamEventType.AppExit),
                evts.Count(e => e.Type == ExamEventType.ScreenShareStopped),
                evts.Count(e => e.Type == ExamEventType.ClockAnomaly),
                evts.Select(e => new ReportEventDto(e.EventId, TypeFa(e.Type), e.ClientTimeUtc, e.ReceivedAtUtc, e.Payload)).ToList());
        }).ToList();

        _log.LogInformation("گزارش آزمون {ExamId} با {Count} دانش‌آموز ساخته شد", examId, students.Count);
        return new ClassReportDto(examId, exam.Title, students);
    }

    public async Task<List<StudentHistoryItem>> GetStudentHistoryAsync(Guid studentId)
    {
        var sessions = await _db.ExamSessions.Where(s => s.StudentId == studentId)
            .Join(_db.Exams, s => s.ExamId, e => e.Id, (s, e) => new { s, e })
            .OrderByDescending(x => x.e.CreatedAtUtc)
            .ToListAsync();

        var examIds = sessions.Select(x => x.e.Id).ToList();
        var counts = await _db.ExamEvents
            .Where(e => e.StudentId == studentId && examIds.Contains(e.ExamId))
            .ToListAsync();

        return sessions.Select(x => new StudentHistoryItem(
            x.e.Id, x.e.Title,
            x.e.Status.ToString(),
            x.e.StartedAtUtc, x.e.EndAtUtc,
            x.s.Status.ToString(),
            counts.Count(c => c.ExamId == x.e.Id && c.Type == ExamEventType.InternetLost),
            counts.Count(c => c.ExamId == x.e.Id && c.Type == ExamEventType.AppExit)
        )).ToList();
    }
}
