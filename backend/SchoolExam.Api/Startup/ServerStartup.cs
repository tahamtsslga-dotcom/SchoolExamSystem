using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using SchoolExam.Core.Interfaces;
using SchoolExam.Infrastructure;
using SchoolExam.Infrastructure.Engine;
using SchoolExam.Infrastructure.Hubs;
using SchoolExam.Infrastructure.Persistence;
using SchoolExam.Infrastructure.Services;
using SchoolExam.Infrastructure.Workers;

namespace SchoolExam.Api.Startup;

// ===== پیکربندی سرور =====
// این Startup هم برای سرور مستقل (Program.cs) و هم برای میزبانی درون‌فرآیندی در برنامه ویندوز استفاده می‌شود.
public class ServerStartup
{
    public IConfiguration Configuration { get; }

    public ServerStartup(IConfiguration configuration) => Configuration = configuration;

    public void ConfigureServices(IServiceCollection services)
    {
        // تضمین وجود کلید JWT و پوشه‌ها قبل از ساخت سرویس‌ها
        // v1.1.1: مهاجرت از ProgramData به LocalAppData + اطمینان از نوشتن‌پذیری
        // (قبل از هر نوشتن — همگام، تا خطا با پیام راهنما بالا بیاید)
        ExamPaths.EnsureWritableDataDir();
        var secret = DbInitializer.EnsureJwtSecretSync();
        services.AddSingleton(new JwtSecret(secret));

        var cs = $"Data Source={ExamPaths.GetDbPath()};Cache=Shared";
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(cs));

        // سرویس‌های سامانه
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IExamSessionEngine, ExamSessionEngine>();
        services.AddScoped<IFileStorageService, FileStorageService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IBackupService, BackupService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IClassCodeService, ClassCodeService>();
        services.AddHostedService<ExamExpirationWorker>();

        // CORS باز برای شبکه داخلی مدرسه (کلاینت‌ها از IPهای مختلف LAN وصل می‌شوند)
        services.AddCors(o => o.AddPolicy("lan", p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

        // JWT — توکن در هدر یا (برای WebSocket) در Query String پذیرفته می‌شود
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = "SchoolExamSystem",
                    ValidateAudience = true,
                    ValidAudience = "SchoolExamSystem",
                    IssuerSigningKey = new SymmetricSecurityKey(Convert.FromBase64String(secret)),
                    ValidateIssuerSigningKey = true,
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
                o.Events = new JwtBearerEvents
                {
                    OnMessageReceived = ctx =>
                    {
                        var token = ctx.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs/exam"))
                            ctx.Token = token;
                        return Task.CompletedTask;
                    }
                };
            });
        services.AddAuthorization();

        services.AddControllers().AddJsonOptions(o =>
        {
            o.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        });

        // SignalR — فریم‌های JPEG می‌توانند بزرگ باشند؛ سقف پیام دریافتی ۱۰ مگابایت
        services.AddSignalR(o =>
        {
            o.MaximumReceiveMessageSize = 10 * 1024 * 1024;
            o.EnableDetailedErrors = true;
            o.KeepAliveInterval = TimeSpan.FromSeconds(15);
        });

        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc("v1", new OpenApiInfo { Title = "SchoolExamSystem API", Version = "v1" });
            c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "توکن JWT دریافتی از /api/auth/login"
            });
            c.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
                    Array.Empty<string>()
                }
            });
        });
    }

    public void Configure(IApplicationBuilder app, IWebHostEnvironment env, AppDbContext db)
    {
        // آماده‌سازی دیتابیس (جدول‌ها + حساب اولیه معلم) در زمان راه‌اندازی
        DbInitializer.InitializeAsync(db).GetAwaiter().GetResult();

        app.UseMiddleware<ExceptionMappingMiddleware>();
        app.UseSwagger();
        app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "SchoolExamSystem v1"));
        app.UseRouting();
        app.UseCors("lan");
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseEndpoints(e =>
        {
            e.MapControllers();
            e.MapHub<ExamHub>("/hubs/exam");
        });
    }
}

// نگاشت استثناهای دامنه به کدهای HTTP مناسب
public class ExceptionMappingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMappingMiddleware> _log;

    public ExceptionMappingMiddleware(RequestDelegate next, ILogger<ExceptionMappingMiddleware> log)
    {
        _next = next;
        _log = log;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await _next(ctx);
        }
        catch (Core.Interfaces.ExamLockedException ex)
        {
            await WriteAsync(ctx, 423, ex.Message);
        }
        catch (Core.Interfaces.ForbiddenException ex)
        {
            await WriteAsync(ctx, 403, ex.Message);
        }
        catch (Core.Interfaces.NotFoundException ex)
        {
            await WriteAsync(ctx, 404, ex.Message);
        }
        catch (Core.Interfaces.ValidationException ex)
        {
            await WriteAsync(ctx, 400, ex.Message);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "خطای غیرمنتظره در {Path}", ctx.Request.Path);
            await WriteAsync(ctx, 500, "خطای داخلی سرور رخ داد.");
        }
    }

    private static async Task WriteAsync(HttpContext ctx, int code, string message)
    {
        if (ctx.Response.HasStarted) return;
        ctx.Response.StatusCode = code;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        await ctx.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(new { message }));
    }
}

// ===== کارخانه ساخت Host =====
// هم سرور مستقل و هم WPF از این کارخانه استفاده می‌کنند تا پیکربندی یکسانی داشته باشند.
public static class ServerHostFactory
{
    public static IHost CreateHost(string[]? args = null, string? urls = null, string? dataDir = null)
    {
        if (!string.IsNullOrEmpty(dataDir))
            Environment.SetEnvironmentVariable(ExamPaths.DataDirEnv, dataDir);

        var builder = Host.CreateDefaultBuilder(args)
            .ConfigureWebHostDefaults(web =>
            {
                web.UseStartup<ServerStartup>();
                web.UseUrls(urls ?? "http://0.0.0.0:5000");
            });
        return builder.Build();
    }
}
