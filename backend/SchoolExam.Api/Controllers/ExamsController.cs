using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Dtos;
using SchoolExam.Core.Interfaces;
using SchoolExam.Infrastructure.Engine;
using SchoolExam.Infrastructure.Persistence;

namespace SchoolExam.Api.Controllers;

[ApiController]
[Route("api/exams")]
[Authorize]
public class ExamsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IExamSessionEngine _engine;

    public ExamsController(AppDbContext db, IExamSessionEngine engine)
    {
        _db = db;
        _engine = engine;
    }

    private static ExamDto ToDtoWithClass(Exam e, string className) =>
        new(e.Id, e.Title, e.Description, e.ClassId, className, e.DurationMinutes,
            e.Status.ToString(), e.Questions?.Count ?? 0, e.CreatedAtUtc, e.StartedAtUtc, e.EndAtUtc);

    [HttpGet]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<List<ExamDto>>> Get()
    {
        var uid = this.UserId();
        var exams = await _db.Exams.Include(e => e.Questions)
            .Where(e => e.CreatedBy == uid)
            .Join(_db.Classrooms, e => e.ClassId, c => c.Id, (e, c) => new { e, ClassName = c.Name })
            .OrderByDescending(x => x.e.CreatedAtUtc)
            .ToListAsync();
        return exams.Select(x => ToDtoWithClass(x.e, x.ClassName)).ToList();
    }

    [HttpPost]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<ExamDto>> Create([FromBody] CreateExamRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Title)) throw new ValidationException("عنوان آزمون الزامی است.");
        if (req.DurationMinutes <= 0 || req.DurationMinutes > 600)
            throw new ValidationException("مدت آزمون باید بین ۱ تا ۶۰۰ دقیقه باشد.");
        if (req.Questions.Count == 0) throw new ValidationException("حداقل یک سوال لازم است.");

        var classroom = await _db.Classrooms.FirstOrDefaultAsync(c => c.Id == req.ClassId && c.TeacherId == this.UserId())
                        ?? throw new NotFoundException("کلاس یافت نشد.");

        var exam = new Exam
        {
            Title = req.Title.Trim(),
            Description = req.Description?.Trim(),
            ClassId = req.ClassId,
            CreatedBy = this.UserId(),
            DurationMinutes = req.DurationMinutes
        };
        for (int i = 0; i < req.Questions.Count; i++)
        {
            var q = req.Questions[i];
            if (string.IsNullOrWhiteSpace(q.Text) && q.ImageFileId == null && q.PdfFileId == null)
                throw new ValidationException($"سوال {i + 1} خالی است.");
            exam.Questions.Add(new Question
            {
                ExamId = exam.Id,
                Order = i + 1,
                Text = q.Text?.Trim(),
                ImageFileId = q.ImageFileId,
                PdfFileId = q.PdfFileId,
                Score = q.Score <= 0 ? 1 : q.Score
            });
        }
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), ToDtoWithClass(exam, classroom.Name));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateExamRequest req)
    {
        var exam = await _db.Exams.Include(e => e.Questions).FirstOrDefaultAsync(e => e.Id == id && e.CreatedBy == this.UserId())
                   ?? throw new NotFoundException("آزمون یافت نشد.");
        if (exam.Status != ExamStatus.Draft) throw new ValidationException("فقط آزمون در حالت پیش‌نویس قابل ویرایش است.");
        if (req.DurationMinutes <= 0 || req.DurationMinutes > 600)
            throw new ValidationException("مدت آزمون باید بین ۱ تا ۶۰۰ دقیقه باشد.");

        exam.Title = req.Title.Trim();
        exam.Description = req.Description?.Trim();
        exam.DurationMinutes = req.DurationMinutes;

        _db.Questions.RemoveRange(exam.Questions);
        for (int i = 0; i < req.Questions.Count; i++)
        {
            var q = req.Questions[i];
            exam.Questions.Add(new Question
            {
                ExamId = exam.Id,
                Order = i + 1,
                Text = q.Text?.Trim(),
                ImageFileId = q.ImageFileId,
                PdfFileId = q.PdfFileId,
                Score = q.Score <= 0 ? 1 : q.Score
            });
        }
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<IActionResult> Delete(Guid id)
    {
        var exam = await _db.Exams.Include(e => e.Questions).FirstOrDefaultAsync(e => e.Id == id && e.CreatedBy == this.UserId())
                   ?? throw new NotFoundException("آزمون یافت نشد.");
        if (exam.Status == ExamStatus.Active) throw new ValidationException("آزمون فعال را ابتدا پایان دهید.");
        _db.ExamEvents.RemoveRange(_db.ExamEvents.Where(e => e.ExamId == id));
        _db.Grades.RemoveRange(_db.Grades.Where(g => g.ExamId == id));
        _db.ExamSessions.RemoveRange(_db.ExamSessions.Where(s => s.ExamId == id));
        _db.Questions.RemoveRange(exam.Questions);
        _db.Exams.Remove(exam);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id:guid}/publish")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<IActionResult> Publish(Guid id)
    {
        var exam = await _db.Exams.FirstOrDefaultAsync(e => e.Id == id && e.CreatedBy == this.UserId())
                   ?? throw new NotFoundException("آزمون یافت نشد.");
        if (exam.Status != ExamStatus.Draft) throw new ValidationException("این آزمون قبلاً منتشر شده است.");
        if (!await _db.Questions.AnyAsync(q => q.ExamId == id)) throw new ValidationException("آزمون بدون سوال قابل انتشار نیست.");
        exam.Status = ExamStatus.Published;
        exam.PublishedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // شروع آزمون — تایمر مرکزی روی سرور قفل می‌شود
    [HttpPost("{id:guid}/start")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<ExamDto>> Start(Guid id, [FromBody] StartExamRequest? req) =>
        Ok(await _engine.StartExamAsync(id, this.UserId(), req?.DurationMinutesOverride));

    [HttpPost("{id:guid}/stop")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<IActionResult> Stop(Guid id)
    {
        await _engine.StopExamAsync(id, this.UserId());
        return NoContent();
    }

    // مانیتورینگ زنده — وضعیت همه دانش‌آموزان این آزمون
    [HttpGet("{id:guid}/monitor")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<ExamMonitorDto>> Monitor(Guid id) =>
        Ok(await _engine.GetMonitorAsync(id));

    [HttpGet("{id:guid}")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<ExamDto>> GetOne(Guid id)
    {
        var exam = await _db.Exams.Include(e => e.Questions).FirstOrDefaultAsync(e => e.Id == id && e.CreatedBy == this.UserId())
                   ?? throw new NotFoundException("آزمون یافت نشد.");
        var className = await _db.Classrooms.Where(c => c.Id == exam.ClassId).Select(c => c.Name).FirstOrDefaultAsync() ?? "";
        return Ok(ToDtoWithClass(exam, className));
    }

    // ===== سمت دانش‌آموز =====

    // آزمون‌های منتشرشده/فعال کلاس‌های دانش‌آموز
    [HttpGet("active")]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<ActionResult<List<ExamDto>>> Active()
    {
        var uid = this.UserId();
        var classIds = await _db.Enrollments.Where(e => e.StudentId == uid).Select(e => e.ClassId).ToListAsync();
        var classMap = await _db.Classrooms.Where(c => classIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name);
        var exams = await _engine.GetActiveExamsForStudentAsync(uid);
        return exams.Select(e => e with { ClassName = classMap.GetValueOrDefault(e.ClassId, "") }).ToList();
    }

    // ورود به آزمون و دریافت زمان پایان قفل‌شده روی سرور
    [HttpPost("{id:guid}/sessions/join")]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<ActionResult<JoinExamResponse>> JoinSession(Guid id) =>
        Ok(await _engine.JoinSessionAsync(id, this.UserId()));

    // دریافت برگه آزمون (سوالات + آدرس فایل‌ها)
    [HttpGet("paper/{id:guid}")]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<ActionResult<ExamPaperDto>> Paper(Guid id) =>
        Ok(await _engine.GetPaperAsync(id, this.UserId()));
}

[ApiController]
[Route("api/sessions")]
[Authorize(Roles = nameof(UserRole.Student))]
public class SessionsController : ControllerBase
{
    private readonly IExamSessionEngine _engine;

    public SessionsController(IExamSessionEngine engine) => _engine = engine;

    // ارسال دسته‌ای رویدادها — شناسه یکتا در کلاینت تولید می‌شود؛ ارسال مکرر بی‌ضرر است (idempotent)
    [HttpPost("{id:guid}/events")]
    public async Task<ActionResult<EventsBatchResponse>> Events(Guid id, [FromBody] EventsBatchRequest req)
    {
        if (req.Events == null || req.Events.Count == 0) return Ok(new EventsBatchResponse(0, 0));
        if (req.Events.Count > 500) throw new ValidationException("حداکثر ۵۰۰ رویداد در هر درخواست.");
        return Ok(await _engine.ProcessEventsAsync(id, this.UserId(), req.Events));
    }

    [HttpPost("{id:guid}/finish")]
    public async Task<IActionResult> Finish(Guid id)
    {
        await _engine.FinishSessionAsync(id, this.UserId());
        return NoContent();
    }

    [HttpPost("{id:guid}/heartbeat")]
    public async Task<IActionResult> Heartbeat(Guid id, [FromBody] HeartbeatRequest req)
    {
        await _engine.SendHeartbeatAsync(id, this.UserId(), req.Status ?? "online");
        return NoContent();
    }
}
