using System.Collections.ObjectModel;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SchoolExam.Core.Dtos;
using Panel.Core.Models;

namespace Panel.Core.ViewModels;

// ===== نظارت زنده =====
// نمایش شبکه‌ای صفحه دانش‌آموزان + وضعیت اتصال + جریان رویدادها
public partial class MonitorViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly MainViewModel _main;
    private System.Timers.Timer? _pollTimer;
    private System.Timers.Timer? _tickTimer;
    private Guid? _examId;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;

    public ObservableCollection<StudentTile> Students { get; } = new();
    public ObservableCollection<LiveEventRow> Events { get; } = new();
    public ObservableCollection<ExamItem> ActiveExams { get; } = new();

    [ObservableProperty] private ExamItem? _selectedExam;
    [ObservableProperty] private string _examTitle = "—";
    [ObservableProperty] private string _remaining = "—";
    [ObservableProperty] private string _hubState = "قطع";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private StudentTile? _zoomedTile;
    [ObservableProperty] private bool _hasZoom;

    public MonitorViewModel(ApiClient api, MainViewModel main)
    {
        _api = api;
        _main = main;
        _main.Hub.StateChanged += s => HubState = s == HubConnectionState.Connected ? "متصل" : s == HubConnectionState.Connecting ? "در حال اتصال…" : "قطع";
        _main.Hub.ScreenFrame += OnFrame;
        _main.Hub.StudentEvent += OnStudentEvent;
        _main.Hub.Presence += OnPresence;
        _main.Hub.ExamState += OnExamState;
    }

    public async Task LoadAsync()
    {
        try
        {
            ActiveExams.Clear();
            foreach (var e in await _api.GetExamsAsync())
            {
                if (e.Status is "Active" or "Published")
                    ActiveExams.Add(new ExamItem
                    {
                        Id = e.Id, Title = e.Title, ClassName = e.ClassName, DurationMinutes = e.DurationMinutes,
                        Status = e.Status, QuestionCount = e.QuestionCount, CreatedAtUtc = e.CreatedAtUtc, EndAtUtc = e.EndAtUtc
                    });
            }
        }
        catch (Exception ex) { Message = "خطا: " + ex.Message; }
    }

    partial void OnSelectedExamChanged(ExamItem? value)
    {
        if (value == null) return;
        _ = StartMonitoringAsync(value.Id);
    }

    public async Task StartMonitoringAsync(Guid examId)
    {
        _examId = examId;
        _pollTimer?.Stop();
        _pollTimer?.Dispose();
        _pollTimer = new System.Timers.Timer(3000) { AutoReset = true };
        _pollTimer.Elapsed += async (_, _) => await PollOnceAsync();
        _pollTimer.Start();

        _tickTimer?.Stop();
        _tickTimer?.Dispose();
        _tickTimer = new System.Timers.Timer(1000) { AutoReset = true };
        _tickTimer.Elapsed += (_, _) => _ui?.Post(_ => UpdateRemaining(), null);
        _tickTimer.Start();

        // اتصال SignalR — اگر قبلاً متصل نیست
        if (_main.Hub.State != HubConnectionState.Connected && _main.Api.IsAuthenticated)
        {
            try
            {
                await _main.Hub.ConnectAsync(_main.Api.BaseUrl, _main.Api.Token!);
            }
            catch (Exception ex)
            {
                Message = "اتصال زنده ناموفق: " + ex.Message + " (نظارت با Polling ادامه دارد)";
            }
        }
        await PollOnceAsync();
    }

    private async Task PollOnceAsync()
    {
        if (_examId == null) return;
        try
        {
            var m = await _api.GetMonitorAsync(_examId.Value);
            _ui?.Post(_ =>
            {
                ExamTitle = $"{m.Title} — {m.Status}";
                Remaining = m.Status == "Active" ? $"زمان باقی‌مانده: {TimeSpan.FromSeconds(Math.Max(0, m.RemainingSeconds)):hh\\:mm\\:ss}" : "پایان";
                SyncStudents(m);
            }, null);
        }
        catch (ServerException ex) when (ex.StatusCode == 404)
        {
            _ui?.Post(_ => Message = "آزمون یافت نشد.", null);
        }
        catch (Exception)
        {
            // خطای موقت شبکه — تایمر ادامه می‌دهد
        }
    }

    private void SyncStudents(ExamMonitorDto m)
    {
        var byId = Students.ToDictionary(s => s.StudentId);
        var newIds = m.Students.Select(s => s.StudentId).ToHashSet();

        for (int i = Students.Count - 1; i >= 0; i--)
            if (!newIds.Contains(Students[i].StudentId)) Students.RemoveAt(i);

        foreach (var s in m.Students)
        {
            if (!byId.TryGetValue(s.StudentId, out var tile))
            {
                tile = new StudentTile { StudentId = s.StudentId, FullName = s.FullName };
                Students.Add(tile);
            }
            tile.Status = s.Status;
            tile.Online = s.Online;
            tile.ScreenShareActive = s.ScreenShareActive;
            if (s.LastFrameAtUtc != null) tile.LastFrameAt = s.LastFrameAtUtc.Value.ToLocalTime();
        }
    }

    private void OnFrame(ScreenFrameInfo f)
    {
        var bytes = FrameDecoder.Decode(f.DataBase64);
        if (bytes == null) return;
        _ui?.Post(_ =>
        {
            var tile = Students.FirstOrDefault(s => s.StudentId == f.StudentId);
            if (tile == null) return;
            tile.FrameBytes = bytes;
            tile.LastFrameAt = DateTime.Now;
            tile.ScreenShareActive = true;
        }, null);
    }

    private void OnStudentEvent(StudentEventInfo e)
    {
        if (e.ExamId != _examId) return;
        var name = Students.FirstOrDefault(s => s.StudentId == e.StudentId)?.FullName ?? "دانش‌آموز";
        _ui?.Post(_ =>
        {
            Events.Insert(0, new LiveEventRow(DateTime.Now, name, EventTypeFa.Of(e.Type), EventTypeFa.IsAlert(e.Type)));
            while (Events.Count > 300) Events.RemoveAt(Events.Count - 1);
        }, null);
    }

    private void OnPresence(PresenceInfo p)
    {
        if (p.ExamId != _examId) return;
        _ui?.Post(_ =>
        {
            var tile = Students.FirstOrDefault(s => s.StudentId == p.StudentId);
            if (tile != null) tile.Online = p.Online;
        }, null);
    }

    private void OnExamState(ExamStateInfo s)
    {
        if (s.ExamId != _examId) return;
        _ui?.Post(_ =>
        {
            if (s.Status == "Ended")
            {
                Message = "آزمون پایان یافت.";
                _ = LoadAsync();
            }
        }, null);
    }

    private void UpdateRemaining()
    {
        foreach (var e in ActiveExams) e.RefreshState();
        SelectedExam?.RefreshState();
    }

    [RelayCommand]
    private void Zoom(StudentTile tile)
    {
        ZoomedTile = tile;
        HasZoom = tile?.FrameBytes != null;
    }

    [RelayCommand]
    private void CloseZoom()
    {
        ZoomedTile = null;
        HasZoom = false;
    }

    [RelayCommand]
    private async Task OpenBackupFolderAsync()
    {
        try { Process.Start(new ProcessStartInfo { FileName = Environment.ExpandEnvironmentVariables("%ProgramData%\\SchoolExamSystem\\data\\backups"), UseShellExecute = true }); }
        catch { Message = "پوشه باز نشد."; }
    }
}

// رمزگشایی فریم — تابع خالص و قابل تست
public static class FrameDecoder
{
    public static byte[]? Decode(string base64)
    {
        if (string.IsNullOrEmpty(base64)) return null;
        try
        {
            var bytes = Convert.FromBase64String(base64);
            return bytes.Length > 0 ? bytes : null;
        }
        catch
        {
            return null;
        }
    }
}
