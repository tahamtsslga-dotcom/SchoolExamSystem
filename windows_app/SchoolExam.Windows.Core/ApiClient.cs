using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SchoolExam.Core.Dtos;

namespace Panel.Core;

// ===== کلاینت تایپ‌دار API =====
// پنل ویندوز از طریق HTTP به سرور (درون‌فرآیندی یا راه‌دور) صحبت می‌کند — همان مسیر موبایل
public class ApiClient
{
    private readonly HttpClient _http;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string? Token { get; private set; }
    public UserDto? CurrentUser { get; private set; }
    public string BaseUrl => _http.BaseAddress?.ToString().TrimEnd('/') ?? "";

    public bool IsAuthenticated => Token != null;

    public ApiClient(HttpClient http) => _http = http;

    public static ApiClient Create(string baseUrl)
    {
        var uri = baseUrl.TrimEnd('/');
        if (!uri.StartsWith("http://") && !uri.StartsWith("https://")) uri = "http://" + uri;
        return new ApiClient(new HttpClient { BaseAddress = new Uri(uri + "/"), Timeout = TimeSpan.FromSeconds(20) });
    }

    private void ApplyAuth()
    {
        _http.DefaultRequestHeaders.Authorization =
            string.IsNullOrEmpty(Token) ? null : new AuthenticationHeaderValue("Bearer", Token);
    }

    private async Task<T> SendAsync<T>(Func<Task<HttpResponseMessage>> call, bool auth = true)
    {
        if (auth) ApplyAuth();
        using var resp = await call();
        var text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            string msg;
            try { msg = JsonDocument.Parse(text).RootElement.GetProperty("message").GetString() ?? ""; }
            catch { msg = $"خطای سرور ({(int)resp.StatusCode})"; }
            throw new ServerException(msg, (int)resp.StatusCode);
        }
        if (string.IsNullOrWhiteSpace(text)) return default!;
        return JsonSerializer.Deserialize<T>(text, Json)!;
    }

    // ---------- احراز هویت ----------
    public async Task<UserDto> LoginAsync(string username, string password)
    {
        var resp = await SendAsync<AuthResponse>(() =>
            _http.PostAsJsonAsync("api/auth/login", new { username, password, role = 1 }, Json));
        Token = resp.Token;
        CurrentUser = resp.User;
        ApplyAuth();
        return resp.User;
    }

    public async Task<UserDto> CreateTeacherAsync(string fullName, string username, string password) =>
        await SendAsync<UserDto>(() => _http.PostAsJsonAsync("api/auth/teachers",
            new { fullName, username, password }, Json));

    public async Task<List<UserDto>> GetTeachersAsync() =>
        await SendAsync<List<UserDto>>(() => _http.GetAsync("api/auth/teachers"));

    // v1.3.0: مدیریت دانش‌آموزان — حساب‌ها فقط معلم می‌سازد
    public async Task<List<UserDto>> GetStudentsAsync() =>
        await SendAsync<List<UserDto>>(() => _http.GetAsync("api/auth/students"));

    public async Task<UserDto> CreateStudentAsync(string fullName, string username, string password) =>
        await SendAsync<UserDto>(() => _http.PostAsJsonAsync("api/auth/students",
            new { fullName, username, password }, Json));

    public async Task ResetStudentPasswordAsync(Guid studentId, string newPassword) =>
        await SendAsync<object>(() => _http.PostAsJsonAsync($"api/auth/students/{studentId}/reset-password",
            new { newPassword }, Json));

    public async Task ChangePasswordAsync(string currentPassword, string newPassword) =>
        await SendAsync<object>(() => _http.PostAsJsonAsync("api/auth/change-password",
            new { currentPassword, newPassword }, Json));

    // ---------- داشبورد ----------
    public async Task<DashboardDto> GetDashboardAsync() =>
        await SendAsync<DashboardDto>(() => _http.GetAsync("api/dashboard"));

    // ---------- کلاس‌ها ----------
    public async Task<List<ClassDto>> GetClassesAsync() =>
        await SendAsync<List<ClassDto>>(() => _http.GetAsync("api/classes"));

    public async Task<ClassDto> CreateClassAsync(string name, string password) =>
        await SendAsync<ClassDto>(() => _http.PostAsJsonAsync("api/classes", new { name, password }, Json));

    public async Task UpdateClassAsync(Guid id, string name, string? password) =>
        await SendAsync<object>(() => _http.PutAsJsonAsync($"api/classes/{id}", new { name, password }, Json));

    public async Task DeleteClassAsync(Guid id) =>
        await SendAsync<object>(() => _http.DeleteAsync($"api/classes/{id}"));

    public async Task<List<StudentDto>> GetClassStudentsAsync(Guid id) =>
        await SendAsync<List<StudentDto>>(() => _http.GetAsync($"api/classes/{id}/students"));

    public async Task RemoveStudentAsync(Guid classId, Guid studentId) =>
        await SendAsync<object>(() => _http.DeleteAsync($"api/classes/{classId}/students/{studentId}"));

    // ---------- رمزهای ورود کلاس ----------
    public async Task<List<ClassCodeDto>> GetClassCodesAsync(Guid classId) =>
        await SendAsync<List<ClassCodeDto>>(() => _http.GetAsync($"api/classes/{classId}/codes"));

    public async Task<ClassCodeCreatedDto> CreateClassCodeAsync(Guid classId, string? label, string? password, int maxUses) =>
        await SendAsync<ClassCodeCreatedDto>(() => _http.PostAsJsonAsync($"api/classes/{classId}/codes",
            new { label, password, maxUses }, Json));

    public async Task<ClassCodeCreatedDto> ResetClassCodePasswordAsync(Guid classId, Guid codeId, string? password) =>
        await SendAsync<ClassCodeCreatedDto>(() => _http.PostAsJsonAsync($"api/classes/{classId}/codes/{codeId}/reset-password",
            new { password }, Json));

    public async Task RevokeClassCodeAsync(Guid classId, Guid codeId) =>
        await SendAsync<object>(() => _http.PostAsync($"api/classes/{classId}/codes/{codeId}/revoke", null));

    public async Task EnableClassCodeAsync(Guid classId, Guid codeId) =>
        await SendAsync<object>(() => _http.PostAsync($"api/classes/{classId}/codes/{codeId}/enable", null));

    public async Task DeleteClassCodeAsync(Guid classId, Guid codeId) =>
        await SendAsync<object>(() => _http.DeleteAsync($"api/classes/{classId}/codes/{codeId}"));

    // ---------- آزمون‌ها ----------
    public async Task<List<ExamDto>> GetExamsAsync() =>
        await SendAsync<List<ExamDto>>(() => _http.GetAsync("api/exams"));

    public async Task<ExamDto> GetExamAsync(Guid id) =>
        await SendAsync<ExamDto>(() => _http.GetAsync($"api/exams/{id}"));

    public async Task<ExamDto> CreateExamAsync(CreateExamRequest req) =>
        await SendAsync<ExamDto>(() => _http.PostAsJsonAsync("api/exams", req, Json));

    public async Task PublishExamAsync(Guid id) =>
        await SendAsync<object>(() => _http.PostAsync($"api/exams/{id}/publish", null));

    public async Task<ExamDto> StartExamAsync(Guid id, int? durationOverride = null) =>
        await SendAsync<ExamDto>(() => _http.PostAsJsonAsync($"api/exams/{id}/start",
            new { durationMinutesOverride = durationOverride }, Json));

    public async Task StopExamAsync(Guid id) =>
        await SendAsync<object>(() => _http.PostAsync($"api/exams/{id}/stop", null));

    public async Task DeleteExamAsync(Guid id) =>
        await SendAsync<object>(() => _http.DeleteAsync($"api/exams/{id}"));

    public async Task<ExamMonitorDto> GetMonitorAsync(Guid id) =>
        await SendAsync<ExamMonitorDto>(() => _http.GetAsync($"api/exams/{id}/monitor"));

    // ---------- فایل‌ها ----------
    public async Task<FileUploadResponse> UploadFileAsync(string filePath)
    {
        ApplyAuth();
        using var content = new MultipartFormDataContent();
        await using var fs = File.OpenRead(filePath);
        var fileContent = new StreamContent(fs);
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(ext == ".pdf" ? "application/pdf" : "image/png");
        content.Add(fileContent, "file", Path.GetFileName(filePath));
        using var resp = await _http.PostAsync("api/files", content);
        var text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) throw new ServerException($"آپلود ناموفق بود ({(int)resp.StatusCode})", (int)resp.StatusCode);
        return JsonSerializer.Deserialize<FileUploadResponse>(text, Json)!;
    }

    public async Task<byte[]> DownloadFileAsync(Guid fileId) =>
        await SendAsync<byte[]>(async () => await _http.GetAsync($"api/files/{fileId}"));

    // ---------- گزارش‌ها ----------
    public async Task<ClassReportDto> GetExamReportAsync(Guid examId) =>
        await SendAsync<ClassReportDto>(() => _http.GetAsync($"api/reports/exam/{examId}"));

    public async Task<StudentReportDto> GetStudentReportAsync(Guid examId, Guid studentId) =>
        await SendAsync<StudentReportDto>(() => _http.GetAsync($"api/reports/exam/{examId}/student/{studentId}"));

    // ---------- نمرات ----------
    public async Task<List<GradeDto>> GetGradesAsync(Guid examId) =>
        await SendAsync<List<GradeDto>>(() => _http.GetAsync($"api/grades/exam/{examId}"));

    public async Task SaveGradeAsync(Guid examId, Guid studentId, decimal score, string? note) =>
        await SendAsync<object>(() => _http.PutAsJsonAsync("api/grades", new { examId, studentId, score, note }, Json));

    // ---------- تنظیمات و پشتیبان ----------
    public async Task<ServerSettingsDto> GetServerSettingsAsync() =>
        await SendAsync<ServerSettingsDto>(() => _http.GetAsync("api/settings"));

    public async Task UpdateServerSettingsAsync(int? clockThreshold, int? heartbeatTimeout) =>
        await SendAsync<object>(() => _http.PutAsJsonAsync("api/settings",
            new { clockAnomalyThresholdSeconds = clockThreshold, heartbeatTimeoutSeconds = heartbeatTimeout }, Json));

    // v1.2.0: تونل ابری — توکن جدید فقط در PUT می‌رود و پاسخ ماسک‌شده است
    public async Task<TunnelSettingsDto> GetTunnelSettingsAsync() =>
        await SendAsync<TunnelSettingsDto>(() => _http.GetAsync("api/settings/tunnel"));

    public async Task<TunnelSettingsDto> UpdateTunnelSettingsAsync(string? token, string? publicHost, bool? autoStart) =>
        await SendAsync<TunnelSettingsDto>(() => _http.PutAsJsonAsync("api/settings/tunnel",
            new { token, publicHost, autoStart }, Json));

    public async Task<(string Name, long Size)> CreateBackupAsync()
    {
        var r = await SendAsync<JsonElement>(() => _http.PostAsync("api/backup", null));
        return (r.GetProperty("fileName").GetString()!, r.GetProperty("size").GetInt64());
    }

    public async Task<List<(string Name, long Size, DateTime CreatedAt)>> ListBackupsAsync()
    {
        var list = await SendAsync<List<JsonElement>>(() => _http.GetAsync("api/backup"));
        return list.Select(e => (
            e.GetProperty("fileName").GetString()!,
            e.GetProperty("size").GetInt64(),
            e.GetProperty("createdAtUtc").GetDateTime())).ToList();
    }
}

public class ServerException : Exception
{
    public int StatusCode { get; }
    public ServerException(string message, int statusCode) : base(message) => StatusCode = statusCode;
}
