using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using SchoolExam.Core.Domain;
using Xunit;

namespace SchoolExam.Tests;

// هر دو کلاس تست یکپارچه از یک Collection (و یک فکتوری) استفاده می‌کنند تا
// متغیر محیطی SCHOOL_EXAM_DATA_DIR که global است بین اجرای موازی ریس نسازد
[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<ApiFactory> { }

// کارخانه سرور تست با دایرکتوری داده مجزا برای هر اجرا
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dataDir;

    public ApiFactory()
    {
        _dataDir = Path.Combine(Path.GetTempPath(), "seb-tests-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("SCHOOL_EXAM_DATA_DIR", _dataDir);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Directory.Delete(_dataDir, recursive: true); } catch { }
    }
}

// ===== تست یکپارچه کامل: از ثبت‌نام تا قفل آزمون =====
[Collection("api")]
public class EndToEndFlowTests
{
    private readonly ApiFactory _factory;
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public EndToEndFlowTests(ApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<string> LoginTeacher()
    {
        var resp = await _client.PostAsJsonAsync("/api/auth/login",
            new { username = "admin", password = "admin1234", role = (int)UserRole.Teacher });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>(Json);
        return body.GetProperty("token").GetString()!;
    }

    private async Task<(string Token, string Username)> RegisterAndLoginStudent(string username)
    {
        // v1.3.0: حساب دانش‌آموز فقط توسط معلم ساخته می‌شود (ثبت‌نام باز حذف شد)
        var teacherToken = await LoginTeacher();
        var teacherClient = _factory.CreateClient();
        teacherClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var resp = await teacherClient.PostAsJsonAsync("/api/auth/students",
            new { fullName = "دانش‌آموز " + username, username, password = "pass1234" });
        Assert.True(resp.IsSuccessStatusCode, await resp.Content.ReadAsStringAsync());
        resp = await _client.PostAsJsonAsync("/api/auth/login",
            new { username, password = "pass1234", role = (int)UserRole.Student });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>(Json);
        return (body.GetProperty("token").GetString()!, username);
    }

    private static HttpClient WithToken(ApiFactory factory, string token)
    {
        // هر HttpClient تازه با همان سرور تست ساخته می‌شود
        var c = factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    [Fact]
    public async Task FullExamLifecycle_WorksWithRealServer()
    {
        // ---------- ۱. حساب‌ها ----------
        var teacherToken = await LoginTeacher();
        var (studentToken, studentUsername) = await RegisterAndLoginStudent("std" + Guid.NewGuid().ToString("N")[..6]);
        var teacher = WithToken(_factory, teacherToken);
        var student = WithToken(_factory, studentToken);

        // ---------- ۲. کلاس ----------
        var classResp = await teacher.PostAsJsonAsync("/api/classes", new { name = "پایه دهم ریاضی", password = "cls1234" });
        Assert.Equal(HttpStatusCode.Created, classResp.StatusCode);
        var classBody = await classResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        var classId = Guid.Parse(classBody.GetProperty("id").GetString()!);
        var classCode = classBody.GetProperty("code").GetString()!;

        // ---------- ۳. آپلود فایل تصویر سوال ----------
        // یک PNG کوچک واقعی (۱×۱)
        byte[] png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
                       0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
                       0x89, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x44, 0x41, 0x54, 0x78, 0x9C, 0x62, 0x00, 0x01, 0x00, 0x00,
                       0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82 };
        using var fileContent = new ByteArrayContent(png);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        using var form = new MultipartFormDataContent();
        form.Add(fileContent, "file", "question.png");
        var uploadResp = await teacher.PostAsync("/api/files", form);
        Assert.Equal(HttpStatusCode.OK, uploadResp.StatusCode);
        var uploadBody = await uploadResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        var fileId = Guid.Parse(uploadBody.GetProperty("fileId").GetString()!);

        // ---------- ۴. عضویت دانش‌آموز با کد + رمز ----------
        var joinResp = await student.PostAsJsonAsync("/api/classes/join", new { code = classCode, password = "cls1234" });
        Assert.Equal(HttpStatusCode.OK, joinResp.StatusCode);

        // رمز اشتباه رد می‌شود
        var badJoin = await student.PostAsJsonAsync("/api/classes/join", new { code = classCode, password = "wrong" });
        Assert.Equal(HttpStatusCode.Forbidden, badJoin.StatusCode);

        // ---------- ۵. ساخت آزمون ----------
        var examResp = await teacher.PostAsJsonAsync("/api/exams", new
        {
            title = "آزمون فصل ۱ ریاضی",
            description = "توصیف آزمون",
            classId = classId.ToString(),
            durationMinutes = 30,
            questions = new object[] { new { text = "حاصل ۲+۲ چند است؟", imageFileId = fileId.ToString(), pdfFileId = (string?)null, score = 5 } }
        });
        Assert.Equal(HttpStatusCode.Created, examResp.StatusCode);
        var examBody = await examResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        var examId = Guid.Parse(examBody.GetProperty("id").GetString()!);

        // ---------- ۶. دریافت برگه قبل از انتشار → ممنوع ----------
        var earlyPaper = await student.GetAsync($"/api/exams/paper/{examId}");
        Assert.Equal(HttpStatusCode.Forbidden, earlyPaper.StatusCode);

        // ---------- ۷. انتشار و مشاهده در لیست دانش‌آموز ----------
        var publishResp = await teacher.PostAsync($"/api/exams/{examId}/publish", null);
        Assert.Equal(HttpStatusCode.NoContent, publishResp.StatusCode);
        var activeResp = await student.GetAsync("/api/exams/active");
        Assert.Equal(HttpStatusCode.OK, activeResp.StatusCode);
        var activeList = await activeResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.True(activeList.GetArrayLength() >= 1);

        // ---------- ۸. زمان سرور برای همگام‌سازی ----------
        var timeResp = await _client.GetAsync("/api/time");
        Assert.True(timeResp.IsSuccessStatusCode);

        // ---------- ۹. شروع آزمون ----------
        var startResp = await teacher.PostAsJsonAsync($"/api/exams/{examId}/start", new { });
        Assert.Equal(HttpStatusCode.OK, startResp.StatusCode);
        var startBody = await startResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("Active", startBody.GetProperty("status").GetString());

        // ---------- ۱۰. ورود به آزمون ----------
        var joinExam = await student.PostAsJsonAsync($"/api/exams/{examId}/sessions/join", new { });
        Assert.Equal(HttpStatusCode.OK, joinExam.StatusCode);
        var sessionBody = await joinExam.Content.ReadFromJsonAsync<JsonElement>(Json);
        var sessionId = Guid.Parse(sessionBody.GetProperty("sessionId").GetString()!);
        Assert.True(sessionBody.GetProperty("durationRemainingSeconds").GetInt32() > 0);

        // ---------- ۱۱. دریافت برگه ----------
        var paperResp = await student.GetAsync($"/api/exams/paper/{examId}");
        Assert.Equal(HttpStatusCode.OK, paperResp.StatusCode);
        var paper = await paperResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.True(paper.GetProperty("questions").GetArrayLength() == 1);

        // ---------- ۱۲. رویدادها + همگام‌سازی تکراری (idempotent) ----------
        var eventId1 = Guid.NewGuid().ToString("N");
        var eventId2 = Guid.NewGuid().ToString("N");
        async Task<JsonElement> SendEvents() =>
            await (await student.PostAsJsonAsync($"/api/sessions/{sessionId}/events", new
            {
                events = new object[]
                {
                    new { eventId = eventId1, type = (int)ExamEventType.InternetLost, clientTimeUtc = DateTime.UtcNow },
                    new { eventId = eventId2, type = (int)ExamEventType.InternetRestored, clientTimeUtc = DateTime.UtcNow }
                }
            })).Content.ReadFromJsonAsync<JsonElement>(Json);

        var first = await SendEvents();
        Assert.Equal(2, first.GetProperty("accepted").GetInt32());
        var second = await SendEvents(); // ارسال مجدد همان شناسه‌ها
        Assert.Equal(0, second.GetProperty("accepted").GetInt32());
        Assert.Equal(2, second.GetProperty("duplicated").GetInt32());

        // ---------- ۱۳. مانیتورینگ معلم ----------
        var monitorResp = await teacher.GetAsync($"/api/exams/{examId}/monitor");
        Assert.Equal(HttpStatusCode.OK, monitorResp.StatusCode);
        var monitor = await monitorResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.True(monitor.GetProperty("students").GetArrayLength() == 1);
        Assert.True(monitor.GetProperty("remainingSeconds").GetInt32() > 0);

        // ---------- ۱۴. گزارش — بدون رویداد تکراری ----------
        var reportResp = await teacher.GetAsync($"/api/reports/exam/{examId}");
        Assert.Equal(HttpStatusCode.OK, reportResp.StatusCode);
        var report = await reportResp.Content.ReadFromJsonAsync<JsonElement>(Json);
        var studentReport = report.GetProperty("students")[0];
        // SessionJoined (سرور) + ۲ رویداد اینترنت — درست ۳ رویداد
        Assert.Equal(3, studentReport.GetProperty("events").GetArrayLength());
        Assert.Equal(1, studentReport.GetProperty("internetLostCount").GetInt32());

        // ---------- ۱۵. ثبت نمره ----------
        var gradeResp = await teacher.PutAsJsonAsync("/api/grades", new { examId = examId.ToString(), studentId = studentReport.GetProperty("studentId").GetString(), score = 18.5, note = "خوب" });
        Assert.Equal(HttpStatusCode.OK, gradeResp.StatusCode);

        // ---------- ۱۶. پایان دستی آزمون → قفل کامل ----------
        var stopResp = await teacher.PostAsync($"/api/exams/{examId}/stop", null);
        Assert.Equal(HttpStatusCode.NoContent, stopResp.StatusCode);

        var lockedPaper = await student.GetAsync($"/api/exams/paper/{examId}");
        Assert.Equal(423, (int)lockedPaper.StatusCode);
        var rejoin = await student.PostAsJsonAsync($"/api/exams/{examId}/sessions/join", new { });
        Assert.Equal(423, (int)rejoin.StatusCode);

        // ---------- ۱۷. دانش‌آموز خارج از کلاس دسترسی ندارد ----------
        var (otherToken, _) = await RegisterAndLoginStudent("std" + Guid.NewGuid().ToString("N")[..6]);
        var other = WithToken(_factory, otherToken);
        var foreignPaper = await other.GetAsync($"/api/exams/paper/{examId}");
        var wwwAuth = string.Join("; ", foreignPaper.Headers.WwwAuthenticate.Select(w => w.ToString()));
        Assert.True(foreignPaper.StatusCode == HttpStatusCode.Forbidden,
            $"foreignPaper: {(int)foreignPaper.StatusCode} www-auth: {wwwAuth}");
        var foreignStart = await other.PostAsJsonAsync($"/api/exams/{examId}/sessions/join", new { });
        Assert.True((int)foreignStart.StatusCode is 403 or 423);
    }

    [Fact]
    public async Task StudentCannotAccessTeacherEndpoints()
    {
        var (token, _) = await RegisterAndLoginStudent("std" + Guid.NewGuid().ToString("N")[..6]);
        var c = WithToken(_factory, token);
        var createClass = await c.PostAsJsonAsync("/api/classes", new { name = "x", password = "1234" });
        Assert.Equal(HttpStatusCode.Forbidden, createClass.StatusCode);
        var upload = await c.PostAsync("/api/files", new MultipartFormDataContent());
        Assert.Equal(HttpStatusCode.Forbidden, upload.StatusCode);
        var dashboard = await c.GetAsync("/api/dashboard");
        Assert.Equal(HttpStatusCode.Forbidden, dashboard.StatusCode);
    }

    [Fact]
    public async Task AnonymousCannotAccessProtectedEndpoints()
    {
        var resp = await _client.GetAsync("/api/classes");
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        var exams = await _client.GetAsync("/api/exams");
        Assert.Equal(HttpStatusCode.Unauthorized, exams.StatusCode);
    }
}
