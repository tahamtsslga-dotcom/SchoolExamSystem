using Microsoft.EntityFrameworkCore;
using SchoolExam.Core.Domain;
using SchoolExam.Core.Dtos;
using SchoolExam.Infrastructure.Persistence;
using SchoolExam.Core.Interfaces;

namespace SchoolExam.Infrastructure.Services;

// آمار داشبورد معلم — همه شمارش‌ها محدود به کلاس‌ها و آزمون‌های خود معلم است
public class DashboardService : IDashboardService
{
    private readonly AppDbContext _db;

    public DashboardService(AppDbContext db) => _db = db;

    public async Task<DashboardDto> GetDashboardAsync(Guid teacherId)
    {
        var myClassIds = await _db.Classrooms.Where(c => c.TeacherId == teacherId).Select(c => c.Id).ToListAsync();
        var myExams = await _db.Exams.Where(e => myClassIds.Contains(e.ClassId)).ToListAsync();
        var examIds = myExams.Select(e => e.Id).ToList();

        var studentCount = await _db.Enrollments.Where(e => myClassIds.Contains(e.ClassId)).Select(e => e.StudentId).Distinct().CountAsync();
        var teacherCount = await _db.Users.CountAsync(u => u.Role == UserRole.Teacher);

        var todayUtc = DateTime.UtcNow.Date;
        var sessionsToday = await _db.ExamSessions
            .Where(s => examIds.Contains(s.ExamId) && s.FirstJoinAtUtc != null && s.FirstJoinAtUtc.Value >= todayUtc)
            .CountAsync();

        var recentExams = myExams
            .OrderByDescending(e => e.CreatedAtUtc).Take(6).ToList();

        var recent = new List<RecentExamDto>();
        var classNames = await _db.Classrooms.Where(c => myClassIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name);
        foreach (var e in recentExams)
        {
            var count = await _db.ExamSessions.CountAsync(s => s.ExamId == e.Id);
            recent.Add(new RecentExamDto(e.Id, e.Title, classNames.GetValueOrDefault(e.ClassId, "?"), e.Status.ToString(), e.CreatedAtUtc, count));
        }

        return new DashboardDto(
            myClassIds.Count,
            studentCount,
            teacherCount,
            myExams.Count,
            myExams.Count(e => e.Status == ExamStatus.Active),
            myExams.Count(e => e.CreatedAtUtc >= todayUtc),
            sessionsToday,
            recent);
    }
}
