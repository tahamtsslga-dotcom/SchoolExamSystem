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

    public void Map(string path, object response, HttpStatusCode code = HttpStatusCode.OK) =>
        _routes[path] = (JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web)), code);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Calls.Add(request.Method + " " + request.RequestUri!.PathAndQuery);
        var key = request.RequestUri.PathAndQuery.TrimEnd('/');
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
        var vm = main.CreateLogin();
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
        handler.Map("/api/auth/login", new { message = "نام کاربری یا رمز عبور اشتباه است." }, HttpStatusCode.Forbidden);
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://test/") });
        var main = new MainViewModel(api, new MonitorHubService(), k => throw new InvalidOperationException());
        var vm = main.CreateLogin();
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
        });
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://test/") });
        var main = new MainViewModel(api, new MonitorHubService(), k => throw new InvalidOperationException());
        var vm = main.CreateLogin();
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
