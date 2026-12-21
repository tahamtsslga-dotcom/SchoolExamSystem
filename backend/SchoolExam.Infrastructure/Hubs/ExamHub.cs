using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SchoolExam.Core.Dtos;
using SchoolExam.Infrastructure.Persistence;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Interfaces;

namespace SchoolExam.Infrastructure.Hubs;

// Hub مرکزی ارتباط زنده: اعلان شروع/پایان آزمون، ضربان، رویدادها و فریم‌های اشتراک صفحه
[Authorize]
public class ExamHub : Hub
{
    public const string TeacherGroup = "teachers";
    public static string ClassGroup(Guid classId) => $"class-{classId}";
    public static string ExamGroup(Guid examId) => $"exam-{examId}";

    private readonly IExamSessionEngine _engine;
    private readonly AppDbContext _db;

    public ExamHub(IExamSessionEngine engine, AppDbContext db)
    {
        _engine = engine;
        _db = db;
    }

    private Guid UserId => Guid.Parse(Context.User!.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
    private bool IsTeacher => Context.User!.IsInRole(UserRole.Teacher.ToString());

    public override async Task OnConnectedAsync()
    {
        if (IsTeacher)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, TeacherGroup);
        }
        else
        {
            // دانش‌آموز در گروه همه کلاس‌های خودش قرار می‌گیرد تا اعلان شروع آزمون دریافت کند
            var classIds = await _db.Enrollments
                .Where(e => e.StudentId == UserId)
                .Select(e => e.ClassId)
                .ToListAsync();
            foreach (var cid in classIds)
                await Groups.AddToGroupAsync(Context.ConnectionId, ClassGroup(cid));
        }
        await base.OnConnectedAsync();
    }

    // متدهای سمت دانش‌آموز
    public async Task StudentHello(Guid examId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, ExamGroup(examId));
    }

    public async Task Heartbeat(Guid examId, string status)
    {
        var session = await _db.ExamSessions.FirstOrDefaultAsync(s => s.ExamId == examId && s.StudentId == UserId);
        if (session != null)
            await _engine.SendHeartbeatAsync(session.Id, UserId, status);
    }

    public async Task ScreenFrame(Guid examId, string data, int width, int height, long seq, DateTime clientTimeUtc)
    {
        // فریم فقط به گروه معلم ارسال می‌شود؛ ارسال تصویر خام و غیرضروری ممنوع
        await _engine.RelayScreenFrameAsync(UserId, examId, data, width, height, seq, clientTimeUtc);
    }

    // متد سمت معلم — گروه معلم روی اتصال هم اضافه می‌شود؛ این متد برای اطمینان است
    public async Task TeacherJoin()
    {
        if (IsTeacher)
            await Groups.AddToGroupAsync(Context.ConnectionId, TeacherGroup);
    }
}
