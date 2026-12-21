using Microsoft.EntityFrameworkCore;
using SchoolExam.Core.Domain;

namespace SchoolExam.Infrastructure.Persistence;

// DbContext اصلی سامانه — SQLite؛ مدل دامنه مستقل از Provider است تا ارتقا به PostgreSQL ساده باشد
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Classroom> Classrooms => Set<Classroom>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<ExamSession> ExamSessions => Set<ExamSession>();
    public DbSet<ExamEvent> ExamEvents => Set<ExamEvent>();
    public DbSet<Grade> Grades => Set<Grade>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();
    public DbSet<ClassCode> ClassCodes => Set<ClassCode>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        base.OnModelCreating(mb);

        // ایندکس‌های یکتایی حیاتی:
        // EventId یکتاست تا همگام‌سازی چندباره رویداد آفلاین، گزارش تکراری نسازد
        mb.Entity<ExamEvent>().HasIndex(e => e.EventId).IsUnique();
        mb.Entity<User>().HasIndex(u => u.Username).IsUnique();
        mb.Entity<Classroom>().HasIndex(c => c.Code).IsUnique();
        mb.Entity<AppSetting>().HasIndex(s => s.Key).IsUnique();
        mb.Entity<ClassCode>().HasIndex(c => c.Code).IsUnique();
        mb.Entity<ClassCode>().HasIndex(c => c.ClassId);
        mb.Entity<Enrollment>().HasIndex(e => new { e.ClassId, e.StudentId }).IsUnique();
        mb.Entity<ExamSession>().HasIndex(s => new { s.ExamId, s.StudentId }).IsUnique();
        mb.Entity<Grade>().HasIndex(g => new { g.ExamId, g.StudentId }).IsUnique();

        // حذف آبشاری را غیرفعال می‌کنیم — حذف‌ها صریح و کنترل‌شده انجام می‌شوند
        foreach (var fk in mb.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.Restrict;

        mb.Entity<Enrollment>().HasOne<Classroom>().WithMany(c => c.Enrollments)
            .HasForeignKey(e => e.ClassId);

        mb.Entity<Exam>().HasMany(e => e.Questions).WithOne().HasForeignKey(q => q.ExamId);
    }
}
