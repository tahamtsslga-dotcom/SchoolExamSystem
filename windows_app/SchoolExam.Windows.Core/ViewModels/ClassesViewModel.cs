using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SchoolExam.Core.Dtos;

namespace Panel.Core.ViewModels;

// ===== مدیریت کلاس‌ها و دانش‌آموزان =====
public partial class ClassesViewModel : ObservableObject
{
    private readonly ApiClient _api;

    public ObservableCollection<ClassDto> Classes { get; } = new();
    public ObservableCollection<StudentDto> Students { get; } = new();

    [ObservableProperty] private ClassDto? _selectedClass;
    [ObservableProperty] private string _newName = "";
    [ObservableProperty] private string _newPassword = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _loading;

    public ClassesViewModel(ApiClient api) => _api = api;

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
        }
        catch (Exception ex) { Message = "خطا: " + ex.Message; }
        finally { Loading = false; }
    }

    partial void OnSelectedClassChanged(ClassDto? value)
    {
        _ = LoadStudentsAsync();
        OnPropertyChanged(nameof(CodeHint));
    }

    public string CodeHint => SelectedClass is null ? "" : $"کد کلاس: {SelectedClass.Code}";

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
