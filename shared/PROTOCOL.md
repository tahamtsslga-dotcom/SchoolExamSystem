# قرارداد مشترک API و SignalR

منبع حقیقت قرارداد بین سه کامپوننت (Backend / پنل ویندوز / اپ موبایل). جزئیات کامل REST در [docs/API.md](../docs/API.md).

## قراردادهای ثابت

1. **JSON**: نام فیلدها camelCase؛ زمان‌ها ISO 8601 UTC با پسوند `Z`.
2. **خطاها**: `{ "message": "..." }` با کد HTTP مناسب؛ `423 Locked` برای آزمون قفل‌شده.
3. **احراز هویت**: هدر `Authorization: Bearer <JWT>`؛ در SignalR با Query String `?access_token=...` روی `/hubs/exam`.
4. **کدهای رویداد**: enum مشترک — سمت .NET: `SchoolExam.Core.Domain.ExamEventType`؛ سمت Dart: `EventType` در `mobile_app/lib/core/network/models.dart`؛ سمت پنل: `Panel.Core.Models.EventTypeFa`.
5. **شناسه رویداد**: GUID ساخته‌شده در کلاینت؛ سرور با ایندکس یکتا تکراری‌ها را می‌پذیرد و نادیده می‌گیرد (`duplicated`).
6. **دو زمان در هر رویداد**: `clientTimeUtc` (زمان ثبت کلاینت) و `receivedAtUtc`/`serverTimeUtc` (زمان دریافت سرور) — جداگانه ذخیره و در گزارش‌ها نمایش داده می‌شوند.

## Hub: `/hubs/exam`

### سرور → کلاینت (payload یکپارچه JSON)
| رخداد | Payload |
|---|---|
| `examStarted` | `{examId, title, endAtUtc, serverTimeUtc}` |
| `examEnded` | `{examId, reason: "time"|"teacher", serverTimeUtc}` |
| `studentEvent` | `{examId, studentId, type, serverTimeUtc}` |
| `screenFrame` | `{studentId, examId, data(base64 JPEG ≤720px, q55), width, height, seq, receivedAtUtc}` |
| `presence` | `{studentId, examId, online}` |

### کلاینت → سرور
| متد | Args |
|---|---|
| `StudentHello(examId)` | عضویت دانش‌آموز در گروه آزمون |
| `Heartbeat(examId, status)` | status: `online` / `offline` |
| `ScreenFrame(examId, data, width, height, seq, clientTimeUtc)` | فقط JPEG فشرده — تصویر خام ممنوع |
| `TeacherJoin()` | عضویت معلم در گروه مانیتورینگ |

## محدودیت‌های انتقال

- سقف پیام دریافتی SignalR سرور: ۱۰MB (فریم JPEG 720p/55 حدود ۶۰–۱۵۰KB است).
- نرخ ارسال فریم کلاینت: حداقل ~۱٫۵ ثانیه بین فریم‌ها + skip فریم بدون تغییر.
- نگهداری اتصال: KeepAlive ۱۵ ثانیه؛ اتصال مجدد خودکار با backoff در هر دو کلاینت.
