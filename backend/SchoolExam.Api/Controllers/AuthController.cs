using Microsoft.AspNetCore.Authorization;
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

    public AuthController(IAuthService auth) => _auth = auth;

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest req) =>
        Ok(await _auth.LoginAsync(req.Username, req.Password, req.Role));

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<UserDto>> Register([FromBody] RegisterStudentRequest req) =>
        Ok(await _auth.RegisterStudentAsync(req.FullName, req.Username, req.Password));

    [HttpPost("teachers")]
    [Authorize(Roles = nameof(UserRole.Teacher))]
    public async Task<ActionResult<UserDto>> CreateTeacher([FromBody] CreateTeacherRequest req) =>
        Ok(await _auth.CreateTeacherAsync(req.FullName, req.Username, req.Password));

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
