# معماری SchoolExamSystem

## ۱. نمای کلی

سامانه از سه بخش اصلی تشکیل شده که همه به یک **سرور مرکزی در شبکه داخلی مدرسه** وصل می‌شوند:

```
┌────────────────────────┐        HTTP / SignalR (WebSocket)         ┌──────────────────────────────┐
│  اپ دانش‌آموز (Android) │  ◄──────────────────────────────────────► │  کامپیوتر معلم (ویندوز)        │
│  Flutter + Riverpod    │     REST API + SignalR + JWT              │  WPF (MVVM)                   │
│  MediaProjection       │                                           │  ├ پنل مدیریت                │
└────────────────────────┘                                           │  ├ سرور ASP.NET Core داخلی    │
                                                                     │  └ SQLite + فایل‌ها           │
                                                                     └──────────────────────────────┘
```

- سرور به‌صورت **درون‌فرآیندی** داخل برنامه ویندوز اجرا می‌شود (Kestrel روی پورت ۵۰۰۰). همان سرور به‌صورت مستقل هم قابل اجراست (`SchoolExam.Api`).
- همه ارتباط‌ها با **JWT** احراز هویت می‌شوند؛ SignalR با توکن در Query String هم پشتیبانی می‌شود.
- اینترنت برای عملکرد اصلی لازم نیست؛ معماری طوری است که در آینده با قرار دادن سرور روی IP عمومی یا Tunnel، اتصال از راه دور اضافه شود.

## ۲. لایه‌بندی Backend

```
backend/
├── SchoolExam.Core            مدل‌های دامنه، DTO، اینترفیس‌ها، Enumها (بدون وابستگی)
├── SchoolExam.Infrastructure  EF Core + SQLite، ExamSessionEngine، سرویس‌ها، Worker زمان‌بندی
├── SchoolExam.Api             Controllerها، Hubها، JWT، Swagger، Program.cs مستقل + ApiHostFactory
└── SchoolExam.Tests           تست‌های Unit و Integration (WebApplicationFactory)
```

قاعده: `Api → Infrastructure → Core`. هیچ وابستگی معکوسی وجود ندارد.

### ExamSessionEngine (هسته سامانه)

مسئول چرخه حیات آزمون در سمت سرور:

- `StartExam` → محاسبه `EndAt` روی **ساعت سرور** و ثبت در دیتابیس؛ بعد از این نقطه، هیچ کلاینتی نمی‌تواند زمان پایان را تغییر دهد.
- `ExamExpirationWorker` (BackgroundService، هر ۳ ثانیه) → آزمون‌های منقضی را به‌صورت خودکار `Ended` و قفل می‌کند.
- `JoinSession` → ایجاد/بازگشت `ExamSession` برای دانش‌آموز، فقط وقتی آزمون `Active` است.
- `ProcessEvents` → دریافت دسته‌ای رویدادها با `EventId` یکتا (GUID)؛ **ذخیره idempotent** (تکرار همگام‌سازی گزارش تکراری نمی‌سازد)، ذخیره‌ی **دو زمان مجزا**: `ClientTimeUtc` و `ReceivedAtUtc`.
- تشخیص ناهنجاری ساعت: اگر اختلاف `ClientTimeUtc` با `ReceivedAtUtc` از آستانه (پیش‌فرض ۹۰ ثانیه) بیشتر باشد رویداد `ClockAnomaly` ثبت و به پنل معلم اطلاع داده می‌شود. **این تشخیص قطعی نیست** و تضمین امنیتی مطلق ارائه نمی‌دهد (پوشش‌ها در docs/SECURITY-NOTES.md).
- انتشار لحظه‌ای وضعیت به پنل معلم از طریق SignalR.

## ۳. برنامه ویندوز (WPF)

```
windows_app/
├── SchoolExam.Windows.Core    ViewModelها + سرویس‌ها (ApiClient، MonitorService) — قابل تست روی هر پلتفرم
├── SchoolExam.Windows.App     WPF + MVVM، UI فارسی RTL، تم Light/Dark، فونت Vazirmatn
└── SchoolExam.Windows.Tests   تست xunit برای منطق و ViewModelها
```

- پنل با **HTTP به سرور درون‌فرآیندی** خودش صحبت می‌کند (همان مسیر موبایل)؛ یعنی اگر سرور در آینده روی دستگاه دیگری اجرا شود، پنل بدون تغییر کار می‌کند.
- MVVM با `CommunityToolkit.Mvvm`، DI با `Microsoft.Extensions.DependencyInjection`.
- نظارت زنده: اتصال SignalR به Hub، دریافت فریم‌های JPEG، نمایش شبکه‌ای + بزرگ‌نمایی.

## ۴. اپ موبایل (Flutter)

```
mobile_app/lib/
├── core/
│   ├── network/      ApiClient (dio) + SignalrService + ServerClock (جبران اختلاف ساعت با سرور)
│   ├── engine/       ExamSessionEngine کلاینت: تایمر سرورمحور، رویدادها، صف آفلاین sqflite، همگام‌سازی
│   ├── services/     ScreenShareService (MethodChannel ↔ MediaProjection)، FileService
│   └── storage/      ذخیره توکن و رویدادها
└── features/
    ├── auth/         ورود/ثبت‌نام
    ├── classes/      عضویت با کد و رمز، لیست کلاس‌ها
    ├── exams/        آزمون فعال: برگه (تصویر/PDF)، تایمر، ذخیره عکس سوال، تاریخچه
    └── monitor/      رضایت‌نامه اشتراک صفحه + وضعیت
```

- **Clean Architecture**: `presentation ← domain ← data`؛ مدیریت وضعیت با Riverpod؛ لایه‌ها فقط با اینترفیس صحبت می‌کنند.
- تایمر آزمون: `EndAt` از سرور + `offset = serverTime - deviceTime`؛ تیک هر ثانیه از روی ساعت سرور محاسبه می‌شود، پس تغییر ساعت گوشی تایمر را دور نمی‌زند و اختلاف بزرگ به‌عنوان `ClockAnomaly` گزارش می‌شود.
- آفلاین: همه رویدادها اول در sqflite (با UUID و وضعیت sync) ذخیره می‌شوند؛ سرویس همگام‌سازی پس از وصل شدن، دسته‌ای ارسال می‌کند. برگه قبلاً دانلود‌شده و تصاویر ضبط‌شده محلی باقی می‌مانند.

## ۵. اشتراک صفحه (Android)

- مجوز رسمی با `MediaProjectionManager.createScreenCaptureIntent()` + سرویس Foreground (`foregroundServiceType="mediaProjection"`)، نیازمند رضایت صریح کاربر در دیالوگ اپ.
- فریم‌ها: `ImageReader` (RGBA) → Bitmap → مقیاس به عرض حداکثر ۷۲۰px → JPEG با کیفیت ۵۵ → Base64 → SignalR. **فقط** وقتی تغییر محسوس وجود دارد و با فاصله حداقل ~۱٫۵ ثانیه ارسال می‌شود تا پهنای باند و CPU کنترل شود.
- توقف اشتراک (توسط دانش‌آموز یا سیستم) رویداد `ScreenShareStopped` تولید می‌کند.

## ۶. دیتابیس و فایل‌ها

- SQLite در `%ProgramData%\SchoolExamSystem\data\` (ویندوز) یا `data/` محلی (توسعه).
- فایل‌های آپلود (تصویر/PDF) روی دیسک سرور با نام GUID ذخیره و از طریق `/api/files/{id}` با احراز هویت استریم می‌شوند.
- پشتیبان‌گیری: Zip از فایل دیتابیس + پوشه فایل‌ها، با تاریخ و ساعت در نام.
- ارتقا به PostgreSQL: تنها تغییر لازم، Provider جدید EF Core است؛ مدل دامنه مستقل از Provider طراحی شده.

## ۷. امنیت — مرزهای واقعی

- رمز کلاس و رمز کاربران با BCrypt هش می‌شوند؛ JWT با کلید تصادفی که در اولین اجرا تولید و ذخیره می‌شود.
- آدرس‌های حساس (گزارش‌ها، مانیتورینگ، آزمون) فقط با نقش معلم در دسترس‌اند؛ دانش‌آموز فقط داده کلاس/آزمون خودش را می‌بیند.
- چون ترافیک روی HTTP داخل LAN است، **رمزنگاری انتقال تا استقرار HTTPS محلی انجام نشده**؛ این محدودیت شناخته‌شده و مستند است (docs/SECURITY-NOTES.md).
