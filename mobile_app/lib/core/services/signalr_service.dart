import 'dart:async';
import 'package:signalr_netcore/signalr_client.dart';
import 'screen_share_service.dart';

// ===== اتصال زنده SignalR =====
// دریافت اعلان شروع/پایان آزمون + ارسال ضربان و فریم‌های اشتراک صفحه
class SignalrService {
  HubConnection? _conn;
  final StreamController<Map<String, dynamic>> _examStartedCtl = StreamController.broadcast();
  final StreamController<String> _examEndedCtl = StreamController.broadcast();
  final StreamController<bool> _connectedCtl = StreamController.broadcast();

  Stream<Map<String, dynamic>> get examStarted => _examStartedCtl.stream;
  Stream<String> get examEnded => _examEndedCtl.stream;
  Stream<bool> get connected => _connectedCtl.stream;
  bool get isConnected => _conn?.state == HubConnectionState.Connected;

  Future<void> connect(String baseUrl, String token) async {
    await disconnect();
    final url = '${baseUrl.replaceAll(RegExp(r'/+$'), '')}/hubs/exam';

    _conn = HubConnectionBuilder()
        .withUrl(url, options: HttpConnectionOptions(
          accessTokenFactory: () async => token,
        ))
        .withAutomaticReconnect(retryDelays: const [2000, 5000, 10000, 30000])
        .build();

    _conn!.on('examStarted', (args) {
      if (args != null && args.isNotEmpty && args.first is Map) {
        _examStartedCtl.add(Map<String, dynamic>.from(args.first as Map));
      }
    });
    _conn!.on('examEnded', (args) {
      if (args != null && args.isNotEmpty && args.first is Map) {
        final m = args.first as Map;
        _examEndedCtl.add(m['examId']?.toString() ?? '');
      }
    });
    _conn!.onreconnected(({connectionId}) async {
      _connectedCtl.add(true);
      // پس از اتصال مجدد، گروه‌ها/سلام دوباره لازم است
      await _conn!.invoke('TeacherJoin');
    });
    _conn!.onclose(({error}) => _connectedCtl.add(false));

    await _conn!.start();
    _connectedCtl.add(true);
  }

  /// اعلام اتصال دانش‌آموز برای یک آزمون
  Future<void> studentHello(String examId) async {
    if (isConnected) await _conn!.invoke('StudentHello', args: [examId]);
  }

  /// ضربان + وضعیت اتصال — در قطع اینترنت فراخوانی نمی‌شود و بی‌ضرر است
  Future<void> heartbeat(String examId, String status) async {
    if (isConnected) {
      try {
        await _conn!.invoke('Heartbeat', args: [examId, status]);
      } catch (_) {/* همگام REST جایگزین دارد */}
    }
  }

  /// ارسال فریم JPEG فشرده — فقط فریمِ تغییرکننده و با فاصله زمانی کنترل‌شده
  Future<void> sendScreenFrame(String examId, FrameInfo f, String clientTimeUtc) async {
    if (!isConnected) return;
    try {
      await _conn!.invoke('ScreenFrame', args: [
        examId,
        f.base64,
        f.width,
        f.height,
        f.seq,
        clientTimeUtc,
      ]);
    } catch (_) {
      // فریم گم‌شده اهمیت حیاتی ندارد — فریم بعدی ارسال می‌شود
    }
  }

  Future<void> disconnect() async {
    if (_conn != null) {
      try { await _conn!.stop(); } catch (_) {}
      _conn = null;
    }
  }
}
