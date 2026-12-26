using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Interfaces;
using SchoolExam.Infrastructure.Persistence;
using SchoolExam.Infrastructure.Services;
using Xunit;

namespace SchoolExam.Tests;

// ===== v1.3.0: مدیریت دانش‌آموزان توسط معلم — ثبت‌نام باز حذف شده =====
public class StudentAdminTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly AuthService _auth;

    public StudentAdminTests()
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
    public async Task TeacherCreatesStudent_ThenStudentCanLogin()
    {
        var student = await _auth.RegisterStudentAsync("زهرا کریمی", "zahra01", "secret123");
        Assert.Equal(UserRole.Student, student.Role);

        var resp = await _auth.LoginAsync("zahra01", "secret123", UserRole.Student);
        Assert.False(string.IsNullOrEmpty(resp.Token));
        Assert.Equal("زهرا کریمی", resp.User.FullName);
    }

    [Fact]
    public async Task ResetStudentPassword_OldFails_NewWorks()
    {
        var student = await _auth.RegisterStudentAsync("زهرا کریمی", "zahra02", "oldpass1");

        await _auth.ResetStudentPasswordAsync(student.Id, "newpass9");

        await Assert.ThrowsAsync<ForbiddenException>(() => _auth.LoginAsync("zahra02", "oldpass1", UserRole.Student));
        var resp = await _auth.LoginAsync("zahra02", "newpass9", UserRole.Student);
        Assert.NotEmpty(resp.Token);
    }

    [Fact]
    public async Task ResetStudentPassword_UnknownOrTeacherId_Throws()
    {
        var teacher = await _auth.CreateTeacherAsync("استاد آزمون", "tch01", "secret123");
        await Assert.ThrowsAsync<ValidationException>(() => _auth.ResetStudentPasswordAsync(teacher.Id, "whatever1"));
        await Assert.ThrowsAsync<ValidationException>(() => _auth.ResetStudentPasswordAsync(Guid.NewGuid(), "whatever1"));
    }

    [Fact]
    public async Task ResetStudentPassword_ShortPassword_Throws()
    {
        var student = await _auth.RegisterStudentAsync("زهرا کریمی", "zahra03", "secret123");
        await Assert.ThrowsAsync<ValidationException>(() => _auth.ResetStudentPasswordAsync(student.Id, "123"));
    }
}
