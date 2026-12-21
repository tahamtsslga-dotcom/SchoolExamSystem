using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Dtos;
using SchoolExam.Infrastructure.Persistence;
using SchoolExam.Core.Interfaces;

namespace SchoolExam.Api.Controllers;

[ApiController]
[Route("api/classes")]
[Authorize]
public class ClassesController : ControllerBase
{
    private readonly AppDbContext _db;

    public ClassesController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<List<ClassDto>>> Get()
    {
        var uid = this.UserId();
        if (this.IsTeacher())
        {
            var classes = await _db.Classrooms.Where(c => c.TeacherId == uid).OrderBy(c => c.Name).ToListAsync();
            var result = new List<ClassDto>();
            foreach (var c in classes)
            {
                var students = await _db.Enrollments.CountAsync(e => e.ClassId == c.Id);
                var exams = await _db.Exams.CountAsync(e => e.ClassId == c.Id);
                result.Add(ClassDto.From(c, students, exams));
            }
            return result;
        }
        else
        {
            var classes = await _db.Enrollments.Where(e => e.StudentId == uid)
                .Join(_db.Classrooms, e => e.ClassId, c => c.Id, (e, c) => c)
                .OrderBy(c => c.Name).ToListAsync();
            return classes.Select(c => ClassDto.From(c, 0, 0)).ToList();
        }
    }

    [HttpPost]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<ClassDto>> Create([FromBody] CreateClassRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new ValidationException("نام کلاس الزامی است.");
        if (string.IsNullOrWhiteSpace(req.Password) || req.Password.Length < 4)
            throw new ValidationException("رمز کلاس باید حداقل ۴ کاراکتر باشد.");

        // تولید کد اختصاصی یکتا برای کلاس
        string code;
        do { code = GenerateClassCode(); }
        while (await _db.Classrooms.AnyAsync(c => c.Code == code));

        var classroom = new Classroom
        {
            Name = req.Name.Trim(),
            Code = code,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password),
            TeacherId = this.UserId()
        };
        _db.Classrooms.Add(classroom);
        await _db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), ClassDto.From(classroom, 0, 0));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateClassRequest req)
    {
        var c = await _db.Classrooms.FirstOrDefaultAsync(x => x.Id == id && x.TeacherId == this.UserId())
                ?? throw new NotFoundException("کلاس یافت نشد.");
        if (!string.IsNullOrWhiteSpace(req.Name)) c.Name = req.Name.Trim();
        if (!string.IsNullOrWhiteSpace(req.Password)) c.PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<IActionResult> Delete(Guid id)
    {
        var c = await _db.Classrooms.FirstOrDefaultAsync(x => x.Id == id && x.TeacherId == this.UserId())
                ?? throw new NotFoundException("کلاس یافت نشد.");

        // حذف صریح وابستگی‌ها (حذف آبشاری غیرفعال است)
        var examIds = await _db.Exams.Where(e => e.ClassId == id).Select(e => e.Id).ToListAsync();
        var sessions = await _db.ExamSessions.Where(s => examIds.Contains(s.ExamId)).ToListAsync();
        var sessionIds = sessions.Select(s => s.Id).ToList();
        _db.ExamEvents.RemoveRange(_db.ExamEvents.Where(e => examIds.Contains(e.ExamId)));
        _db.Grades.RemoveRange(_db.Grades.Where(g => examIds.Contains(g.ExamId)));
        _db.ExamSessions.RemoveRange(sessions);
        _db.Questions.RemoveRange(_db.Questions.Where(q => examIds.Contains(q.ExamId)));
        _db.Exams.RemoveRange(_db.Exams.Where(e => e.ClassId == id));
        _db.Enrollments.RemoveRange(_db.Enrollments.Where(e => e.ClassId == id));
        _db.Classrooms.Remove(c);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // عضویت دانش‌آموز با کد + رمز کلاس
    [HttpPost("join")]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<ActionResult<ClassDto>> Join([FromBody] JoinClassRequest req)
    {
        var c = await _db.Classrooms.FirstOrDefaultAsync(x => x.Code == req.Code.Trim().ToUpperInvariant())
                ?? throw new NotFoundException("کلاسی با این کد پیدا نشد.");
        if (!BCrypt.Net.BCrypt.Verify(req.Password, c.PasswordHash))
            throw new ForbiddenException("رمز کلاس اشتباه است.");

        var uid = this.UserId();
        var exists = await _db.Enrollments.AnyAsync(e => e.ClassId == c.Id && e.StudentId == uid);
        if (!exists)
        {
            _db.Enrollments.Add(new Enrollment { ClassId = c.Id, StudentId = uid });
            await _db.SaveChangesAsync();
        }
        return Ok(ClassDto.From(c, 0, 0));
    }

    [HttpGet("{id:guid}/students")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<List<StudentDto>>> Students(Guid id)
    {
        var c = await _db.Classrooms.FirstOrDefaultAsync(x => x.Id == id && x.TeacherId == this.UserId())
                ?? throw new NotFoundException("کلاس یافت نشد.");
        var students = await _db.Enrollments.Where(e => e.ClassId == c.Id)
            .Join(_db.Users, e => e.StudentId, u => u.Id, (e, u) => new StudentDto(u.Id, u.FullName, u.Username, e.JoinedAtUtc))
            .OrderBy(s => s.FullName)
            .ToListAsync();
        return students;
    }

    [HttpDelete("{id:guid}/students/{studentId:guid}")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<IActionResult> RemoveStudent(Guid id, Guid studentId)
    {
        var e = await _db.Enrollments.FirstOrDefaultAsync(x => x.ClassId == id && x.StudentId == studentId);
        if (e == null) throw new NotFoundException("این دانش‌آموز عضو کلاس نیست.");
        _db.Enrollments.Remove(e);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static string GenerateClassCode()
    {
        // کد ۶ کاراکتری از حروف/اعداد بدون ابهام (بدون O, 0, 1, I)
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var rng = System.Security.Cryptography.RandomNumberGenerator.Create();
        var bytes = new byte[6];
        rng.GetBytes(bytes);
        return new string(bytes.Select(b => chars[b % chars.Length]).ToArray());
    }
}
