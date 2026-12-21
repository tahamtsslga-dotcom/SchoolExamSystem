using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SchoolExam.Core.Dtos;
using Panel.Core.Models;

namespace Panel.Core.ViewModels;

// ===== مدیریت آزمون‌ها + سازنده آزمون =====
public partial class ExamsViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly Func<string, string, Task<bool>>? _confirm;
    private readonly Func<string, string?> _pickFile; // filter → path یا null

    public ObservableCollection<ExamItem> Exams { get; } = new();
    public ObservableCollection<ClassDto> Classes { get; } = new();
    public ObservableCollection<QuestionDraft> Questions { get; } = new();

    [ObservableProperty] private ExamItem? _selectedExam;
    [ObservableProperty] private bool _showBuilder;
    [ObservableProperty] private string _newTitle = "";
    [ObservableProperty] private string _newDescription = "";
    [ObservableProperty] private ClassDto? _newClass;
    [ObservableProperty] private string _newDurationText = "60";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private Guid? _monitorRequest; // پنل نظارت را برای این آزمون باز کن

    public ExamsViewModel(ApiClient api, Func<string, string, Task<bool>>? confirm, Func<string, string?> pickFile)
    {
        _api = api;
        _confirm = confirm;
        _pickFile = pickFile;
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        Busy = true;
        try
        {
            Exams.Clear();
            foreach (var e in await _api.GetExamsAsync())
            {
                Exams.Add(new ExamItem
                {
                    Id = e.Id, Title = e.Title, ClassName = e.ClassName, DurationMinutes = e.DurationMinutes,
                    Status = e.Status, QuestionCount = e.QuestionCount, CreatedAtUtc = e.CreatedAtUtc, EndAtUtc = e.EndAtUtc
                });
            }
            Classes.Clear();
            foreach (var c in await _api.GetClassesAsync()) Classes.Add(c);
        }
        catch (Exception ex) { Message = "خطا: " + ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private void OpenBuilder()
    {
        NewTitle = NewDescription = "";
        NewDurationText = "60";
        NewClass = Classes.FirstOrDefault();
        Questions.Clear();
        Questions.Add(new QuestionDraft());
        ShowBuilder = true;
    }

    [RelayCommand]
    private void CancelBuilder() => ShowBuilder = false;

    [RelayCommand]
    private void AddQuestion() => Questions.Add(new QuestionDraft());

    [RelayCommand]
    private void RemoveQuestion(QuestionDraft q)
    {
        if (Questions.Count > 1) Questions.Remove(q);
    }

    [RelayCommand]
    private async Task AttachImageAsync(QuestionDraft q)
    {
        var path = _pickFile("تصاویر|*.png;*.jpg;*.jpeg;*.webp");
        if (path == null) return;
        try
        {
            var up = await _api.UploadFileAsync(path);
            q.ImageFileId = up.FileId;
            q.ImageFileName = up.FileName;
            q.PdfFileId = null;
            q.PdfFileName = "";
        }
        catch (Exception ex) { Message = "آپلود ناموفق: " + ex.Message; }
    }

    [RelayCommand]
    private async Task AttachPdfAsync(QuestionDraft q)
    {
        var path = _pickFile("PDF|*.pdf");
        if (path == null) return;
        try
        {
            var up = await _api.UploadFileAsync(path);
            q.PdfFileId = up.FileId;
            q.PdfFileName = up.FileName;
        }
        catch (Exception ex) { Message = "آپلود ناموفق: " + ex.Message; }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        Message = "";
        if (string.IsNullOrWhiteSpace(NewTitle)) { Message = "عنوان آزمون الزامی است."; return; }
        if (!int.TryParse(NewDurationText, out var dur) || dur <= 0) { Message = "مدت آزمون نامعتبر است."; return; }
        if (NewClass == null) { Message = "کلاس را انتخاب کنید."; return; }
        var valid = Questions.Where(q => q.IsValid).ToList();
        if (valid.Count == 0) { Message = "حداقل یک سوال کامل لازم است."; return; }

        Busy = true;
        try
        {
            await _api.CreateExamAsync(new CreateExamRequest(NewTitle.Trim(), NewDescription, NewClass.Id, dur,
                valid.Select(q => new QuestionInput(q.Text, q.ImageFileId, q.PdfFileId, q.Score)).ToList()));
            ShowBuilder = false;
            Message = "آزمون ساخته شد (پیش‌نویس).";
            await RefreshAsync();
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task PublishAsync(ExamItem e)
    {
        e.Busy = true;
        try { await _api.PublishExamAsync(e.Id); e.Status = "Published"; e.RefreshState(); Message = "آزمون منتشر شد."; }
        catch (Exception ex) { Message = ex.Message; }
        finally { e.Busy = false; }
    }

    [RelayCommand]
    private async Task StartAsync(ExamItem e)
    {
        if (_confirm != null && !await _confirm("شروع آزمون", $"تایمر «{e.Title}» برای {e.DurationMinutes} دقیقه روی سرور قفل می‌شود. ادامه؟"))
            return;
        e.Busy = true;
        try
        {
            var started = await _api.StartExamAsync(e.Id);
            e.Status = started.Status;
            e.EndAtUtc = started.EndAtUtc;
            e.RefreshState();
            Message = "آزمون شروع شد — دانش‌آموزان اعلان دریافت می‌کنند.";
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { e.Busy = false; }
    }

    [RelayCommand]
    private async Task StopAsync(ExamItem e)
    {
        if (_confirm != null && !await _confirm("پایان آزمون", $"آزمون «{e.Title}» پایان داده شود؟ نشست‌ها قفل می‌شوند."))
            return;
        e.Busy = true;
        try
        {
            await _api.StopExamAsync(e.Id);
            e.Status = "Ended";
            e.RefreshState();
            Message = "آزمون پایان یافت.";
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { e.Busy = false; }
    }

    [RelayCommand]
    private async Task DeleteAsync(ExamItem e)
    {
        if (_confirm != null && !await _confirm("حذف آزمون", $"آزمون «{e.Title}» حذف شود؟"))
            return;
        try
        {
            await _api.DeleteExamAsync(e.Id);
            await RefreshAsync();
        }
        catch (Exception ex) { Message = ex.Message; }
    }

    [RelayCommand]
    private void Monitor(ExamItem e) => MonitorRequest = e.Id;

    // تیک ثانیه‌ای برای شمارش معکوس ردیف‌های فعال
    [RelayCommand]
    private void Tick()
    {
        foreach (var e in Exams.Where(x => x.IsActive)) e.RefreshState();
    }
}
