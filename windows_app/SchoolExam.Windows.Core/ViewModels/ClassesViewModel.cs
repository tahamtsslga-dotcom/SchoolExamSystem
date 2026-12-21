using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Panel.Core.Models;
using SchoolExam.Core.Dtos;

namespace Panel.Core.ViewModels;

// ===== مدیریت کلاس‌ها، دانش‌آموزان و رمزهای ورود =====
public partial class ClassesViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly Action<string>? _copyToClipboard;
    private readonly Func<string, string, string?, string?>? _saveTextFile;

    public ObservableCollection<ClassDto> Classes { get; } = new();
    public ObservableCollection<StudentDto> Students { get; } = new();
    public ObservableCollection<ClassCodeRow> Codes { get; } = new();

    [ObservableProperty] private ClassDto? _selectedClass;
    [ObservableProperty] private string _newName = "";
    [ObservableProperty] private string _newPassword = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _loading;

    // سازنده رمز ورود جدید
    [ObservableProperty] private bool _showCodeBuilder;
    [ObservableProperty] private string _newCodeLabel = "";
    [ObservableProperty] private string _newCodePassword = "";
    [ObservableProperty] private string _newCodeMaxUsesText = "0";

    [ObservableProperty] private ClassCodeRow? _selectedCode;

    public ClassesViewModel(ApiClient api, Action<string>? copyToClipboard = null, Func<string, string, string?, string?>? saveTextFile = null)
    {
        _api = api;
        _copyToClipboard = copyToClipboard;
        _saveTextFile = saveTextFile;
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        Loading = true;
        try
        {
            Classes.Clear();
            foreach (var c in await _api.GetClassesAsync()) Classes.Add(c);
            var sel = SelectedClass;
            SelectedClass = sel != null ? Classes.FirstOrDefault(c => c.Id == sel.Id) : null;
            await LoadStudentsAsync();
            await LoadCodesAsync();
        }
        catch (Exception ex) { Message = "خطا: " + ex.Message; }
        finally { Loading = false; }
    }

    partial void OnSelectedClassChanged(ClassDto? value)
    {
        _ = LoadStudentsAsync();
        _ = LoadCodesAsync();
        OnPropertyChanged(nameof(CodeHint));
    }

    public string CodeHint => SelectedClass is null ? "" : $"کد اصلی کلاس: {SelectedClass.Code} (ورود با رمز کلاس)";

    public async Task LoadStudentsAsync()
    {
        Students.Clear();
        if (SelectedClass == null) return;
        try
        {
            foreach (var s in await _api.GetClassStudentsAsync(SelectedClass.Id)) Students.Add(s);
        }
        catch (Exception ex) { Message = "خطا در دریافت دانش‌آموزان: " + ex.Message; }
    }

    // ---------- رمزهای ورود کلاس ----------
    public async Task LoadCodesAsync()
    {
        Codes.Clear();
        if (SelectedClass == null) return;
        try
        {
            foreach (var c in await _api.GetClassCodesAsync(SelectedClass.Id)) Codes.Add(ClassCodeRow.From(c));
        }
        catch (Exception ex) { Message = "خطا در دریافت رمزهای ورود: " + ex.Message; }
    }

    [RelayCommand]
    private void OpenCodeBuilder()
    {
        if (SelectedClass == null) { Message = "اول کلاس را انتخاب کنید."; return; }
        NewCodeLabel = NewCodePassword = "";
        NewCodeMaxUsesText = "0";
        ShowCodeBuilder = true;
    }

    [RelayCommand]
    private void CancelCodeBuilder() => ShowCodeBuilder = false;

    [RelayCommand]
    private async Task CreateCodeAsync()
    {
        if (SelectedClass == null) return;
        Message = "";
        if (!int.TryParse(NewCodeMaxUsesText, out var maxUses) || maxUses < 0)
        { Message = "سهمیه باید عدد ۰ یا بیشتر باشد (۰ = نامحدود)."; return; }

        Busy = true;
        try
        {
            var created = await _api.CreateClassCodeAsync(SelectedClass.Id,
                string.IsNullOrWhiteSpace(NewCodeLabel) ? null : NewCodeLabel.Trim(),
                string.IsNullOrWhiteSpace(NewCodePassword) ? null : NewCodePassword.Trim(),
                maxUses);
            ShowCodeBuilder = false;
            // رمز عبور فقط همین‌جا نمایش داده می‌شود — ذخیره در سرور هش است
            Message = created.HasPassword
                ? $"رمز ورود ساخته شد — کد: {created.Code} | رمز: {created.Password}  (این رمز دوباره نمایش داده نمی‌شود — یادداشت کنید)"
                : $"رمز ورود ساخته شد — کد: {created.Code} (بدون رمز — هر کسی که کد را دارد وارد می‌شود)";
            await LoadCodesAsync();
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task ResetCodePasswordAsync()
    {
        if (SelectedClass == null || SelectedCode == null) return;
        Message = "";
        Busy = true;
        try
        {
            // رمز خالی → حذف رمز (ورود فقط با کد)
            var reset = await _api.ResetClassCodePasswordAsync(SelectedClass.Id, SelectedCode.Id,
                string.IsNullOrWhiteSpace(NewCodePassword) ? null : NewCodePassword.Trim());
            Message = reset.HasPassword
                ? $"رمز کد {reset.Code} ریست شد — رمز جدید: {reset.Password} (یک‌بار نمایش)"
                : $"رمز کد {reset.Code} حذف شد — ورود فقط با کد انجام می‌شود.";
            await LoadCodesAsync();
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task RevokeCodeAsync()
    {
        if (SelectedClass == null || SelectedCode == null) return;
        try
        {
            await _api.RevokeClassCodeAsync(SelectedClass.Id, SelectedCode.Id);
            Message = "رمز ورود ابطال شد.";
            await LoadCodesAsync();
        }
        catch (Exception ex) { Message = ex.Message; }
    }

    [RelayCommand]
    private async Task EnableCodeAsync()
    {
        if (SelectedClass == null || SelectedCode == null) return;
        try
        {
            await _api.EnableClassCodeAsync(SelectedClass.Id, SelectedCode.Id);
            Message = "رمز ورود دوباره فعال شد.";
            await LoadCodesAsync();
        }
        catch (Exception ex) { Message = ex.Message; }
    }

    [RelayCommand]
    private async Task DeleteCodeAsync()
    {
        if (SelectedClass == null || SelectedCode == null) return;
        try
        {
            await _api.DeleteClassCodeAsync(SelectedClass.Id, SelectedCode.Id);
            Message = "رمز ورود حذف شد.";
            await LoadCodesAsync();
        }
        catch (Exception ex) { Message = ex.Message; }
    }

    [RelayCommand]
    private void CopyCode()
    {
        if (SelectedCode == null) return;
        if (_copyToClipboard == null) { Message = "کپی در این محیط پشتیبانی نمی‌شود."; return; }
        _copyToClipboard(SelectedCode.Code);
        Message = $"کد {SelectedCode.Code} کپی شد.";
    }

    // کارت‌های کلاس برای چاپ/ارسال — شامل کد اصلی + همه رمزهای ورود فعال
    [RelayCommand]
    private async Task SaveCodeCardsAsync()
    {
        if (SelectedClass == null) return;
        if (_saveTextFile == null) { Message = "ذخیره فایل در این محیط پشتیبانی نمی‌شود."; return; }
        var path = _saveTextFile("ذخیره کارت‌های ورود کلاس", $"cards-{SelectedClass.Name}.txt", "متن|*.txt");
        if (path == null) return;
        try
        {
            await File.WriteAllTextAsync(path, BuildCodeCardsText(), Encoding.UTF8);
            Message = "کارت‌ها ذخیره شد: " + path;
        }
        catch (Exception ex) { Message = "ذخیره ناموفق: " + ex.Message; }
    }

    public string BuildCodeCardsText()
    {
        if (SelectedClass == null) return "";
        var sb = new StringBuilder();
        sb.AppendLine($"کلاس: {SelectedClass.Name}");
        sb.AppendLine($"کد اصلی کلاس: {SelectedClass.Code} (ورود با رمز کلاس)");
        sb.AppendLine("--- رمزهای ورود (هر دانش‌آموز یکی را وارد می‌کند) ---");
        foreach (var c in Codes)
        {
            var quota = c.MaxUses == 0 ? "نامحدود" : $"{c.UsedCount}/{c.MaxUses}";
            var pw = c.HasPassword ? "دارد (یادداشت معلم)" : "بدون رمز";
            sb.AppendLine($"کد: {c.Code} | برچسب: {c.Label ?? "—"} | رمز عبور: {pw} | سهمیه: {quota} | {(c.IsActive ? "فعال" : "ابطال‌شده")}");
        }
        sb.AppendLine("--- سامانه مدیریت و نظارت بر آزمون مدرسه — SchoolExamSystem ---");
        return sb.ToString();
    }

    // ---------- کلاس‌ها و دانش‌آموزان ----------
    [RelayCommand]
    private async Task CreateAsync()
    {
        Message = "";
        if (string.IsNullOrWhiteSpace(NewName) || string.IsNullOrWhiteSpace(NewPassword))
        { Message = "نام کلاس و رمز الزامی است."; return; }
        Busy = true;
        try
        {
            var c = await _api.CreateClassAsync(NewName.Trim(), NewPassword);
            NewName = NewPassword = "";
            await RefreshAsync();
            SelectedClass = Classes.FirstOrDefault(x => x.Id == c.Id);
            Message = $"کلاس ساخته شد — کد: {c.Code}";
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task RenameAsync()
    {
        if (SelectedClass == null) return;
        Message = "";
        try
        {
            // رمز جدید فقط در صورت پر کردن فیلد ارسال می‌شود
            var newName = SelectedClass.Name;
            await _api.UpdateClassAsync(SelectedClass.Id, newName, NewPassword.Length > 0 ? NewPassword : null);
            NewPassword = "";
            Message = "تغییرات ذخیره شد.";
            await RefreshAsync();
        }
        catch (Exception ex) { Message = ex.Message; }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (SelectedClass == null) return;
        Busy = true;
        try
        {
            await _api.DeleteClassAsync(SelectedClass.Id);
            SelectedClass = null;
            Message = "کلاس حذف شد.";
            await RefreshAsync();
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task RemoveStudentAsync(Guid studentId)
    {
        if (SelectedClass == null) return;
        try
        {
            await _api.RemoveStudentAsync(SelectedClass.Id, studentId);
            await LoadStudentsAsync();
            Message = "دانش‌آموز از کلاس حذف شد.";
        }
        catch (Exception ex) { Message = ex.Message; }
    }
}
