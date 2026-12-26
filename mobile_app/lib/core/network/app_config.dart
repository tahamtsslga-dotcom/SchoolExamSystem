// v1.3.0: دامنهٔ مدرسه می‌تواند هنگام ساخت APK داخل برنامه جاسازی شود:
// flutter build apk --dart-define=SCHOOL_HOST=exam.myschool.ir
// اگر خالی باشد، اپ در بار اول یک‌بار دامنه را از دانش‌آموز می‌پرسد.
const String kDefaultSchoolHost = String.fromEnvironment('SCHOOL_HOST', defaultValue: '');
