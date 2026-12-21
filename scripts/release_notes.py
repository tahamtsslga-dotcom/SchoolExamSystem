#!/usr/bin/env python3
"""تولید توضیحات انتشار دوزبانه (فارسی + انگلیسی) برای GitHub Release.
استفاده: release_notes.py <tag> <signed:boolean>"""

import sys

tag = sys.argv[1] if len(sys.argv) > 1 else "v1.0.0"
signed = (sys.argv[2] if len(sys.argv) > 2 else "false").lower() == "true"
version = tag.lstrip("v")

apk = f"SchoolExam-Android-{tag}.apk"
exe = f"SchoolExam-Windows-{tag}.exe"
setup = f"SchoolExam-Windows-Setup-{tag}.exe"

if signed:
    apk_note_fa = "- ✅ **امضای رسمی** با Keystore ارائه‌شده از GitHub Secrets."
    apk_note_en = "- ✅ **Properly signed** with the provided keystore (GitHub Secrets)."
else:
    apk_note_fa = ("- ⚠️ **وضعیت امضا: امضاشده با کلید توسعه (debug) و امضای رسمی نیست.** "
                   "قابل نصب برای تست است؛ برای انتشار رسمی در فروشگاه/موبایل‌دستیار، Keystore را در Secrets تعریف کنید.")
    apk_note_en = ("- ⚠️ **Signing status: signed with a development (debug) key — NOT a production signature.** "
                   "Installable for testing; define a keystore in Secrets for an official signed build.")

print(f"""# انتشار SchoolExamSystem {tag}

## فارسی

**فایل‌های این نسخه:**

| فایل | توضیح |
|---|---|
| `{apk}` | اپ دانش‌آموز اندروید (Release) |
| `{exe}` | سرور + پنل معلم ویندوز — تک‌فایل self-contained x64 |
| `{setup}` | نصب‌کننده ویندوز (Inno Setup) با Shortcut و Uninstall |
| `SHA256SUMS.txt` | جمع کنترلی SHA256 همه فایل‌ها |

### وضعیت امضای APK
{apk_note_fa}

### نصب سرور ویندوز
1. `{setup}` را دانلود و نصب کنید.
2. برنامه را اجرا کنید؛ سرور روی پورت ۵۰۰۰ بالا می‌آید.
3. ورود اولیه: کاربر `admin` رمز `admin1234` — **فوراً رمز را تغییر دهید.**
4. IP شبکه در «تنظیمات» نمایش داده می‌شود؛ آن را به دانش‌آموزان بدهید.

### نصب اپ دانش‌آموز
1. `{apk}` را نصب کنید (اجازه منابع ناشناس).
2. گوشی به همان Wi-Fi/LAN مدرسه وصل باشد.
3. در اپ، آدرس سرور + نام کاربری/رمز دانش‌آموز را وارد کنید.

### شاخص‌های این نسخه
- سرور ASP.NET Core 10 + SignalR + JWT + SQLite با موتور مرکزی ExamSessionEngine
- تایمر آزمون قفل‌شده روی سرور؛ قطع اینترنت دانش‌آموز تایمر را متوقف نمی‌کند
- صف آفلاین با شناسه یکتای رویداد و همگام‌سازی بدون گزارش تکراری
- نظارت زنده با اشتراک صفحه مجاز اندروید (MediaProjection) + شبکه‌ای قابل بزرگ‌نمایی
- ثبت کامل رویدادها: ورود، دریافت برگه، خروج برنامه، قطع/وصل اینترنت، توقف اشتراک صفحه، ناهنجاری ساعت
- پنل ویندوز: داشبورد، کلاس‌ها، معلمان، آزمون‌ساز (تصویر/PDF)، نظارت زنده، گزارش، نمرات، تنظیمات، پشتیبان‌گیری
- تم روشن/تیره، فونت وزیرمتن، RTL کامل

---

## English

**Release assets:**

| File | Description |
|---|---|
| `{apk}` | Android student app (release build) |
| `{exe}` | Windows server + teacher panel — self-contained single-file x64 |
| `{setup}` | Windows installer (Inno Setup) with shortcuts and uninstaller |
| `SHA256SUMS.txt` | SHA256 checksums for all assets |

### APK signing status
{apk_note_en}

### Windows server setup
1. Download and run `{setup}`.
2. Start the app; the server listens on port 5000.
3. Initial account: user `admin`, password `admin1234` — **change it immediately.**
4. The LAN IP is shown in Settings; share it with students.

### Student app
1. Install `{apk}` (allow unknown sources).
2. Connect the phone to the school's Wi-Fi/LAN.
3. Enter the server address and student credentials in the app.

### Highlights
- ASP.NET Core 10 + SignalR + JWT + SQLite with a central ExamSessionEngine
- Server-authoritative exam timer; losing internet does not stop it
- Offline event queue with unique event IDs and duplicate-free resync
- Live monitoring via official Android MediaProjection screen sharing
- Full event audit: join, paper received, app exit, connectivity, screen share, clock anomaly
- Windows panel: dashboard, classes, teachers, exam builder (image/PDF), live monitor, reports, grades, settings, backups
- Light/Dark themes, Vazirmatn font, full RTL
""")
