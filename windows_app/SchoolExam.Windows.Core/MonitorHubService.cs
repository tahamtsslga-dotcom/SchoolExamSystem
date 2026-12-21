using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using System.Collections.Concurrent;
using System.Text.Json;

namespace Panel.Core;

// ===== اتصال زنده SignalR برای مانیتورینگ =====
// رخدادها: شروع/پایان آزمون، رویداد دانش‌آموز، حضور و فریم‌های اشتراک صفحه
public class MonitorHubService : IAsyncDisposable
{
    private HubConnection? _connection;
    private readonly ConcurrentQueue<string> _log = new();

    public event Action<ScreenFrameInfo>? ScreenFrame;
    public event Action<StudentEventInfo>? StudentEvent;
    public event Action<PresenceInfo>? Presence;
    public event Action<ExamStateInfo>? ExamState;
    public event Action<HubConnectionState>? StateChanged;
    public event Action<string>? LogMessage;

    public HubConnectionState State => _connection?.State ?? HubConnectionState.Disconnected;

    private void Log(string m)
    {
        _log.Enqueue($"[{DateTime.Now:HH:mm:ss}] {m}");
        while (_log.Count > 200) _log.TryDequeue(out _);
        LogMessage?.Invoke(m);
    }

    public async Task ConnectAsync(string baseUrl, string token, CancellationToken ct = default)
    {
        await DisconnectAsync();
        var url = baseUrl.TrimEnd('/') + "/hubs/exam?access_token=" + Uri.EscapeDataString(token);

        _connection = new HubConnectionBuilder()
            .WithUrl(url, o =>
            {
                o.WebSocketConfiguration = socket =>
                {
                    // فریم‌های JPEG حجم قابل توجهی دارند
                    socket.KeepAliveInterval = TimeSpan.FromSeconds(15);
                };
            })
            .WithAutomaticReconnect(new[] { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10) })
            .Build();

        RegisterHandlers();
        _connection.Reconnected += async _ =>
        {
            Log("اتصال مجدد برقرار شد");
            // گروه معلم پس از اتصال مجدد دوباره لازم است
            await _connection.InvokeAsync("TeacherJoin");
        };
        _connection.Closed += ex =>
        {
            StateChanged?.Invoke(HubConnectionState.Disconnected);
            Log(ex == null ? "اتصال بسته شد" : "خطای اتصال: " + ex.Message);
            return Task.CompletedTask;
        };

        _connection.On<HubConnectionState>(nameof(StateChanged), s => { });
        StateChanged?.Invoke(HubConnectionState.Connecting);
        await _connection.StartAsync(ct);
        await _connection.InvokeAsync("TeacherJoin", ct);
        StateChanged?.Invoke(HubConnectionState.Connected);
        Log("اتصال زنده برقرار شد");
    }

    private void RegisterHandlers()
    {
        var c = _connection!;
        // سرور برای هر رخداد یک payload یکپارچه می‌فرستد — کلاینت با JsonElement پارس می‌کند
        c.On<JsonElement>("examStarted", el => ExamState?.Invoke(new ExamStateInfo(
            Guid.Parse(el.GetProperty("examId").GetString()!),
            el.GetProperty("title").GetString() ?? "",
            "Active",
            ParseDate(el.GetProperty("endAtUtc")),
            ParseDate(el.GetProperty("serverTimeUtc")))));
        c.On<JsonElement>("examEnded", el => ExamState?.Invoke(new ExamStateInfo(
            Guid.Parse(el.GetProperty("examId").GetString()!), "", "Ended", null, DateTime.UtcNow)));
        c.On<JsonElement>("studentEvent", el => StudentEvent?.Invoke(new StudentEventInfo(
            Guid.Parse(el.GetProperty("examId").GetString()!),
            Guid.Parse(el.GetProperty("studentId").GetString()!),
            el.GetProperty("type").GetString() ?? "",
            ParseDate(el.GetProperty("serverTimeUtc")) ?? DateTime.UtcNow)));
        c.On<JsonElement>("presence", el => Presence?.Invoke(new PresenceInfo(
            Guid.Parse(el.GetProperty("studentId").GetString()!),
            Guid.Parse(el.GetProperty("examId").GetString()!),
            el.GetProperty("online").GetBoolean())));
        c.On<JsonElement>("screenFrame", el => ScreenFrame?.Invoke(new ScreenFrameInfo(
            Guid.Parse(el.GetProperty("studentId").GetString()!),
            Guid.Parse(el.GetProperty("examId").GetString()!),
            el.GetProperty("data").GetString() ?? "",
            el.GetProperty("width").GetInt32(),
            el.GetProperty("height").GetInt32(),
            el.GetProperty("seq").GetInt64())));
    }

    private static DateTime? ParseDate(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.String) return null;
        return DateTime.TryParse(el.GetString(), out var d) ? d : null;
    }

    public async Task DisconnectAsync()
    {
        if (_connection != null)
        {
            try { await _connection.DisposeAsync(); } catch { }
            _connection = null;
        }
    }

    public async ValueTask DisposeAsync() => await DisconnectAsync();
}

public record ScreenFrameInfo(Guid StudentId, Guid ExamId, string DataBase64, int Width, int Height, long Seq);
public record StudentEventInfo(Guid ExamId, Guid StudentId, string Type, DateTime ServerTimeUtc);
public record PresenceInfo(Guid StudentId, Guid ExamId, bool Online);
public record ExamStateInfo(Guid ExamId, string Title, string Status, DateTime? EndAtUtc, DateTime? ServerTimeUtc);
