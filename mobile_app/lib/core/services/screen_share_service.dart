import 'dart:async';
import 'package:flutter/services.dart';

// ===== سرویس اشتراک صفحه =====
// پل بین Dart و MediaProjection اندروید (مجوز رسمی سیستم‌عامل).
// فریم‌ها در Kotlin ضبط، فشرده و از طریق EventChannel به Dart می‌آیند و
// از همان‌جا با SignalR به سرور ارسال می‌شوند.
class ScreenShareService {
  static const _channel = MethodChannel('ir.schoolexam.mobile/screenshare');
  static const _frames = EventChannel('ir.schoolexam.mobile/frames');

  final StreamController<FrameInfo> _frameCtl = StreamController<FrameInfo>.broadcast();
  final StreamController<String> _statusCtl = StreamController<String>.broadcast();

  /// فریم‌های JPEG آماده ارسال
  Stream<FrameInfo> get frames => _frameCtl.stream;
  /// started / stopped / denied / error:...
  Stream<String> get status => _statusCtl.stream;
  bool running = false;
  int _seq = 0;

  Future<void> init() async {
    _frames.receiveBroadcastStream().listen((data) {
      if (data is Map) {
        _seq++;
        _frameCtl.add(FrameInfo(
          base64: data['data'] as String? ?? '',
          width: (data['width'] as num?)?.toInt() ?? 0,
          height: (data['height'] as num?)?.toInt() ?? 0,
          seq: _seq,
        ));
      }
    }, onError: (_) {});
    _channel.setMethodCallHandler((call) async {
      switch (call.method) {
        case 'onShareStatus':
          final s = call.arguments as String? ?? '';
          running = s == 'started';
          _statusCtl.add(s);
          break;
      }
      return null;
    });
  }

  /// درخواست مجوز رسمی MediaProjection — پس از رضایت کاربر در دیالوگ اپ
  Future<bool> requestStart() async {
    try {
      final r = await _channel.invokeMethod<bool>('start');
      return r == true;
    } on PlatformException {
      return false;
    }
  }

  Future<void> stop() async {
    try {
      await _channel.invokeMethod('stop');
    } on PlatformException {
      // سرویس ممکن است از قبل متوقف شده باشد
    }
    running = false;
  }

  /// ذخیره عکس سوال در گالری دستگاه — با مجوز رسمی اندروید
  Future<bool> saveImageToGallery(List<int> bytes, String fileName) async {
    try {
      final r = await _channel.invokeMethod<bool>('saveImage', {
        'bytes': Uint8List.fromList(bytes),
        'fileName': fileName,
      });
      return r == true;
    } on PlatformException {
      return false;
    }
  }
}

class FrameInfo {
  final String base64;
  final int width;
  final int height;
  final int seq;
  const FrameInfo({required this.base64, required this.width, required this.height, required this.seq});
}
