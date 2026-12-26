using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Dtos;
using SchoolExam.Core.Interfaces;

namespace SchoolExam.Api.Controllers;

public static class CurrentUserExtensions
{
    public static Guid UserId(this ControllerBase c) =>
        Guid.Parse(c.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
    public static bool IsTeacher(this ControllerBase c) => c.User.IsInRole(UserRole.Teacher.ToString());
}

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _auth;
    private readonly SchoolExam.Infrastructure.Persistence.AppDbContext _users;

    public AuthController(IAuthService auth, SchoolExam.Infrastructure.Persistence.AppDbContext users)
    {
        _auth = auth;
        _users = users;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest req) =>
        Ok(await _auth.LoginAsync(req.Username, req.Password, req.Role));

    // v1.3.0: ثبت‌نام باز حذف شد — حساب دانش‌آموز فقط معلم می‌سازد (api/auth/students)

    [HttpPost("teachers")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<UserDto>> CreateTeacher([FromBody] CreateTeacherRequest req) =>
        Ok(await _auth.CreateTeacherAsync(req.FullName, req.Username, req.Password));

    [HttpGet("teachers")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<List<UserDto>>> GetTeachers()
    {
        var users = await _users.Users
            .Where(u => u.Role == UserRole.Teacher && u.IsActive)
            .OrderBy(u => u.FullName).ToListAsync();
        return users.Select(UserDto.From).ToList();
    }

    // ===== v1.3.0: مدیریت دانش‌آموزان — فقط معلم =====
    [HttpGet("students")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<List<UserDto>>> GetStudents()
    {
        var users = await _users.Users
            .Where(u => u.Role == UserRole.Student)
            .OrderBy(u => u.FullName).ToListAsync();
        return users.Select(UserDto.From).ToList();
    }

    [HttpPost("students")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<UserDto>> CreateStudent([FromBody] CreateStudentRequest req) =>
        Ok(await _auth.RegisterStudentAsync(req.FullName, req.Username, req.Password));

    [HttpPost("students/{studentId:guid}/reset-password")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<IActionResult> ResetStudentPassword(Guid studentId, [FromBody] ResetStudentPasswordRequest req)
    {
        await _auth.ResetStudentPasswordAsync(studentId, req.NewPassword);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        var id = this.UserId();
        var fullName = User.FindFirst("fullName")?.Value ?? "";
        var username = User.Identity?.Name ?? "";
        var role = this.IsTeacher() ? UserRole.Teacher : UserRole.Student;
        return Ok(new UserDto(id, username, fullName, role));
    }

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req)
    {
        await _auth.ChangePasswordAsync(this.UserId(), req.CurrentPassword, req.NewPassword);
        return NoContent();
    }
}

[ApiController]
[Route("api/time")]
public class TimeController : ControllerBase
{
    // مرجع ساعت برای همگام‌سازی کلاینت‌ها
    [HttpGet]
    [AllowAnonymous]
    public IActionResult Get() => Ok(new { serverTimeUtc = DateTime.UtcNow });
}
