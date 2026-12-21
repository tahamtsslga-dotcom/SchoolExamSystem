using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SchoolExam.Core.Domain;
using SchoolExam.Infrastructure.Hubs;
using SchoolExam.Infrastructure.Persistence;

namespace SchoolExam.Infrastructure.Workers;

// ===== نگهبان زمان آزمون =====
// هر ۳ ثانیه آزمون‌های منقضی را پایان می‌دهد: تایمر روی سرور قفل است و قطع اینترنت دانش‌آموز
// تأثیری روی آن ندارد. پس از پایان، نشست‌ها قفل و رویداد پایان ثبت و اطلاع‌رسانی می‌شود.
public class ExamExpirationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHubContext<ExamHub> _hub;
    private readonly ILogger<ExamExpirationWorker> _log;

    public ExamExpirationWorker(IServiceScopeFactory scopeFactory, IHubContext<ExamHub> hub, ILogger<ExamExpirationWorker> log)
    {
        _scopeFactory = scopeFactory;
        _hub = hub;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _log.LogInformation("ExamExpirationWorker فعال شد");
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckExpiredExamsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                // خطای موقت نباید کارگر را متوقف کند
                _log.LogError(ex, "خطا در بررسی انقضای آزمون‌ها");
            }
            try { await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken); }
            catch (OperationCanceledException) { }
        }
    }

    private async Task CheckExpiredExamsAsync(CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;

        var expired = await db.Exams
            .Where(e => e.Status == ExamStatus.Active && e.EndAtUtc != null && e.EndAtUtc <= now)
            .ToListAsync(ct);
        if (expired.Count == 0) return;

        foreach (var exam in expired)
        {
            exam.Status = ExamStatus.Ended;
            var activeSessions = await db.ExamSessions
                .Where(s => s.ExamId == exam.Id && s.Status == SessionStatus.Active)
                .ToListAsync(ct);

            foreach (var s in activeSessions)
            {
                s.Status = SessionStatus.Locked;
                s.EndedAtUtc = now;
                db.ExamEvents.Add(new ExamEvent
                {
                    SessionId = s.Id,
                    ExamId = exam.Id,
                    StudentId = s.StudentId,
                    Type = ExamEventType.ExamEndedByTime,
                    EventId = Guid.NewGuid().ToString("N"),
                    ClientTimeUtc = now,
                    ReceivedAtUtc = now,
                    Payload = "{\"reason\":\"time\"}"
                });
            }
            await db.SaveChangesAsync(ct);
            _log.LogInformation("آزمون {ExamId} به دلیل پایان زمان قفل شد", exam.Id);

            var payload = new { examId = exam.Id, reason = "time", serverTimeUtc = now };
            await _hub.Clients.Group(ExamHub.ClassGroup(exam.ClassId)).SendAsync("examEnded", payload, ct);
            await _hub.Clients.Group(ExamHub.TeacherGroup).SendAsync("examEnded", payload, ct);
        }
    }
}
