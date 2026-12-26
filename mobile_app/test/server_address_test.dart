import 'package:flutter_test/flutter_test.dart';
import 'package:dio/dio.dart';
import 'package:school_exam/core/network/server_address.dart';
import 'package:school_exam/core/network/api_client.dart';

void main() {
  group('normalizeServerAddress — v1.3.0 https-first', () {
    test('دامنه بدون scheme → https (تونل ابری)', () {
      expect(normalizeServerAddress('exam.myschool.ir'), 'https://exam.myschool.ir');
    });
    test('https کامل — دست‌نخورده', () {
      expect(normalizeServerAddress('https://exam.myschool.ir'), 'https://exam.myschool.ir');
    });
    test('https با اسلش و فاصله', () {
      expect(normalizeServerAddress('  https://exam.myschool.ir/  '), 'https://exam.myschool.ir');
    });
    test('http صریح محلی قدیمی — پورت ۵۰۰۰ خودکار', () {
      expect(normalizeServerAddress('http://192.168.1.10'), 'http://192.168.1.10:5000');
      expect(normalizeServerAddress('http://192.168.1.10:5000'), 'http://192.168.1.10:5000');
    });
    test('پورت سفارشی http حفظ می‌شود', () {
      expect(normalizeServerAddress('http://192.168.1.10:8080'), 'http://192.168.1.10:8080');
    });
    test('https هرگز پورت ۵۰۰۰ نمی‌گیرد', () {
      expect(normalizeServerAddress('https://exam.myschool.ir:8443'), 'https://exam.myschool.ir:8443');
    });
    test('خالی', () {
      expect(normalizeServerAddress('   '), '');
    });
  });

  group('mapDioError', () {
    final ro = RequestOptions(path: '/api/auth/login');

    test('connectionTimeout → راهنمای فایروال', () {
      final e = DioException(requestOptions: ro, type: DioExceptionType.connectionTimeout);
      final msg = ApiClient.mapDioError(e).message;
      expect(msg, contains('فایروال'));
      expect(msg, contains('رفع مشکل فایروال'));
      expect(msg, contains('Wi-Fi'));
    });

    test('connectionError → راهنمای آدرس', () {
      final e = DioException(requestOptions: ro, type: DioExceptionType.connectionError);
      final msg = ApiClient.mapDioError(e).message;
      expect(msg, contains('برقرار نشد'));
      expect(msg, contains('192.168'));
    });

    test('پاسخ ۴۰۱ سرور → پیام سرور (رمز اشتباه) اولویت دارد', () {
      final e = DioException(requestOptions: ro,
          response: Response(requestOptions: ro, statusCode: 401,
              data: {'message': 'نام کاربری یا رمز عبور اشتباه است.'}));
      expect(ApiClient.mapDioError(e).message, contains('نام کاربری یا رمز عبور اشتباه است'));
    });

    test('پاسخ سرور با پیام mismatch نقش → همان پیام نشان داده می‌شود', () {
      final e = DioException(requestOptions: ro,
          response: Response(requestOptions: ro, statusCode: 403,
              data: {'message': 'این حساب معلم است و فقط از پنل ویندوز وارد می‌شود.'}));
      expect(ApiClient.mapDioError(e).message, contains('معلم است'));
    });
  });
}
