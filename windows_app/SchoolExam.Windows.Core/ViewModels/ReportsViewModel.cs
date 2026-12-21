using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SchoolExam.Core.Dtos;
using Panel.Core.Models;

namespace Panel.Core.ViewModels;

// ===== گزارش‌ها =====
public partial class ReportsViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly Func<string, string, string?, string?>? _saveFile; // (title, suggestedName, filter) → path

    public ObservableCollection<ExamItem> Exams { get; } = new();
    public ObservableCollection<StudentReportVm> Students { get; } = new();
    public ObservableCollection<EventRowVm> StudentEvents { get; } = new();

    [ObservableProperty] private ExamItem? _selectedExam;
    [ObservableProperty] private StudentReportVm? _selectedStudent;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;

    public ReportsViewModel(ApiClient api, Func<string, string, string?, string?>? saveFile)
    {
        _api = api;
        _saveFile = saveFile;
    }

    public async Task LoadAsync()
    {
        try
        {
            Exams.Clear();
            foreach (var e in await _api.GetExamsAsync())
                Exams.Add(new ExamItem { Id = e.Id, Title = e.Title, ClassName = e.ClassName, Status = e.Status, DurationMinutes = e.DurationMinutes, QuestionCount = e.QuestionCount, CreatedAtUtc = e.CreatedAtUtc });
            if (SelectedExam == null && Exams.Count > 0) SelectedExam = Exams.First();
        }
        catch (Exception ex) { Message = "خطا: " + ex.Message; }
    }

    partial void OnSelectedExamChanged(ExamItem? value) => _ = LoadReportAsync();

    [RelayCommand]
    public async Task LoadReportAsync()
    {
        if (SelectedExam == null) return;
        Busy = true;
        Students.Clear();
        try
        {
            var r = await _api.GetExamReportAsync(SelectedExam.Id);
            foreach (var s in r.Students)
                Students.Add(new StudentReportVm
                {
                    StudentId = s.StudentId,
                    FullName = s.StudentName,
                    Status = s.SessionStatus,
                    FirstJoinAt = s.FirstJoinAtUtc?.ToLocalTime(),
                    EndedAt = s.EndedAtUtc?.ToLocalTime(),
                    InternetLost = s.InternetLostCount,
                    AppExit = s.AppExitCount,
                    ScreenStop = s.ScreenShareStopCount,
                    ClockAnomaly = s.ClockAnomalyCount,
                    _events = s.Events
                });
            Message = $"{r.Students.Count} دانش‌آموز در گزارش.";
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }

    partial void OnSelectedStudentChanged(StudentReportVm? value)
    {
        StudentEvents.Clear();
        if (value?._events == null) return;
        foreach (var e in value._events)
            StudentEvents.Add(new EventRowVm(e.ClientTimeUtc.ToLocalTime(), e.ReceivedAtUtc.ToLocalTime(), EventTypeFa.Of(e.Type), e.Payload));
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        if (SelectedExam == null || _saveFile == null) return;
        var path = _saveFile("ذخیره گزارش", $"report-{SelectedExam.Title}.csv", "CSV|*.csv");
        if (path == null) return;
        try
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("دانش‌آموز,وضعیت,ورود,پایان,قطع اینترنت,خروج برنامه,توقف اشتراک,ناهنجاری ساعت");
            foreach (var s in Students)
                sb.AppendLine($"{s.FullName},{s.StatusFa},{s.FirstJoinAt:HH:mm:ss},{s.EndedAt:HH:mm:ss},{s.InternetLost},{s.AppExit},{s.ScreenStop},{s.ClockAnomaly}");
            await File.WriteAllTextAsync(path, sb.ToString(), System.Text.Encoding.UTF8);
            Message = "گزارش ذخیره شد: " + path;
        }
        catch (Exception ex) { Message = "ذخیره ناموفق: " + ex.Message; }
    }
}

public partial class StudentReportVm : ObservableObject
{
    public Guid StudentId { get; set; }
    public string FullName { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime? FirstJoinAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public int InternetLost { get; set; }
    public int AppExit { get; set; }
    public int ScreenStop { get; set; }
    public int ClockAnomaly { get; set; }
    public List<ReportEventDto> _events { get; set; } = new();

    public string StatusFa => Status switch
    {
        "Active" => "در آزمون",
        "Finished" => "پایان داده",
        "Locked" => "قفل‌شده",
        _ => Status
    };
}

public record EventRowVm(DateTime ClientTime, DateTime ServerTime, string TypeFa, string? Payload);

// ===== نمرات =====
public partial class GradesViewModel : ObservableObject
{
    private readonly ApiClient _api;

    public ObservableCollection<ExamItem> Exams { get; } = new();
    public ObservableCollection<GradeRow> Rows { get; } = new();

    [ObservableProperty] private ExamItem? _selectedExam;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;

    public GradesViewModel(ApiClient api) => _api = api;

    public async Task LoadAsync()
    {
        try
        {
            Exams.Clear();
            foreach (var e in await _api.GetExamsAsync())
                Exams.Add(new ExamItem { Id = e.Id, Title = e.Title, ClassName = e.ClassName, Status = e.Status, DurationMinutes = e.DurationMinutes, QuestionCount = e.QuestionCount, CreatedAtUtc = e.CreatedAtUtc });
            if (SelectedExam == null && Exams.Count > 0) SelectedExam = Exams.First();
        }
        catch (Exception ex) { Message = "خطا: " + ex.Message; }
    }

    partial void OnSelectedExamChanged(ExamItem? value) => _ = LoadAsync();

    [RelayCommand]
    public async Task LoadGradesAsync()
    {
        if (SelectedExam == null) return;
        Busy = true;
        Rows.Clear();
        try
        {
            var report = await _api.GetExamReportAsync(SelectedExam.Id);
            var grades = (await _api.GetGradesAsync(SelectedExam.Id)).ToDictionary(g => g.StudentId);
            foreach (var s in report.Students)
            {
                grades.TryGetValue(s.StudentId, out var g);
                Rows.Add(new GradeRow
                {
                    ExamId = SelectedExam.Id,
                    StudentId = s.StudentId,
                    FullName = s.StudentName,
                    ScoreText = g?.Score.ToString("0.#") ?? "",
                    Note = g?.Note ?? ""
                });
            }
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task SaveAllAsync()
    {
        if (SelectedExam == null) return;
        Busy = true;
        try
        {
            foreach (var r in Rows)
            {
                if (!decimal.TryParse(r.ScoreText, out var score)) continue;
                await _api.SaveGradeAsync(r.ExamId, r.StudentId, score, string.IsNullOrWhiteSpace(r.Note) ? null : r.Note);
            }
            Message = "نمرات ذخیره شد.";
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }
}

public partial class GradeRow : ObservableObject
{
    public Guid ExamId { get; set; }
    public Guid StudentId { get; set; }
    public string FullName { get; set; } = "";
    [ObservableProperty] private string _scoreText = "";
    [ObservableProperty] private string _note = "";
}
