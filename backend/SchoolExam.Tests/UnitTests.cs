using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Dtos;
using SchoolExam.Core.Interfaces;
using SchoolExam.Infrastructure.Engine;
using SchoolExam.Infrastructure.Hubs;
using SchoolExam.Infrastructure.Persistence;
using SchoolExam.Infrastructure.Services;
using Xunit;

namespace SchoolExam.Tests;

// ===== تست‌های واحد موتور آزمون با SQLite درون‌حافظه‌ای =====
public class ExamSessionEngineUnitTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly AppDbContext _db;
    private readonly ExamSessionEngine _engine;
    private readonly IServiceProvider _sp;

    public ExamSessionEngineUnitTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        // سرویس‌ها با Provider واقعی (شامل IHubContext واقعی SignalR)
        var services = new ServiceCollection();
        services.AddSignalR();
        services.AddLogging();
        _sp = services.BuildServiceProvider();

        var settings = new SettingsService(_db, Microsoft.Extensions.Logging.Abstractions.NullLogger<SettingsService>.Instance, new JwtSecret(Convert.ToBase64String(new byte[64])));
        var hubCtx = _sp.GetRequiredService<IHubContext<ExamHub>>();
        _engine = new ExamSessionEngine(_db, hubCtx, settings,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExamSessionEngine>.Instance);

        Seed();
    }

    private Guid _teacherId, _studentId, _classId, _examId;

    private void Seed()
    {
        var teacher = new User { Username = "t1", FullName = "معلم تست", PasswordHash = "x", Role = UserRole.Teacher };
        var student = new User { Username = "s1", FullName = "دانش‌آموز تست", PasswordHash = "x", Role = UserRole.Student };
        var classroom = new Classroom { Name = "کلاس تست", Code = "TESTAB", PasswordHash = "x", TeacherId = teacher.Id };
        _db.Users.AddRange(teacher, student);
        _db.Classrooms.Add(classroom);
        _db.Enrollments.Add(new Enrollment { ClassId = classroom.Id, StudentId = student.Id });
        _db.SaveChanges();
        _teacherId = teacher.Id;
        _studentId = student.Id;
        _classId = classroom.Id;

        var exam = new Exam { Title = "آزمون ۱", ClassId = classroom.Id, CreatedBy = teacher.Id, DurationMinutes = 30 };
        exam.Questions.Add(new Question { ExamId = exam.Id, Order = 1, Text = "سوال اول", Score = 2 });
        _db.Exams.Add(exam);
        _db.SaveChanges();
        _examId = exam.Id;
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }

    [Fact]
    public async Task StartExam_LocksEndTimeOnServer()
    {
        var dto = await _engine.StartExamAsync(_examId, _teacherId, null);
        Assert.Equal("Active", dto.Status);
        Assert.NotNull(dto.EndAtUtc);
        var remaining = (dto.EndAtUtc!.Value - DateTime.UtcNow).TotalMinutes;
        // پایان روی سرور ثبت شده و نزدیک به مدت تعیین‌شده است
        Assert.InRange(remaining, 28, 31);
    }

    [Fact]
    public async Task StartExam_NonOwner_IsForbidden()
    {
        var outsider = Guid.NewGuid();
        await Assert.ThrowsAsync<ForbiddenException>(() => _engine.StartExamAsync(_examId, outsider, null));
    }

    [Fact]
    public async Task JoinSession_BeforeStart_IsLocked()
    {
        // آزمون هنوز شروع نشده → قفل
        await Assert.ThrowsAsync<ExamLockedException>(() => _engine.JoinSessionAsync(_examId, _studentId));
    }

    [Fact]
    public async Task JoinSession_NonEnrolledStudent_IsForbidden()
    {
        var stranger = new User { Username = "s2", FullName = "غریبه", PasswordHash = "x", Role = UserRole.Student };
        _db.Users.Add(stranger);
        await _db.SaveChangesAsync();
        await _engine.StartExamAsync(_examId, _teacherId, null);
        await Assert.ThrowsAsync<ForbiddenException>(() => _engine.JoinSessionAsync(_examId, stranger.Id));
    }

    [Fact]
    public async Task EventSync_IsIdempotent_NoDuplicates()
    {
        await _engine.StartExamAsync(_examId, _teacherId, null);
        var session = await _engine.JoinSessionAsync(_examId, _studentId);

        // یک رویداد اینترنت قطع — دو بار ارسال می‌شود (شبیه‌سازی همگام‌سازی مجدد)
        var ev = new ClientEventDto(Guid.NewGuid().ToString("N"), ExamEventType.InternetLost, DateTime.UtcNow.AddSeconds(-5), null);
        var r1 = await _engine.ProcessEventsAsync(session.SessionId, _studentId, new List<ClientEventDto> { ev });
        var r2 = await _engine.ProcessEventsAsync(session.SessionId, _studentId, new List<ClientEventDto> { ev });

        Assert.Equal(1, r1.Accepted);
        Assert.Equal(0, r1.Duplicated);
        Assert.Equal(0, r2.Accepted);
        Assert.Equal(1, r2.Duplicated);

        var count = await _db.ExamEvents.CountAsync(e => e.ExamId == _examId);
        // فقط: SessionJoined (سرور) + InternetLost (یک‌بار)
        Assert.Equal(2, count);
    }

    [Fact]
    public async Task ClockAnomaly_IsDetectedAndReported()
    {
        await _engine.StartExamAsync(_examId, _teacherId, null);
        var session = await _engine.JoinSessionAsync(_examId, _studentId);

        // زمان کلاینت ۱۰ دقیقه عقب/جلوتر از سرور
        var ev = new ClientEventDto(Guid.NewGuid().ToString("N"), ExamEventType.PaperReceived,
            DateTime.UtcNow.AddMinutes(10), null);
        var r = await _engine.ProcessEventsAsync(session.SessionId, _studentId, new List<ClientEventDto> { ev });

        Assert.Equal(1, r.Accepted);
        var anomaly = await _db.ExamEvents.FirstOrDefaultAsync(e => e.Type == ExamEventType.ClockAnomaly);
        Assert.NotNull(anomaly);
        // رویداد ناهنجاری EventId یکتا و idempotent دارد
        Assert.EndsWith(":CA", anomaly!.EventId);
    }

    [Fact]
    public async Task StopExam_LocksActiveSessions()
    {
        await _engine.StartExamAsync(_examId, _teacherId, null);
        var session = await _engine.JoinSessionAsync(_examId, _studentId);

        await _engine.StopExamAsync(_examId, _teacherId);

        var s = await _db.ExamSessions.FirstAsync(x => x.Id == session.SessionId);
        Assert.Equal(SessionStatus.Locked, s.Status);
        var endedEvent = await _db.ExamEvents.AnyAsync(e => e.Type == ExamEventType.ExamEndedByTeacher);
        Assert.True(endedEvent);
        // پس از قفل، ورود مجدد ناممکن است
        await Assert.ThrowsAsync<ExamLockedException>(() => _engine.JoinSessionAsync(_examId, _studentId));
    }

    [Fact]
    public async Task Monitor_ShowsOnlineAndEvents()
    {
        await _engine.StartExamAsync(_examId, _teacherId, null);
        var session = await _engine.JoinSessionAsync(_examId, _studentId);
        await _engine.SendHeartbeatAsync(session.SessionId, _studentId, "online");

        var monitor = await _engine.GetMonitorAsync(_examId);
        Assert.Single(monitor.Students);
        Assert.True(monitor.Students[0].Online);
        Assert.True(monitor.RemainingSeconds > 0);
    }

    [Fact]
    public async Task ScreenShareState_TrackedOnSession()
    {
        await _engine.StartExamAsync(_examId, _teacherId, null);
        var session = await _engine.JoinSessionAsync(_examId, _studentId);

        var started = new ClientEventDto(Guid.NewGuid().ToString("N"), ExamEventType.ScreenShareStarted, DateTime.UtcNow, null);
        var stopped = new ClientEventDto(Guid.NewGuid().ToString("N"), ExamEventType.ScreenShareStopped, DateTime.UtcNow, null);
        await _engine.ProcessEventsAsync(session.SessionId, _studentId, new List<ClientEventDto> { started, stopped });

        var s = await _db.ExamSessions.FirstAsync(x => x.Id == session.SessionId);
        Assert.False(s.ScreenShareActive);
    }

    [Fact]
    public async Task PaperRequiresEnrollment()
    {
        await _engine.StartExamAsync(_examId, _teacherId, null);
        var stranger = new User { Username = "s3", FullName = "غیرعضو", PasswordHash = "x", Role = UserRole.Student };
        _db.Users.Add(stranger);
        await _db.SaveChangesAsync();
        await Assert.ThrowsAsync<ForbiddenException>(() => _engine.GetPaperAsync(_examId, stranger.Id));

        var paper = await _engine.GetPaperAsync(_examId, _studentId);
        Assert.Single(paper.Questions);
        Assert.True(paper.ServerTimeUtc <= DateTime.UtcNow.AddSeconds(5));
    }
}

// ===== تست سرویس احراز هویت =====
public class AuthServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly AuthService _auth;

    public AuthServiceTests()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        _db.Database.EnsureCreated();
        var settings = new SettingsService(_db, Microsoft.Extensions.Logging.Abstractions.NullLogger<SettingsService>.Instance, new JwtSecret(Convert.ToBase64String(new byte[64])));
        _auth = new AuthService(_db, settings, Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task RegisterAndLogin_Student_Works()
    {
        var user = await _auth.RegisterStudentAsync("علی محمدی", "ali01", "secret123");
        Assert.NotEqual(Guid.Empty, user.Id);

        var resp = await _auth.LoginAsync("ali01", "secret123", UserRole.Student);
        Assert.False(string.IsNullOrEmpty(resp.Token));
        Assert.Equal(UserRole.Student, resp.User.Role);
        Assert.True(resp.ExpiresAtUtc > DateTime.UtcNow);
    }

    [Fact]
    public async Task Login_TeacherAccountViaStudentRole_ShowsRoleSpecificMessage()
    {
        // حساب معلم — همان سناریوی واقعی: معلم در پنل ساخته می‌شود و روی گوشی امتحان می‌شود
        _db.Users.Add(new SchoolExam.Core.Domain.User
        {
            Username = "teacher01",
            FullName = "استاد آزمون",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("secret123"),
            Role = UserRole.Teacher
        });
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<SchoolExam.Core.Interfaces.ForbiddenException>(
            () => _auth.LoginAsync("teacher01", "secret123", UserRole.Student));
        Assert.Contains("معلم", ex.Message);
        Assert.Contains("ثبت‌نام", ex.Message);
        Assert.DoesNotContain("نام کاربری یا رمز عبور اشتباه است", ex.Message);
    }

    [Fact]
    public async Task Login_StudentAccountViaTeacherRole_ShowsRoleSpecificMessage()
    {
        await _auth.RegisterStudentAsync("علی محمدی", "ali02", "secret123");
        var ex = await Assert.ThrowsAsync<SchoolExam.Core.Interfaces.ForbiddenException>(
            () => _auth.LoginAsync("ali02", "secret123", UserRole.Teacher));
        Assert.Contains("دانش‌آموز", ex.Message);
        Assert.DoesNotContain("نام کاربری یا رمز عبور اشتباه است", ex.Message);
    }

    [Fact]
    public async Task Login_WrongPassword_Throws()
    {
        await _auth.RegisterStudentAsync("علی محمدی", "ali02", "secret123");
        await Assert.ThrowsAsync<ForbiddenException>(() => _auth.LoginAsync("ali02", "wrong", UserRole.Student));
    }

    [Fact]
    public async Task Register_DuplicateUsername_Throws()
    {
        await _auth.RegisterStudentAsync("علی محمدی", "ali03", "secret123");
        await Assert.ThrowsAsync<ValidationException>(() => _auth.RegisterStudentAsync("دیگری", "ali03", "secret456"));
    }

    [Fact]
    public async Task ChangePassword_RequiresCorrectCurrent()
    {
        var user = await _auth.RegisterStudentAsync("علی محمدی", "ali04", "secret123");
        await Assert.ThrowsAsync<ForbiddenException>(() => _auth.ChangePasswordAsync(user.Id, "bad", "newpass1"));
        await _auth.ChangePasswordAsync(user.Id, "secret123", "newpass1");
        // رمز جدید باید کار کند
        var resp = await _auth.LoginAsync("ali04", "newpass1", UserRole.Student);
        Assert.False(string.IsNullOrEmpty(resp.Token));
    }

    [Fact]
    public async Task PasswordIsHashed_NotStored()
    {
        var user = await _auth.RegisterStudentAsync("علی محمدی", "ali05", "myplainpass");
        var stored = await _db.Users.FirstAsync(u => u.Id == user.Id);
        Assert.NotEqual("myplainpass", stored.PasswordHash);
        Assert.StartsWith("$2", stored.PasswordHash); // BCrypt
    }
}
