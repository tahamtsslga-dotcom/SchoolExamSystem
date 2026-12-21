import 'dart:async';
import 'package:connectivity_plus/connectivity_plus.dart';

// ===== پایش اتصال اینترنت =====
// رویدادهای قطع/وصل اینترنت را به موتور آزمون می‌دهد
class ConnectivityWatcher {
  final StreamController<bool> _controller = StreamController<bool>.broadcast();
  StreamSubscription<List<ConnectivityResult>>? _sub;
  bool _isOnline = true;
  bool get isOnline => _isOnline;

  /// true = آنلاین، false = آفلاین
  Stream<bool> get onConnectionChange => _controller.stream;

  void start() {
    _sub?.cancel();
    _sub = Connectivity().onConnectivityChanged.listen((results) {
      final online = results.isNotEmpty && results.any((r) => r != ConnectivityResult.none);
      if (online != _isOnline) {
        _isOnline = online;
        _controller.add(online);
      }
    });
  }

  void dispose() {
    _sub?.cancel();
    _controller.close();
  }
}
