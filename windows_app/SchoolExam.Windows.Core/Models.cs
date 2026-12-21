using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SchoolExam.Core.Dtos;

namespace Panel.Core.Models;

// ===== مدل‌های سمت پنل =====

// کاشی دانش‌آموز در مانیتورینگ زنده
public partial class StudentTile : ObservableObject
{
    public Guid StudentId { get; set; }
    public string FullName { get; set; } = "";

    [ObservableProperty] private string _status = "NotStarted";
    [ObservableProperty] private bool _online;
    [ObservableProperty] private bool _screenShareActive;
    [ObservableProperty] private DateTime? _lastFrameAt;
    [ObservableProperty] private byte[]? _frameBytes;
    [ObservableProperty] private DateTime? _lastEventAt;

    public string StatusFa => Status switch
    {
        "Active" => "در آزمون",
        "Finished" => "پایان داده",
        "Locked" => "قفل‌شده",
        "NotStarted" => "وارد نشده",
        _ => Status
    };

    public string StateFa => !Online ? "قطع ارتباط" : "متصل";
    public string LastFrameFa => LastFrameAt?.ToString("HH:mm:ss") ?? "—";
}

// سطر رویداد زنده
public record LiveEventRow(DateTime Time, string Student, string TypeFa, bool IsAlert);

// سوال پیش‌نویس در سازنده آزمون
public partial class QuestionDraft : ObservableObject
{
    [ObservableProperty] private string _text = "";
    [ObservableProperty] private Guid? _imageFileId;
    [ObservableProperty] private Guid? _pdfFileId;
    [ObservableProperty] private string _imageFileName = "";
    [ObservableProperty] private string _pdfFileName = "";
    [ObservableProperty] private decimal _score = 1;

    public bool IsValid => !string.IsNullOrWhiteSpace(Text) || ImageFileId != null || PdfFileId != null;
}

// آیتم لیست آزمون‌ها
public partial class ExamItem : ObservableObject
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public string ClassName { get; set; } = "";
    public int DurationMinutes { get; set; }
    public string Status { get; set; } = "";
    public int QuestionCount { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? EndAtUtc { get; set; }

    [ObservableProperty] private bool _busy;

    public string StatusFa => Status switch
    {
        "Draft" => "پیش‌نویس",
        "Published" => "منتشرشده",
        "Active" => "در حال اجرا",
        "Ended" => "پایان‌یافته",
        _ => Status
    };
    public bool CanEdit => Status == "Draft";
    public bool CanStart => Status == "Published";
    public bool CanStop => Status == "Active";
    public bool CanDelete => Status == "Draft" || Status == "Ended";
    public bool IsActive => Status == "Active";

    public string RemainingFa
    {
        get
        {
            if (Status != "Active" || EndAtUtc == null) return "—";
            var r = EndAtUtc.Value - DateTime.UtcNow;
            return r.TotalSeconds > 0 ? $"{r.Hours:00}:{r.Minutes:00}:{r.Seconds:00}" : "پایان";
        }
    }

    public void RefreshState()
    {
        OnPropertyChanged(nameof(StatusFa));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanStop));
        OnPropertyChanged(nameof(CanDelete));
        OnPropertyChanged(nameof(RemainingFa));
    }
}

public static class EventTypeFa
{
    // نگاشت کد رویداد به توضیح فارسی — مشترک بین مانیتور و گزارش
    public static string Of(string type) => type switch
    {
        "SessionJoined" => "ورود به آزمون",
        "PaperReceived" => "دریافت برگه",
        "AppExit" => "خروج از برنامه",
        "AppReturn" => "بازگشت به برنامه",
        "InternetLost" => "قطع اینترنت",
        "InternetRestored" => "اتصال مجدد اینترنت",
        "Reconnected" => "اتصال مجدد به سرور",
        "ScreenShareStarted" => "شروع اشتراک صفحه",
        "ScreenShareStopped" => "توقف اشتراک صفحه",
        "OfflineImageCaptured" => "ثبت تصویر آفلاین",
        "SyncCompleted" => "همگام‌سازی",
        "ClockAnomaly" => "ناهنجاری ساعت دستگاه",
        "ExamEndedByTime" => "پایان آزمون (زمان)",
        "ExamEndedByTeacher" => "پایان آزمون (معلم)",
        "SessionFinished" => "پایان نشست",
        "Heartbeat" => "ضربان",
        _ => type
    };

    public static bool IsAlert(string type) => type is "AppExit" or "InternetLost" or "ScreenShareStopped" or "ClockAnomaly";
}

// سطر رمز ورود کلاس در پنل — بسته‌بندی DTO با نمایش فارسی
public partial class ClassCodeRow : ObservableObject
{
    public Guid Id { get; set; }
    public Guid ClassId { get; set; }
    public string Code { get; set; } = "";
    public string? Label { get; set; }
    public bool HasPassword { get; set; }
    public int MaxUses { get; set; }
    public int UsedCount { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAtUtc { get; set; }

    public string LabelFa => string.IsNullOrWhiteSpace(Label) ? "—" : Label!;
    public string PasswordFa => HasPassword ? "دارد" : "بدون رمز";
    public string QuotaFa => MaxUses == 0 ? "نامحدود" : $"{UsedCount}/{MaxUses}";
    public string StatusFa => IsActive ? "فعال" : "ابطال‌شده";
    public string CreatedAtFa => CreatedAtUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm");

    public static ClassCodeRow From(SchoolExam.Core.Dtos.ClassCodeDto c) => new()
    {
        Id = c.Id, ClassId = c.ClassId, Code = c.Code, Label = c.Label,
        HasPassword = c.HasPassword, MaxUses = c.MaxUses, UsedCount = c.UsedCount,
        IsActive = c.IsActive, CreatedAtUtc = c.CreatedAtUtc
    };
}
