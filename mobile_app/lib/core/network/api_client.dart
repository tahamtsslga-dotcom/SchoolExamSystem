import 'package:dio/dio.dart';
import 'models.dart';

// ===== کلاینت REST با احراز هویت JWT =====
class ApiException implements Exception {
  final String message;
  final int? statusCode;
  ApiException(this.message, [this.statusCode]);
  @override
  String toString() => message;
}

class ApiClient {
  late final Dio _dio;
  String? _token;
  String baseUrl;

  ApiClient._(this.baseUrl) {
    _dio = Dio(BaseOptions(
      baseUrl: baseUrl.endsWith('/') ? baseUrl : '$baseUrl/',
      connectTimeout: const Duration(seconds: 10),
      receiveTimeout: const Duration(seconds: 30),
    ));
  }

  factory ApiClient.create(String baseUrl) => ApiClient._(baseUrl);

  void setToken(String? token) {
    _token = token;
    _dio.options.headers['Authorization'] = token == null ? null : 'Bearer $token';
  }

  String? get token => _token;

  ApiException _err(DioException e) => mapDioError(e);

  // v1.1.2: استاتیک و عمومی — تست‌پذیر بدون اتصال واقعی
  static ApiException mapDioError(DioException e) {
    final code = e.response?.statusCode;
    final body = e.response?.data;
    // پیام صریح سرور (مثلاً رمز اشتباه) اولویت دارد
    if (body is Map && body['message'] != null) return ApiException(body['message'].toString(), code);

    // v1.1.2: تایم‌اوت یعنی درخواست رفت ولی پاسخی نرسید — معمولاً فایروال ویندوز
    String msg;
    if (e.type == DioExceptionType.connectionTimeout || e.type == DioExceptionType.receiveTimeout) {
      msg = 'پاسخی از سرور نرسید (زمان اتصال به پایان رسید).\n'
          'معمولاً فایروال ویندوز درخواست گوشی را می‌بندد: در پنل ویندوز ← تب تنظیمات ← دکمهٔ «رفع مشکل فایروال» را بزنید.\n'
          'همچنین گوشی و کامپیوتر باید روی یک Wi-Fi باشند (اینترنت موبایل کار نمی‌کند).';
    } else if (e.type == DioExceptionType.connectionError) {
      msg = 'اتصال به سرور برقرار نشد. آدرس را بررسی کنید — مثال: http://192.168.1.10:5000\n'
          'در پنل ویندوز ← تب تنظیمات، آدرس درست و دکمهٔ رفع مشکل فایروال را می‌بینید.';
    } else {
      msg = 'خطای شبکه — سرور در دسترس نیست.';
    }
    return ApiException(msg, code);
  }

  // ---------- عمومی ----------
  Future<({DateTime serverTimeUtc})> time() async {
    try {
      final r = await _dio.get('api/time');
      final j = r.data as Map<String, dynamic>;
      return (serverTimeUtc: DateTime.parse(j['serverTimeUtc'].toString()).toUtc());
    } on DioException catch (e) {
      throw _err(e);
    }
  }

  // ---------- احراز هویت ----------
  Future<UserDto> login(String username, String password) async {
    try {
      final r = await _dio.post('api/auth/login', data: {'username': username, 'password': password, 'role': 2});
      final j = r.data as Map<String, dynamic>;
      setToken(j['token'] as String);
      return UserDto.fromJson(j['user'] as Map<String, dynamic>);
    } on DioException catch (e) {
      throw _err(e);
    }
  }

  Future<UserDto> register(String fullName, String username, String password) async {
    try {
      final r = await _dio.post('api/auth/register', data: {'fullName': fullName, 'username': username, 'password': password});
      return UserDto.fromJson(r.data as Map<String, dynamic>);
    } on DioException catch (e) {
      throw _err(e);
    }
  }

  // ---------- کلاس‌ها ----------
  Future<List<ClassDto>> classes() async {
    try {
      final r = await _dio.get('api/classes');
      return (r.data as List).map((e) => ClassDto.fromJson(e as Map<String, dynamic>)).toList();
    } on DioException catch (e) {
      throw _err(e);
    }
  }

  Future<ClassDto> joinClass(String code, String password) async {
    try {
      final r = await _dio.post('api/classes/join', data: {'code': code, 'password': password});
      return ClassDto.fromJson(r.data as Map<String, dynamic>);
    } on DioException catch (e) {
      throw _err(e);
    }
  }

  // ---------- آزمون‌ها ----------
  Future<List<ExamDto>> activeExams() async {
    try {
      final r = await _dio.get('api/exams/active');
      return (r.data as List).map((e) => ExamDto.fromJson(e as Map<String, dynamic>)).toList();
    } on DioException catch (e) {
      throw _err(e);
    }
  }

  Future<ExamPaperDto> paper(String examId) async {
    try {
      final r = await _dio.get('api/exams/paper/$examId');
      return ExamPaperDto.fromJson(r.data as Map<String, dynamic>);
    } on DioException catch (e) {
      throw _err(e);
    }
  }

  Future<JoinExamResponse> joinSession(String examId) async {
    try {
      final r = await _dio.post('api/exams/$examId/sessions/join', data: {});
      return JoinExamResponse.fromJson(r.data as Map<String, dynamic>);
    } on DioException catch (e) {
      throw _err(e);
    }
  }

  // ---------- فایل‌ها (برگه) ----------
  Future<List<int>> downloadFile(String fileId) async {
    try {
      final r = await _dio.get<List<int>>('api/files/$fileId',
          options: Options(responseType: ResponseType.bytes));
      return r.data ?? [];
    } on DioException catch (e) {
      throw _err(e);
    }
  }

  // ---------- تاریخچه ----------
  Future<List<StudentHistoryItem>> myHistory() async {
    try {
      final r = await _dio.get('api/reports/me');
      return (r.data as List).map((e) => StudentHistoryItem.fromJson(e as Map<String, dynamic>)).toList();
    } on DioException catch (e) {
      throw _err(e);
    }
  }
}

// ===== اینترفیس موردنیاز موتور آزمون — برای تست قابل فیک است =====
abstract class ExamApi {
  Future<JoinExamResponse> joinSession(String examId);
  Future<ExamPaperDto> paper(String examId);
  Future<void> sendEvents(String sessionId, List<Map<String, dynamic>> events);
  Future<void> finishSession(String sessionId);
  Future<void> heartbeat(String sessionId, String status);
  Future<List<int>> downloadFile(String fileId);
}

class DioExamApi implements ExamApi {
  final ApiClient client;
  DioExamApi(this.client);

  @override
  Future<JoinExamResponse> joinSession(String examId) => client.joinSession(examId);

  @override
  Future<ExamPaperDto> paper(String examId) => client.paper(examId);

  @override
  Future<void> sendEvents(String sessionId, List<Map<String, dynamic>> events) async {
    await client._dio.post('api/sessions/$sessionId/events', data: {'events': events});
  }

  @override
  Future<void> finishSession(String sessionId) async {
    await client._dio.post('api/sessions/$sessionId/finish', data: {});
  }

  @override
  Future<void> heartbeat(String sessionId, String status) async {
    try {
      await client._dio.post('api/sessions/$sessionId/heartbeat', data: {'status': status});
    } on DioException {
      // ضربان شکست‌خورده نباید در جریان آزمون اخلال کند — در صف بعدی تلاش می‌شود
    }
  }

  @override
  Future<List<int>> downloadFile(String fileId) => client.downloadFile(fileId);
}
