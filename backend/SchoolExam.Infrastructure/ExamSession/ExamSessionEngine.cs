using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Dtos;
using SchoolExam.Core.Interfaces;
using SchoolExam.Infrastructure.Hubs;
using SchoolExam.Infrastructure.Persistence;

namespace SchoolExam.Infrastructure.Engine;

// ===== ExamSessionEngine — موتور مرکزی مدیریت چرخه آزمون =====
// مسئول: شروع/پایان آزمون، تایمر مرکزی سمت سرور، ثبت حضور، پردازش idempotent رویدادها،
// تشخیص ناهنجاری ساعت، و انتشار لحظه‌ای وضعیت به پنل معلم از طریق SignalR.
public class ExamSessionEngine : IExamSessionEngine
{
    private readonly AppDbContext _db;
    private readonly IHubContext<ExamHub> _hub;
    private readonly ISettingsService _settings;
    private readonly ILogger<ExamSessionEngine> _log;

    // عملیات حساس (شروع/پایان/ورود) سریال می‌شوند — سرور تک‌پردازشی روی SQLite است
    private static readonly SemaphoreSlim EngineLock = new(1, 1);

    public ExamSessionEngine(AppDbContext db, IHubContext<ExamHub> hub, ISettingsService settings, ILogger<ExamSessionEngine> log)
    {
        _db = db;
        _hub = hub;
        _settings = settings;
        _log = log;
    }

    // ---------- شروع آزمون: تایمر روی ساعت سرور قفل می‌شود ----------
    public async Task<ExamDto> StartExamAsync(Guid examId, Guid teacherId, int? durationMinutesOverride)
    {
        await EngineLock.WaitAsync();
        try
        {
            var exam = await _db.Exams.Include(e => e.Questions)
                            .FirstOrDefaultAsync(e => e.Id == examId)
                        ?? throw new NotFoundException("آزمون یافت نشد.");
            if (exam.CreatedBy != teacherId) throw new ForbiddenException("این آزمون متعلق به شما نیست.");
            if (exam.Status == ExamStatus.Active) return ToDto(exam); // فراخوانی مجدد بی‌اثر (idempotent)
            if (exam.Status == ExamStatus.Ended) throw new ValidationException("آزمون قبلاً پایان یافته است.");

            var duration = durationMinutesOverride ?? exam.DurationMinutes;
            if (duration <= 0) throw new ValidationException("مدت آزمون نامعتبر است.");

            var now = DateTime.UtcNow;
            exam.Status = ExamStatus.Active;
            exam.StartedAtUtc = now;
            exam.EndAtUtc = now.AddMinutes(duration); // این مقدار تنها مرجع پایان است

            await _db.SaveChangesAsync();
            _log.LogInformation("آزمون {ExamId} شروع شد؛ پایان: {EndAt}", examId, exam.EndAtUtc);

            var payload = new
            {
                examId,
                title = exam.Title,
                endAtUtc = exam.EndAtUtc,
                serverTimeUtc = DateTime.UtcNow
            };
            await _hub.Clients.Group(ExamHub.ClassGroup(exam.ClassId)).SendAsync("examStarted", payload);
            await _hub.Clients.Group(ExamHub.TeacherGroup).SendAsync("examStarted", payload);
            return ToDto(exam);
        }
        finally { EngineLock.Release(); }
    }

    // ---------- پایان دستی توسط معلم ----------
    public async Task StopExamAsync(Guid examId, Guid teacherId)
    {
        await EngineLock.WaitAsync();
        try
        {
            var exam = await _db.Exams.FirstOrDefaultAsync(e => e.Id == examId)
                        ?? throw new NotFoundException("آزمون یافت نشد.");
            if (exam.CreatedBy != teacherId) throw new ForbiddenException("این آزمون متعلق به شما نیست.");
            if (exam.Status == ExamStatus.Ended) return; // idempotent

            var now = DateTime.UtcNow;
            exam.Status = ExamStatus.Ended;
            exam.EndAtUtc = now;

            // نشست‌های فعال قفل می‌شوند — امکان ادامه کار با آزمون وجود ندارد
            var activeSessions = await _db.ExamSessions.Where(s => s.ExamId == examId && s.Status == SessionStatus.Active).ToListAsync();
            foreach (var s in activeSessions)
            {
                s.Status = SessionStatus.Locked;
                s.EndedAtUtc = now;
                _db.ExamEvents.Add(MakeServerEvent(s, ExamEventType.ExamEndedByTeacher, now));
            }
            await _db.SaveChangesAsync();
            _log.LogInformation("آزمون {ExamId} توسط معلم پایان داده شد", examId);

            var payload = new { examId, reason = "teacher", serverTimeUtc = DateTime.UtcNow };
            await _hub.Clients.Group(ExamHub.ClassGroup(exam.ClassId)).SendAsync("examEnded", payload);
            await _hub.Clients.Group(ExamHub.TeacherGroup).SendAsync("examEnded", payload);
        }
        finally { EngineLock.Release(); }
    }

    // ---------- ورود دانش‌آموز به آزمون ----------
    public async Task<JoinExamResponse> JoinSessionAsync(Guid examId, Guid studentId)
    {
        await EngineLock.WaitAsync();
        try
        {
            var exam = await _db.Exams.FirstOrDefaultAsync(e => e.Id == examId)
                        ?? throw new NotFoundException("آزمون یافت نشد.");
            var now = DateTime.UtcNow;

            if (exam.Status != ExamStatus.Active || exam.EndAtUtc is not { } endAt || endAt <= now)
                throw new ExamLockedException("آزمون فعال نیست یا مهلت آن به پایان رسیده است.");

            // دانش‌آموز باید عضو کلاس آزمون باشد
            var enrolled = await _db.Enrollments.AnyAsync(e => e.ClassId == exam.ClassId && e.StudentId == studentId);
            if (!enrolled) throw new ForbiddenException("شما عضو کلاس این آزمون نیستید.");

            var session = await _db.ExamSessions.FirstOrDefaultAsync(s => s.ExamId == examId && s.StudentId == studentId);
            if (session == null)
            {
                session = new ExamSession { ExamId = examId, StudentId = studentId, Status = SessionStatus.Active, FirstJoinAtUtc = now };
                _db.ExamSessions.Add(session);
            }
            else
            {
                if (session.Status == SessionStatus.Locked)
                    throw new ExamLockedException("نشست شما قفل شده است.");
                if (session.Status == SessionStatus.NotStarted) session.Status = SessionStatus.Active;
                session.FirstJoinAtUtc ??= now;
            }
            session.LastHeartbeatAtUtc = now;

            _db.ExamEvents.Add(MakeServerEvent(session, ExamEventType.SessionJoined, now));
            await _db.SaveChangesAsync();

            var remaining = (int)Math.Max(0, (endAt - now).TotalSeconds);
            await BroadcastStudentEvent(session, ExamEventType.SessionJoined, now);
            await _hub.Clients.Group(ExamHub.TeacherGroup).SendAsync("presence", new { studentId, examId, online = true });

            return new JoinExamResponse(session.Id, endAt, DateTime.UtcNow, remaining);
        }
        finally { EngineLock.Release(); }
    }

    // ---------- پردازش دسته‌ای رویدادها با شناسه یکتا (همگام‌سازی آفلاین ایمن) ----------
    public async Task<EventsBatchResponse> ProcessEventsAsync(Guid sessionId, Guid studentId, List<ClientEventDto> events)
    {
        var session = await _db.ExamSessions.FirstOrDefaultAsync(s => s.Id == sessionId)
                      ?? throw new NotFoundException("نشست یافت نشد.");
        if (session.StudentId != studentId) throw new ForbiddenException("این نشست متعلق به شما نیست.");

        var threshold = await _settings.GetClockAnomalyThresholdAsync();
        int accepted = 0, duplicated = 0;
        var now = DateTime.UtcNow;

        foreach (var ev in events)
        {
            // شناسه یکتای کلاینت → هیچ رویدادی دو بار ثبت نمی‌شود
            var exists = await _db.ExamEvents.AnyAsync(e => e.EventId == ev.EventId);
            if (exists) { duplicated++; continue; }

            // زمان ثبت توسط کلاینت و زمان دریافت توسط سرور جدا ذخیره می‌شوند
            var clientTime = DateTime.SpecifyKind(ev.ClientTimeUtc, DateTimeKind.Utc);
            _db.ExamEvents.Add(new ExamEvent
            {
                SessionId = sessionId,
                ExamId = session.ExamId,
                StudentId = studentId,
                Type = ev.Type,
                EventId = ev.EventId,
                ClientTimeUtc = clientTime,
                ReceivedAtUtc = now,
                Payload = ev.Payload
            });
            accepted++;

            // وضعیت اشتراک صفحه در نشست به‌روزرسانی می‌شود
            if (ev.Type == ExamEventType.ScreenShareStarted) session.ScreenShareActive = true;
            if (ev.Type == ExamEventType.ScreenShareStopped) session.ScreenShareActive = false;

            await BroadcastStudentEvent(session, ev.Type, now);

            // تشخیص ناهنجاری ساعت: اختلاف بزرگ بین زمان کلاینت و زمان دریافت
            // توجه: این تشخیص قطعی نیست و تضمین امنیتی مطلق ارائه نمی‌دهد (docs/SECURITY-NOTES.md)
            var driftSeconds = Math.Abs((clientTime - now).TotalSeconds);
            if (ev.Type != ExamEventType.ClockAnomaly && driftSeconds > threshold)
            {
                var anomalyId = ev.EventId + ":CA"; // یکتا و idempotent
                if (!await _db.ExamEvents.AnyAsync(e => e.EventId == anomalyId))
                {
                    _db.ExamEvents.Add(new ExamEvent
                    {
                        SessionId = sessionId,
                        ExamId = session.ExamId,
                        StudentId = studentId,
                        Type = ExamEventType.ClockAnomaly,
                        EventId = anomalyId,
                        ClientTimeUtc = clientTime,
                        ReceivedAtUtc = now,
                        Payload = $"{{\"driftSeconds\":{driftSeconds:F0}}}"
                    });
                    await BroadcastStudentEvent(session, ExamEventType.ClockAnomaly, now);
                    _log.LogWarning("ناهنجاری ساعت برای دانش‌آموز {StudentId}: {Drift:F0}s", studentId, driftSeconds);
                }
            }
        }

        await _db.SaveChangesAsync();
        return new EventsBatchResponse(accepted, duplicated);
    }

    // ---------- اعلام پایان از سمت دانش‌آموز ----------
    public async Task FinishSessionAsync(Guid sessionId, Guid studentId)
    {
        var session = await _db.ExamSessions.FirstOrDefaultAsync(s => s.Id == sessionId)
                      ?? throw new NotFoundException("نشست یافت نشد.");
        if (session.StudentId != studentId) throw new ForbiddenException("این نشست متعلق به شما نیست.");
        if (session.Status == SessionStatus.Finished) return; // idempotent
        if (session.Status == SessionStatus.Locked) throw new ExamLockedException("نشست قفل شده است.");

        var now = DateTime.UtcNow;
        session.Status = SessionStatus.Finished;
        session.EndedAtUtc = now;
        _db.ExamEvents.Add(MakeServerEvent(session, ExamEventType.SessionFinished, now));
        await _db.SaveChangesAsync();
        await BroadcastStudentEvent(session, ExamEventType.SessionFinished, now);
        _log.LogInformation("نشست {SessionId} پایان یافت", sessionId);
    }

    public async Task SendHeartbeatAsync(Guid sessionId, Guid studentId, string status)
    {
        var session = await _db.ExamSessions.FirstOrDefaultAsync(s => s.Id == sessionId);
        if (session == null || session.StudentId != studentId) return;
        session.LastHeartbeatAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _hub.Clients.Group(ExamHub.TeacherGroup).SendAsync("presence", new
        {
            studentId,
            examId = session.ExamId,
            online = !string.Equals(status, "offline", StringComparison.OrdinalIgnoreCase)
        });
    }

    // ---------- مانیتورینگ زنده ----------
    public async Task<ExamMonitorDto> GetMonitorAsync(Guid examId)
    {
        var exam = await _db.Exams.FirstOrDefaultAsync(e => e.Id == examId)
                   ?? throw new NotFoundException("آزمون یافت نشد.");
        var timeout = await _settings.GetHeartbeatTimeoutAsync();
        var now = DateTime.UtcNow;

        var sessions = await _db.ExamSessions.Where(s => s.ExamId == examId).ToListAsync();
        var studentIds = sessions.Select(s => s.StudentId).ToHashSet();
        var students = await _db.Users.Where(u => studentIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id);
        var counts = await _db.ExamEvents.Where(e => e.ExamId == examId)
            .GroupBy(e => e.SessionId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        var countMap = counts.ToDictionary(c => c.Key, c => c.Count);

        var items = sessions.Select(s =>
        {
            students.TryGetValue(s.StudentId, out var user);
            return new StudentMonitorDto(
                s.StudentId,
                user?.FullName ?? "?",
                s.Status.ToString(),
                Online: s.LastHeartbeatAtUtc != null && (now - s.LastHeartbeatAtUtc.Value).TotalSeconds < timeout,
                s.ScreenShareActive,
                s.LastHeartbeatAtUtc,
                s.LastScreenFrameAtUtc,
                s.FirstJoinAtUtc,
                countMap.GetValueOrDefault(s.Id, 0));
        }).OrderBy(x => x.FullName).ToList();

        var remaining = exam.EndAtUtc != null ? (int)Math.Max(0, (exam.EndAtUtc.Value - now).TotalSeconds) : 0;
        return new ExamMonitorDto(examId, exam.Title, exam.Status.ToString(), exam.EndAtUtc, now, remaining, items);
    }

    public async Task<List<ExamDto>> GetActiveExamsForStudentAsync(Guid studentId)
    {
        var classIds = await _db.Enrollments.Where(e => e.StudentId == studentId).Select(e => e.ClassId).ToListAsync();
        var now = DateTime.UtcNow;
        var exams = await _db.Exams
            .Include(e => e.Questions)
            .Where(e => classIds.Contains(e.ClassId) && (e.Status == ExamStatus.Published || e.Status == ExamStatus.Active))
            .ToListAsync();

        // Published فقط وقتی در آینده نیست نمایش داده شود؟ خیر — آزمون منتشرشده "در انتظار شروع" است
        return exams.OrderByDescending(e => e.Status == ExamStatus.Active).ThenBy(e => e.StartedAtUtc ?? e.CreatedAtUtc)
            .Select(ToDto).ToList();
    }

    public async Task<ExamPaperDto> GetPaperAsync(Guid examId, Guid studentId)
    {
        var exam = await _db.Exams.Include(e => e.Questions.OrderBy(q => q.Order)).FirstOrDefaultAsync(e => e.Id == examId)
                   ?? throw new NotFoundException("آزمون یافت نشد.");

        // ابتدا عضویت بررسی می‌شود تا وجود/وضعیت آزمون به غیرعضو فاش نشود
        var enrolled = await _db.Enrollments.AnyAsync(e => e.ClassId == exam.ClassId && e.StudentId == studentId);
        if (!enrolled) throw new ForbiddenException("شما عضو کلاس این آزمون نیستید.");

        if (exam.Status == ExamStatus.Draft) throw new ForbiddenException("آزمون هنوز منتشر نشده است.");
        if (exam.Status == ExamStatus.Ended) throw new ExamLockedException("آزمون پایان یافته است.");

        var questions = exam.Questions.Select(q => new ExamPaperQuestion(q.Order, q.Text, q.ImageFileId, q.PdfFileId, q.Score)).ToList();
        var endAt = exam.EndAtUtc ?? DateTime.UtcNow.AddMinutes(exam.DurationMinutes);
        return new ExamPaperDto(examId, exam.Title, exam.Description, endAt, DateTime.UtcNow, questions);
    }

    public async Task RelayScreenFrameAsync(Guid studentId, Guid examId, string data, int width, int height, long seq, DateTime clientTimeUtc)
    {
        var session = await _db.ExamSessions.FirstOrDefaultAsync(s => s.ExamId == examId && s.StudentId == studentId);
        if (session == null) return;
        session.LastScreenFrameAtUtc = DateTime.UtcNow;
        session.ScreenShareActive = true;
        await _db.SaveChangesAsync();

        await _hub.Clients.Group(ExamHub.TeacherGroup).SendAsync("screenFrame", new
        {
            studentId,
            examId,
            data,
            width,
            height,
            seq,
            receivedAtUtc = DateTime.UtcNow
        });
    }

    // ---------- ابزارهای داخلی ----------
    private ExamEvent MakeServerEvent(ExamSession session, ExamEventType type, DateTime when) => new()
    {
        SessionId = session.Id,
        ExamId = session.ExamId,
        StudentId = session.StudentId,
        Type = type,
        EventId = Guid.NewGuid().ToString("N"),
        ClientTimeUtc = when,
        ReceivedAtUtc = when
    };

    private Task BroadcastStudentEvent(ExamSession session, ExamEventType type, DateTime serverTime) =>
        _hub.Clients.Group(ExamHub.TeacherGroup).SendAsync("studentEvent", new
        {
            examId = session.ExamId,
            studentId = session.StudentId,
            type = type.ToString(),
            serverTimeUtc = serverTime
        });

    internal static ExamDto ToDto(Exam e)
    {
        var status = e.Status switch
        {
            ExamStatus.Draft => "Draft",
            ExamStatus.Published => "Published",
            ExamStatus.Active => "Active",
            _ => "Ended"
        };
        return new ExamDto(e.Id, e.Title, e.Description, e.ClassId, "", e.DurationMinutes, status,
            e.Questions?.Count ?? 0, e.CreatedAtUtc, e.StartedAtUtc, e.EndAtUtc);
    }
}
