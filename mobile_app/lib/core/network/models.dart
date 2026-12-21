// ===== مدل‌های دامنه و DTO مشترک با بک‌اند =====
// نام فیلدها camelCase — همان قرارداد JSON سرور

class UserDto {
  final String id;
  final String username;
  final String fullName;
  final int role; // 1=معلم 2=دانش‌آموز
  UserDto({required this.id, required this.username, required this.fullName, required this.role});
  factory UserDto.fromJson(Map<String, dynamic> j) => UserDto(
        id: j['id'] as String,
        username: j['username'] as String? ?? '',
        fullName: j['fullName'] as String? ?? '',
        role: (j['role'] as num?)?.toInt() ?? 2,
      );
}

class ClassDto {
  final String id;
  final String name;
  final String code;
  final int studentCount;
  final int examCount;
  ClassDto({required this.id, required this.name, required this.code, this.studentCount = 0, this.examCount = 0});
  factory ClassDto.fromJson(Map<String, dynamic> j) => ClassDto(
        id: j['id'] as String,
        name: j['name'] as String? ?? '',
        code: j['code'] as String? ?? '',
        studentCount: (j['studentCount'] as num?)?.toInt() ?? 0,
        examCount: (j['examCount'] as num?)?.toInt() ?? 0,
      );
}

class ExamDto {
  final String id;
  final String title;
  final String? description;
  final String className;
  final int durationMinutes;
  final String status; // Draft / Published / Active / Ended
  final int questionCount;
  final DateTime? startedAtUtc;
  final DateTime? endAtUtc;
  ExamDto({
    required this.id,
    required this.title,
    this.description,
    required this.className,
    required this.durationMinutes,
    required this.status,
    required this.questionCount,
    this.startedAtUtc,
    this.endAtUtc,
  });

  bool get isActive => status == 'Active';
  bool get isUpcoming => status == 'Published';

  factory ExamDto.fromJson(Map<String, dynamic> j) => ExamDto(
        id: j['id'] as String,
        title: j['title'] as String? ?? '',
        description: j['description'] as String?,
        className: j['className'] as String? ?? '',
        durationMinutes: (j['durationMinutes'] as num?)?.toInt() ?? 0,
        status: j['status'] as String? ?? '',
        questionCount: (j['questionCount'] as num?)?.toInt() ?? 0,
        startedAtUtc: _parseDate(j['startedAtUtc']),
        endAtUtc: _parseDate(j['endAtUtc']),
      );

  static DateTime? _parseDate(dynamic v) =>
      v == null ? null : DateTime.tryParse(v.toString())?.toUtc();
}

class PaperQuestion {
  final int order;
  final String? text;
  final String? imageFileId;
  final String? pdfFileId;
  final double score;
  PaperQuestion({required this.order, this.text, this.imageFileId, this.pdfFileId, required this.score});
  factory PaperQuestion.fromJson(Map<String, dynamic> j) => PaperQuestion(
        order: (j['order'] as num).toInt(),
        text: j['text'] as String?,
        imageFileId: j['imageFileId'] as String?,
        pdfFileId: j['pdfFileId'] as String?,
        score: (j['score'] as num?)?.toDouble() ?? 1,
      );
}

class ExamPaperDto {
  final String examId;
  final String title;
  final String? description;
  final DateTime endAtUtc;
  final DateTime serverTimeUtc;
  final List<PaperQuestion> questions;
  ExamPaperDto({
    required this.examId,
    required this.title,
    this.description,
    required this.endAtUtc,
    required this.serverTimeUtc,
    required this.questions,
  });
  factory ExamPaperDto.fromJson(Map<String, dynamic> j) => ExamPaperDto(
        examId: j['examId'] as String,
        title: j['title'] as String? ?? '',
        description: j['description'] as String?,
        endAtUtc: DateTime.parse(j['endAtUtc'].toString()).toUtc(),
        serverTimeUtc: DateTime.parse(j['serverTimeUtc'].toString()).toUtc(),
        questions: ((j['questions'] as List?) ?? [])
            .map((q) => PaperQuestion.fromJson(q as Map<String, dynamic>))
            .toList(),
      );
}

class JoinExamResponse {
  final String sessionId;
  final DateTime endAtUtc;
  final DateTime serverTimeUtc;
  final int durationRemainingSeconds;
  JoinExamResponse({
    required this.sessionId,
    required this.endAtUtc,
    required this.serverTimeUtc,
    required this.durationRemainingSeconds,
  });
  factory JoinExamResponse.fromJson(Map<String, dynamic> j) => JoinExamResponse(
        sessionId: j['sessionId'] as String,
        endAtUtc: DateTime.parse(j['endAtUtc'].toString()).toUtc(),
        serverTimeUtc: DateTime.parse(j['serverTimeUtc'].toString()).toUtc(),
        durationRemainingSeconds: (j['durationRemainingSeconds'] as num).toInt(),
      );
}

class StudentHistoryItem {
  final String examId;
  final String title;
  final String status;
  final String sessionStatus;
  final DateTime? startedAtUtc;
  final DateTime? endAtUtc;
  final int internetLostCount;
  final int appExitCount;
  StudentHistoryItem({
    required this.examId,
    required this.title,
    required this.status,
    required this.sessionStatus,
    this.startedAtUtc,
    this.endAtUtc,
    required this.internetLostCount,
    required this.appExitCount,
  });
  factory StudentHistoryItem.fromJson(Map<String, dynamic> j) => StudentHistoryItem(
        examId: j['examId'] as String,
        title: j['title'] as String? ?? '',
        status: j['status'] as String? ?? '',
        sessionStatus: j['sessionStatus'] as String? ?? '',
        startedAtUtc: DateTime.tryParse(j['startedAtUtc']?.toString() ?? '')?.toUtc(),
        endAtUtc: DateTime.tryParse(j['endAtUtc']?.toString() ?? '')?.toUtc(),
        internetLostCount: (j['internetLostCount'] as num?)?.toInt() ?? 0,
        appExitCount: (j['appExitCount'] as num?)?.toInt() ?? 0,
      );
}

// ===== کد رویدادها =====
// شناسه یکتا (GUID) سمت کلاینت ساخته می‌شود تا همگام‌سازی چندباره گزارش تکراری نسازد
class EventType {
  static const sessionJoined = 1;
  static const paperReceived = 2;
  static const appExit = 3;
  static const appReturn = 4;
  static const internetLost = 5;
  static const internetRestored = 6;
  static const reconnected = 7;
  static const screenShareStarted = 8;
  static const screenShareStopped = 9;
  static const offlineImageCaptured = 10;
  static const syncCompleted = 11;
  static const clockAnomaly = 12;
}

String eventTypeFa(int type) => switch (type) {
      EventType.sessionJoined => 'ورود به آزمون',
      EventType.paperReceived => 'دریافت برگه',
      EventType.appExit => 'خروج از برنامه',
      EventType.appReturn => 'بازگشت به برنامه',
      EventType.internetLost => 'قطع اینترنت',
      EventType.internetRestored => 'اتصال مجدد اینترنت',
      EventType.reconnected => 'اتصال مجدد به سرور',
      EventType.screenShareStarted => 'شروع اشتراک صفحه',
      EventType.screenShareStopped => 'توقف اشتراک صفحه',
      EventType.offlineImageCaptured => 'ثبت تصویر آفلاین',
      EventType.syncCompleted => 'همگام‌سازی',
      EventType.clockAnomaly => 'ناهنجاری ساعت دستگاه',
      _ => 'رویداد $type',
    };
