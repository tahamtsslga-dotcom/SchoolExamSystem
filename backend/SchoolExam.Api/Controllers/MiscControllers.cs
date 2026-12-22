using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Dtos;
using SchoolExam.Core.Interfaces;
using SchoolExam.Infrastructure.Persistence;

namespace SchoolExam.Api.Controllers;

[ApiController]
[Route("api/files")]
[Authorize]
public class FilesController : ControllerBase
{
    private readonly IFileStorageService _storage;

    public FilesController(IFileStorageService storage) => _storage = storage;

    // آپلود تصویر/PDF — فقط معلم
    [HttpPost]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    [RequestSizeLimit(32 * 1024 * 1024)]
    public async Task<ActionResult<FileUploadResponse>> Upload(IFormFile file)
    {
        if (file == null || file.Length == 0) throw new ValidationException("فایلی ارسال نشده است.");
        await using var stream = file.OpenReadStream();
        return Ok(await _storage.SaveAsync(stream, file.FileName, file.ContentType, this.UserId()));
    }

    // دانلود فایل — همه کاربران احرازشده (دانش‌آموز برای دریافت برگه)
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Download(Guid id)
    {
        var (meta, content) = await _storage.OpenAsync(id);
        Response.Headers["Content-Disposition"] = $"inline; filename=\"{Uri.EscapeDataString(meta.FileName)}\"";
        return File(content, meta.ContentType);
    }
}

[ApiController]
[Route("api/reports")]
[Authorize]
public class ReportsController : ControllerBase
{
    private readonly IReportService _reports;

    public ReportsController(IReportService reports) => _reports = reports;

    // گزارش کامل کلاس برای یک آزمون — فقط معلم
    [HttpGet("exam/{examId:guid}")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<ClassReportDto>> ExamReport(Guid examId) =>
        Ok(await _reports.GetExamReportAsync(examId));

    // گزارش مستقل یک دانش‌آموز — فقط معلم
    [HttpGet("exam/{examId:guid}/student/{studentId:guid}")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<StudentReportDto>> StudentReport(Guid examId, Guid studentId) =>
        Ok(await _reports.GetStudentReportAsync(examId, studentId));

    // تاریخچه آزمون‌های خود دانش‌آموز
    [HttpGet("me")]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<ActionResult<List<StudentHistoryItem>>> MyHistory() =>
        Ok(await _reports.GetStudentHistoryAsync(this.UserId()));
}

[ApiController]
[Route("api/grades")]
[Authorize]
public class GradesController : ControllerBase
{
    private readonly AppDbContext _db;

    public GradesController(AppDbContext db) => _db = db;

    [HttpPut]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<GradeDto>> Save([FromBody] SaveGradeRequest req)
    {
        var exam = await _db.Exams.FirstOrDefaultAsync(e => e.Id == req.ExamId && e.CreatedBy == this.UserId())
                   ?? throw new NotFoundException("آزمون یافت نشد.");
        var student = await _db.Users.FirstOrDefaultAsync(u => u.Id == req.StudentId && u.Role == UserRole.Student)
                      ?? throw new NotFoundException("دانش‌آموز یافت نشد.");

        var grade = await _db.Grades.FirstOrDefaultAsync(g => g.ExamId == req.ExamId && g.StudentId == req.StudentId);
        if (grade == null)
        {
            grade = new Grade { ExamId = req.ExamId, StudentId = req.StudentId, GradedBy = this.UserId() };
            _db.Grades.Add(grade);
        }
        grade.Score = req.Score;
        grade.Note = req.Note;
        grade.GradedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return Ok(new GradeDto(grade.Id, grade.ExamId, grade.StudentId, student.FullName, grade.Score, grade.Note, grade.GradedAtUtc));
    }

    [HttpGet("exam/{examId:guid}")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<List<GradeDto>>> ForExam(Guid examId)
    {
        var grades = await _db.Grades.Where(g => g.ExamId == examId)
            .Join(_db.Users, g => g.StudentId, u => u.Id, (g, u) => new GradeDto(g.Id, g.ExamId, g.StudentId, u.FullName, g.Score, g.Note, g.GradedAtUtc))
            .ToListAsync();
        return grades;
    }
}

[ApiController]
[Route("api/settings")]
[Authorize(Roles = nameof(UserRole.Teacher))]
public class SettingsController : ControllerBase
{
    private readonly ISettingsService _settings;

    public SettingsController(ISettingsService settings) => _settings = settings;

    [HttpGet]
    public async Task<ActionResult<ServerSettingsDto>> Get() => Ok(await _settings.GetServerSettingsAsync());

    [HttpPut]
    public async Task<IActionResult> Update([FromBody] UpdateServerSettingsRequest req)
    {
        await _settings.UpdateServerSettingsAsync(req);
        return NoContent();
    }

    // v1.2.0: تنظیمات تونل ابری — توکن هرگز کامل از API برنمی‌گردد
    [HttpGet("tunnel")]
    public async Task<ActionResult<TunnelSettingsDto>> GetTunnel() => Ok(await _settings.GetTunnelSettingsAsync());

    [HttpPut("tunnel")]
    public async Task<ActionResult<TunnelSettingsDto>> UpdateTunnel([FromBody] UpdateTunnelSettingsRequest req)
    {
        await _settings.UpdateTunnelSettingsAsync(req);
        return Ok(await _settings.GetTunnelSettingsAsync());
    }
}

[ApiController]
[Route("api/backup")]
[Authorize(Roles = nameof(UserRole.Teacher))]
public class BackupController : ControllerBase
{
    private readonly IBackupService _backup;

    public BackupController(IBackupService backup) => _backup = backup;

    [HttpPost]
    public async Task<IActionResult> Create()
    {
        var (name, size) = await _backup.CreateBackupAsync();
        return Ok(new { fileName = name, size });
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var list = await _backup.ListBackupsAsync();
        return Ok(list.Select(b => new { fileName = b.Item1, size = b.Item2, createdAtUtc = b.Item3 }));
    }
}

[ApiController]
[Route("api/dashboard")]
[Authorize(Roles = nameof(UserRole.Teacher))]
public class DashboardController : ControllerBase
{
    private readonly IDashboardService _dashboard;

    public DashboardController(IDashboardService dashboard) => _dashboard = dashboard;

    [HttpGet]
    public async Task<ActionResult<DashboardDto>> Get() => Ok(await _dashboard.GetDashboardAsync(this.UserId()));
}
