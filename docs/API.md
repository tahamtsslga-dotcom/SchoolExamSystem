# مستندات API و SignalR

Base URL پیش‌فرض: `http://<server-ip>:5000`
احراز هویت: هدر `Authorization: Bearer <JWT>` برای همه مسیرها به‌جز `login/register/time`.

## REST API

### زمان سرور
| متد | مسیر | نقش | توضیح |
|---|---|---|---|
| GET | `/api/time` | عمومی | `{ "serverTimeUtc": "..." }` برای همگام‌سازی ساعت کلاینت‌ها |

### احراز هویت
| متد | مسیر | توضیح |
|---|---|---|
| POST | `/api/auth/login` | `{username, password, role}` → `{token, user}` |
| POST | `/api/auth/register` | ثبت‌نام دانش‌آموز: `{fullName, username, password}` |
| POST | `/api/auth/teachers` | ساخت حساب معلم (فقط معلم) |
| POST | `/api/auth/change-password` | تغییر رمز خود کاربر |
| GET | `/api/auth/me` | اطلاعات کاربر جاری |

### کلاس‌ها (نقش معلم، مگر ذکر شده)
| متد | مسیر | توضیح |
|---|---|---|
| GET | `/api/classes` | کلاس‌های معلم / کلاس‌های دانش‌آموز |
| POST | `/api/classes` | `{name, password}` → کد کلاس تولید می‌شود |
| PUT | `/api/classes/{id}` | ویرایش نام/رمز |
| DELETE | `/api/classes/{id}` | حذف کلاس |
| POST | `/api/classes/join` | دانش‌آموز: `{code, password?}` → عضویت با «کد اصلی کلاس + رمز کلاس» یا «رمز ورود اختصاصی» |
| GET | `/api/classes/{id}/codes` | فهرست رمزهای ورود کلاس |
| POST | `/api/classes/{id}/codes` | ساخت رمز ورود: `{label?, password?, maxUses?}` → کد ۸ کاراکتری؛ **رمز فقط یک‌بار در پاسخ برمی‌گردد** |
| POST | `/api/classes/{id}/codes/{codeId}/reset-password` | ریست/حذف رمز یک کد (`password: null` = حذف رمز) |
| POST | `/api/classes/{id}/codes/{codeId}/revoke` | ابطال رمز ورود |
| POST | `/api/classes/{id}/codes/{codeId}/enable` | فعال‌سازی مجدد |
| DELETE | `/api/classes/{id}/codes/{codeId}` | حذف رمز ورود |
| GET | `/api/classes/{id}/students` | لیست دانش‌آموزان کلاس |
| DELETE | `/api/classes/{id}/students/{studentId}` | حذف عضویت |

### آزمون‌ها
| متد | مسیر | نقش | توضیح |
|---|---|---|---|
| GET | `/api/exams` | معلم | لیست آزمون‌ها |
| POST | `/api/exams` | معلم | `{title, description, classId, durationMinutes, questions[]}` |
| PUT | `/api/exams/{id}` | معلم | ویرایش (فقط حالت Draft) |
| DELETE | `/api/exams/{id}` | معلم | حذف (فقط Draft) |
| POST | `/api/exams/{id}/publish` | معلم | انتشار به کلاس |
| POST | `/api/exams/{id}/start` | معلم | شروع واقعی: تایمر مرکزی روی سرور قفل می‌شود |
| POST | `/api/exams/{id}/stop` | معلم | پایان دستی آزمون |
| GET | `/api/exams/{id}/monitor` | معلم | وضعیت زنده همه دانش‌آموزان |
| GET | `/api/exams/paper/{id}` | دانش‌آموز | برگه آزمون (سوالات + آدرس فایل‌ها) |
| GET | `/api/exams/active` | دانش‌آموز | آزمون‌های فعال کلاس‌های او |

> **سمنتیک عضویت (v1.1.0):** هر کلاس می‌تواند **چندین رمز ورود** داشته باشد؛ هر رمز یک کد یکتا، رمز عبور اختصاصی اختیاری، سهمیه مصرف (`maxUses`، صفر = نامحدود) و وضعیت فعال/ابطال دارد. عضویت جدید `usedCount` را زیاد می‌کند و پس از تکمیل سهمیه، کد رد می‌شود.

### نشست آزمون و رویدادها
| متد | مسیر | نقش | توضیح |
|---|---|---|---|
| POST | `/api/exams/{id}/sessions/join` | دانش‌آموز | ورود به آزمون → `{sessionId, endAtUtc, serverTimeUtc}` |
| POST | `/api/sessions/{id}/events` | دانش‌آموز | دسته‌ای رویداد: `[{eventId, type, clientTimeUtc, payload}]` — idempotent |
| POST | `/api/sessions/{id}/finish` | دانش‌آموز | اعلام پایان از سمت دانش‌آموز |
| POST | `/api/sessions/{id}/heartbeat` | دانش‌آموز | `{status: Online/Reconnecting}` |

### فایل‌ها
| متد | مسیر | نقش | توضیح |
|---|---|---|---|
| POST | `/api/files` | معلم | multipart upload (تصویر/PDF، حداکثر ۳۰MB) → `{fileId}` |
| GET | `/api/files/{id}` | احرازشده | استریم فایل |

### گزارش و نمره
| متد | مسیر | نقش | توضیح |
|---|---|---|---|
| GET | `/api/reports/exam/{examId}` | معلم | خلاصه گزارش کلاس |
| GET | `/api/reports/exam/{examId}/student/{studentId}` | معلم | گزارش مستقل دانش‌آموز (تمام رویدادها با دو زمان) |
| GET | `/api/reports/me` | دانش‌آموز | تاریخچه آزمون‌های خودش |
| PUT | `/api/grades` | معلم | ثبت/ویرایش نمره |
| GET | `/api/grades/exam/{examId}` | معلم | نمرات آزمون |

### تنظیمات، پشتیبان و مدیرت
| متد | مسیر | نقش | توضیح |
|---|---|---|---|
| GET/PUT | `/api/settings` | معلم | تنظیمات سرور (پورت، آستانه ساعت، …) |
| POST | `/api/backup` | معلم | ساخت پشتیبان Zip |
| GET | `/api/backup` | معلم | لیست پشتیبان‌ها |
| GET | `/api/dashboard` | معلم | آمار داشبورد |

## SignalR — Hub: `/hubs/exam`

احراز هویت: `access_token` در Query String.

### متدهای سمت کلاینت (Student → Server)
| متد | Payload | توضیح |
|---|---|---|
| `studentHello` | `{examId}` | اعلام اتصال برای یک آزمون |
| `heartbeat` | `{examId, status}` | ضربان + وضعیت اتصال |
| `screenFrame` | `{examId, data(base64), width, height, seq, clientTimeUtc}` | فریم JPEG اشتراک صفحه |
| `teacherJoin` | — | عضویت معلم در گروه مانیتورینگ |

### رخدادهای سمت سرور (Server → Client)
| رخداد | مخاطب | Payload |
|---|---|---|
| `examStarted` | دانش‌آموزان کلاس | `{examId, title, endAtUtc, serverTimeUtc}` |
| `examEnded` | همه | `{examId, reason: "time"|"teacher"}` |
| `studentEvent` | معلم | `{examId, studentId, type, clientTimeUtc, serverTimeUtc}` |
| `screenFrame` | معلم | `{examId, studentId, data, width, height, seq, receivedAtUtc}` |
| `presence` | معلم | `{studentId, examId, online}` |

## کد رویدادها (ExamEventType)

`SessionJoined, PaperReceived, AppExit, AppReturn, InternetLost, InternetRestored, Reconnected, ScreenShareStarted, ScreenShareStopped, OfflineImageCaptured, SyncCompleted, ClockAnomaly, ExamEndedByTime, ExamEndedByTeacher, SessionFinished`
