using System.Net;
using System.Text;
using System.Text.Json;
using Panel.Core;
using Panel.Core.Models;
using Panel.Core.ViewModels;
using Xunit;

namespace Panel.Tests;

// ===== تست منطق پنل بدون نیاز به ویندوز/سرور واقعی =====

public class FrameDecoderTests
{
    [Fact]
    public void Decode_ValidBase64_ReturnsBytes()
    {
        var data = Convert.ToBase64String(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }); // امضای JPEG
        var decoded = FrameDecoder.Decode(data);
        Assert.NotNull(decoded);
        Assert.Equal(4, decoded!.Length);
        Assert.Equal(0xFF, decoded[0]);
    }

    [Fact]
    public void Decode_InvalidBase64_ReturnsNull_NoCrash()
    {
        Assert.Null(FrameDecoder.Decode("!!!not-base64!!!"));
        Assert.Null(FrameDecoder.Decode(""));
        Assert.Null(FrameDecoder.Decode(null!));
    }
}

public class EventTypeFaTests
{
    [Theory]
    [InlineData("AppExit", "خروج از برنامه")]
    [InlineData("InternetLost", "قطع اینترنت")]
    [InlineData("ScreenShareStopped", "توقف اشتراک صفحه")]
    [InlineData("ClockAnomaly", "ناهنجاری ساعت دستگاه")]
    [InlineData("Unknown_X", "Unknown_X")]
    public void Of_MapsPersianNames(string type, string expected) =>
        Assert.Equal(expected, EventTypeFa.Of(type));

    [Fact]
    public void IsAlert_FlagsSuspiciousEvents()
    {
        Assert.True(EventTypeFa.IsAlert("AppExit"));
        Assert.True(EventTypeFa.IsAlert("InternetLost"));
        Assert.True(EventTypeFa.IsAlert("ClockAnomaly"));
        Assert.False(EventTypeFa.IsAlert("PaperReceived"));
    }
}

// سرور جعلی برای تست ViewModelها با کلاینت واقعی HTTP
public class FakeServerHandler : HttpMessageHandler
{
    private readonly Dictionary<string, (string Json, HttpStatusCode Code)> _routes = new();
    public List<string> Calls { get; } = new();

    // کلیدها شامل متد HTTP هستند تا POST و GET یک مسیر تداخل نکنند
    public void Map(string path, object response, HttpStatusCode code = HttpStatusCode.OK, string method = "GET") =>
        _routes[$"{method} {path}"] = (JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web)), code);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Calls.Add(request.Method + " " + request.RequestUri!.PathAndQuery);
        var key = $"{request.Method.Method} {request.RequestUri.PathAndQuery.TrimEnd('/')}";
        if (_routes.TryGetValue(key, out var route))
            return new HttpResponseMessage(route.Code)
            {
                Content = new StringContent(route.Json, Encoding.UTF8, "application/json")
            };
        return new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("{\"message\":\"مسیر تستی ثبت نشده\"}", Encoding.UTF8, "application/json")
        };
    }
}

public class DashboardViewModelTests
{
    [Fact]
    public async Task LoadAsync_FillsStatsFromServer()
    {
        var handler = new FakeServerHandler();
        handler.Map("/api/dashboard", new
        {
            classCount = 3, studentCount = 42, teacherCount = 2, examCount = 7,
            activeExams = 1, examsToday = 2, sessionsToday = 33,
            recentExams = new object[] { new { id = "00000000-0000-0000-0000-000000000001", title = "آزمون ۱", className = "دهم", status = "Ended", createdAtUtc = DateTime.UtcNow, studentCount = 12 } }
        });
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://test/") });
        var vm = new DashboardViewModel(api);

        await vm.LoadAsync();

        Assert.Equal(3, vm.ClassCount);
        Assert.Equal(42, vm.StudentCount);
        Assert.Equal(7, vm.ExamCount);
        Assert.Single(vm.RecentExams);
        Assert.Equal("پایان‌یافته", vm.RecentExams[0].Status);
        Assert.Contains("GET /api/dashboard", handler.Calls[0]);
    }
}

public class LoginViewModelTests
{
    [Fact]
    public async Task EmptyInputs_ShowsError_NoRequest()
    {
        var handler = new FakeServerHandler();
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://test/") });
        var main = new MainViewModel(api, new MonitorHubService(), k => throw new InvalidOperationException());
        var vm = main.Login;
        vm.Username = "";
        vm.Password = "";

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.False(string.IsNullOrEmpty(vm.Error));
        Assert.Empty(handler.Calls); // هیچ درخواستی ارسال نشد
    }

    [Fact]
    public async Task WrongPassword_ShowsServerMessage()
    {
        var handler = new FakeServerHandler();
        handler.Map("/api/auth/login", new { message = "نام کاربری یا رمز عبور اشتباه است." }, HttpStatusCode.Forbidden, method: "POST");
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://test/") });
        var main = new MainViewModel(api, new MonitorHubService(), k => throw new InvalidOperationException());
        var vm = main.Login;
        vm.Username = "admin";
        vm.Password = "bad";

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Contains("اشتباه", vm.Error);
        Assert.False(main.IsLoggedIn);
    }

    [Fact]
    public async Task CorrectLogin_SetsSessionAndNavigates()
    {
        var handler = new FakeServerHandler();
        handler.Map("/api/auth/login", new
        {
            token = "fake-jwt",
            expiresAtUtc = DateTime.UtcNow.AddHours(24),
            user = new { id = "00000000-0000-0000-0000-00000000000a", username = "admin", fullName = "مدیر", role = 1 }
        }, method: "POST");
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://test/") });
        var main = new MainViewModel(api, new MonitorHubService(), k => throw new InvalidOperationException());
        var vm = main.Login;
        vm.Username = "admin";
        vm.Password = "admin1234";

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.True(main.IsLoggedIn);
        Assert.Equal("مدیر", main.TeacherName);
        Assert.Equal("fake-jwt", api.Token);
        Assert.Equal(PageKey.Dashboard, main.CurrentPage?.Key);
    }
}

public class ExamsViewModelTests
{
    private static ExamsViewModel Create(ApiClient api) =>
        new(api, null, _ => null);

    [Fact]
    public async Task CreateValidation_MissingTitle_ShowsError()
    {
        var handler = new FakeServerHandler();
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://test/") });
        var vm = Create(api);
        vm.NewTitle = "";
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.Contains("عنوان", vm.Message);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task CreateValidation_EmptyQuestions_ShowsError()
    {
        var handler = new FakeServerHandler();
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://test/") });
        var vm = Create(api);
        vm.NewTitle = "آزمون";
        vm.NewDurationText = "60";
        vm.NewClass = new SchoolExam.Core.Dtos.ClassDto(Guid.NewGuid(), "کلاس تست", "ABC123", Guid.NewGuid(), DateTime.UtcNow, 0, 0);
        vm.Questions.Add(new QuestionDraft { Text = "" }); // سوال خالی
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.Contains("سوال", vm.Message);
    }

    [Fact]
    public async Task RefreshAsync_MapsServerExamsToItems()
    {
        var handler = new FakeServerHandler();
        handler.Map("/api/exams", new object[]
        {
            new { id = "00000000-0000-0000-0000-000000000002", title = "آزمون الف", description = "", classId = "00000000-0000-0000-0000-000000000003", className = "دهم ۱", durationMinutes = 45, status = "Published", questionCount = 3, createdAtUtc = DateTime.UtcNow, startedAtUtc = (DateTime?)null, endAtUtc = (DateTime?)null }
        });
        handler.Map("/api/classes", Array.Empty<object>());
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://test/") });
        var vm = Create(api);

        await vm.RefreshAsync();

        Assert.Single(vm.Exams);
        var e = vm.Exams[0];
        Assert.Equal("منتشرشده", e.StatusFa);
        Assert.True(e.CanStart);
        Assert.False(e.CanStop);
        Assert.Equal(3, e.QuestionCount);
    }

    [Fact]
    public void Tick_UpdatesRemainingForActiveExams()
    {
        var handler = new FakeServerHandler();
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://test/") });
        var vm = Create(api);
        vm.Exams.Add(new ExamItem { Id = Guid.NewGuid(), Title = "فعال", Status = "Active", EndAtUtc = DateTime.UtcNow.AddMinutes(10) });

        vm.TickCommand.Execute(null);

        Assert.NotEqual("—", vm.Exams[0].RemainingFa);
    }
}

public class StudentTileTests
{
    [Fact]
    public void StatusPersianMapping()
    {
        Assert.Equal("در آزمون", new StudentTile { Status = "Active" }.StatusFa);
        Assert.Equal("قفل‌شده", new StudentTile { Status = "Locked" }.StatusFa);
        Assert.Equal("وارد نشده", new StudentTile { Status = "NotStarted" }.StatusFa);
    }

    [Fact]
    public void Notification_RaisesPropertyChanged()
    {
        var tile = new StudentTile();
        var raised = new List<string>();
        tile.PropertyChanged += (_, e) => raised.Add(e.PropertyName!);
        tile.Online = true;
        tile.ScreenShareActive = true;
        Assert.Contains("Online", raised);
        Assert.Contains("ScreenShareActive", raised);
    }
}

// ===== تست مدیریت رمزهای ورود کلاس در ViewModel =====
public class ClassCodeViewModelTests
{
    private static (ApiClient Api, FakeServerHandler Handler) Setup()
    {
        var handler = new FakeServerHandler();
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://test/") });
        return (api, handler);
    }

    private static SchoolExam.Core.Dtos.ClassDto SampleClass() =>
        new(Guid.Parse("00000000-0000-0000-0000-00000000000c"), "کلاس تست", "ABC123", Guid.NewGuid(), DateTime.UtcNow, 0, 0);

    private static object CodeJson(string id, string code, string? label, bool hasPw, int max, int used, bool active) => new
    {
        id, classId = "00000000-0000-0000-0000-00000000000c", code, label, hasPassword = hasPw,
        maxUses = max, usedCount = used, isActive = active, createdAtUtc = DateTime.UtcNow
    };

    [Fact]
    public async Task CreateCode_ShowsGeneratedCodeAndPasswordOnce()
    {
        var (api, handler) = Setup();
        string? sentBody = null;
        handler.Map("/api/classes/00000000-0000-0000-0000-00000000000c/codes",
            new { id = "00000000-0000-0000-0000-000000000001", code = "XYZW9876", password = "ab12cd", label = "گروه ۱", hasPassword = true, maxUses = 10 },
            method: "POST");
        handler.Map("/api/classes/00000000-0000-0000-0000-00000000000c/codes", Array.Empty<object>());
        // شبیه‌سازی ثبت بدنه ارسالی برای بررسی قرارداد
        var vm = new ClassesViewModel(api);
        vm.SelectedClass = SampleClass();
        vm.ShowCodeBuilder = true;
        vm.NewCodeLabel = "گروه ۱";
        vm.NewCodePassword = "ab12cd";
        vm.NewCodeMaxUsesText = "10";

        // FakeServerHandler بدنه را ذخیره نمی‌کند — رفتار VM را با پیام بررسی می‌کنیم
        await vm.CreateCodeCommand.ExecuteAsync(null);

        Assert.Contains("XYZW9876", vm.Message);
        Assert.Contains("ab12cd", vm.Message); // رمز یک‌بار در پیام نمایش داده می‌شود
        Assert.False(vm.ShowCodeBuilder);
    }

    [Fact]
    public async Task CreateCode_InvalidQuota_ShowsError_NoRequest()
    {
        var (api, handler) = Setup();
        var vm = new ClassesViewModel(api);
        vm.SelectedClass = SampleClass();
        vm.NewCodeMaxUsesText = "-5";
        await vm.CreateCommand.ExecuteAsync(null); // اطمینان: کامند کلاس تداخلی ندارد

        vm.NewCodeMaxUsesText = "-5";
        await vm.CreateCodeCommand.ExecuteAsync(null);
        Assert.Contains("سهمیه", vm.Message);
    }

    [Fact]
    public async Task LoadCodes_MapsRowsWithPersianDisplay()
    {
        var (api, handler) = Setup();
        handler.Map("/api/classes/00000000-0000-0000-0000-00000000000c/codes", new object[]
        {
            CodeJson("00000000-0000-0000-0000-000000000001", "XYZW9876", "پسران", true, 10, 3, true),
            CodeJson("00000000-0000-0000-0000-000000000002", "QWERT234", null, false, 0, 0, false)
        });
        var vm = new ClassesViewModel(api);
        vm.SelectedClass = SampleClass();

        await vm.LoadCodesAsync();

        Assert.Equal(2, vm.Codes.Count);
        Assert.Equal("پسران", vm.Codes[0].LabelFa);
        Assert.Equal("دارد", vm.Codes[0].PasswordFa);
        Assert.Equal("3/10", vm.Codes[0].QuotaFa);
        Assert.Equal("فعال", vm.Codes[0].StatusFa);
        Assert.Equal("—", vm.Codes[1].LabelFa);
        Assert.Equal("بدون رمز", vm.Codes[1].PasswordFa);
        Assert.Equal("نامحدود", vm.Codes[1].QuotaFa);
        Assert.Equal("ابطال‌شده", vm.Codes[1].StatusFa);
    }

    [Fact]
    public async Task Revoke_ThenEnable_UpdatesList()
    {
        var (api, handler) = Setup();
        // بعد از ابطال، سرور لیست به‌روزشده برمی‌گرداند
        handler.Map("/api/classes/00000000-0000-0000-0000-00000000000c/codes", new object[]
        {
            CodeJson("00000000-0000-0000-0000-000000000001", "XYZW9876", "پسران", true, 10, 3, false)
        });
        handler.Map("/api/classes/00000000-0000-0000-0000-00000000000c/codes/00000000-0000-0000-0000-000000000001/revoke", new { }, method: "POST");
        var vm = new ClassesViewModel(api);
        vm.SelectedClass = SampleClass();
        await vm.LoadCodesAsync();
        vm.SelectedCode = vm.Codes[0];

        await vm.RevokeCodeCommand.ExecuteAsync(null);

        Assert.Contains("ابطال", vm.Message);
        Assert.Single(vm.Codes);
        Assert.Equal("ابطال‌شده", vm.Codes[0].StatusFa);
    }

    [Fact]
    public async Task ResetPassword_ShowsNewPasswordOnce()
    {
        var (api, handler) = Setup();
        handler.Map("/api/classes/00000000-0000-0000-0000-00000000000c/codes/00000000-0000-0000-0000-000000000001/reset-password",
            new { id = "00000000-0000-0000-0000-000000000001", code = "XYZW9876", password = "new99pw", label = "پسران", hasPassword = true, maxUses = 10 },
            method: "POST");
        handler.Map("/api/classes/00000000-0000-0000-0000-00000000000c/codes", Array.Empty<object>());
        var vm = new ClassesViewModel(api);
        vm.SelectedClass = SampleClass();
        vm.SelectedCode = new ClassCodeRow { Id = Guid.Parse("00000000-0000-0000-0000-000000000001"), Code = "XYZW9876", HasPassword = true };
        vm.NewCodePassword = "new99pw";

        await vm.ResetCodePasswordCommand.ExecuteAsync(null);

        Assert.Contains("new99pw", vm.Message);
        Assert.Contains("ریست", vm.Message);
    }

    [Fact]
    public async Task SaveCodeCards_WritesMasterCodeAndAllEntries()
    {
        var (api, handler) = Setup();
        handler.Map("/api/classes/00000000-0000-0000-0000-00000000000c/codes", new object[]
        {
            CodeJson("00000000-0000-0000-0000-000000000001", "XYZW9876", "پسران", true, 10, 3, true)
        });
        string? savedPath = null;
        var vm = new ClassesViewModel(api, copyToClipboard: null, saveTextFile: (t, n, f) => savedPath = Path.GetTempFileName());
        vm.SelectedClass = SampleClass();
        await vm.LoadCodesAsync();

        await vm.SaveCodeCardsCommand.ExecuteAsync(null);

        Assert.NotNull(savedPath);
        var content = await File.ReadAllTextAsync(savedPath!);
        Assert.Contains("کلاس تست", content);
        Assert.Contains("ABC123", content);            // کد اصلی کلاس
        Assert.Contains("XYZW9876", content);           // رمز ورود
        Assert.Contains("3/10", content);               // سهمیه مصرف
        File.Delete(savedPath!);
    }

    [Fact]
    public void CopyCode_UsesDelegate()
    {
        var (api, _) = Setup();
        string? copied = null;
        var vm = new ClassesViewModel(api, copyToClipboard: t => copied = t);
        vm.SelectedCode = new ClassCodeRow { Id = Guid.NewGuid(), Code = "XYZW9876" };

        vm.CopyCodeCommand.Execute(null);

        Assert.Equal("XYZW9876", copied);
        Assert.Contains("کپی", vm.Message);
    }
}
