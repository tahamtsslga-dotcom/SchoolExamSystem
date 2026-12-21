import 'dart:async';
import 'dart:math';
import '../network/api_client.dart';
import '../network/models.dart';
import '../network/server_clock.dart';
import '../storage/event_store.dart';
import 'connectivity_watcher.dart';
import 'package:uuid/uuid.dart';

// ===== ExamSessionEngine سمت کلاینت =====
// مسئول: تایمر سرورمحور، ثبت رویدادها (همیشه ابتدا محلی)، صف آفلاین و همگام‌سازی،
// ضربان، چرخه حیات برنامه، و قفل آزمون پس از پایان مهلت.
enum EngineState { idle, active, ended, locked }

class EngineSnapshot {
  final EngineState state;
  final int remainingSeconds;
  final bool offline;
  final int pendingEvents;
  final ExamPaperDto? paper;
  final DateTime? endAtUtc;
  const EngineSnapshot({
    required this.state,
    required this.remainingSeconds,
    required this.offline,
    required this.pendingEvents,
    this.paper,
    this.endAtUtc,
  });
}

class ExamSessionEngine {
  final ExamApi api;
  final EventStore store;
  final ServerClock clock;
  final ConnectivityWatcher connectivity;
  final void Function(String msg)? onNotice;

  String? _examId;
  String? _sessionId;
  ExamPaperDto? _paper;
  DateTime? _endAt;
  EngineState _state = EngineState.idle;
  bool _offline = false;

  Timer? _tickTimer;
  Timer? _heartbeatTimer;
  Timer? _syncTimer;
  StreamSubscription<bool>? _connSub;

  final _stateCtl = StreamController<EngineSnapshot>.broadcast();
  Stream<EngineSnapshot> get snapshotStream => _stateCtl.stream;
  EngineSnapshot get snapshot => _buildSnapshot();

  EngineState get state => _state;
  ExamPaperDto? get paper => _paper;
  bool get offline => _offline;
  bool get isActive => _state == EngineState.active;

  final Uuid _uuid = const Uuid();

  ExamSessionEngine({
    required this.api,
    required this.store,
    required this.clock,
    required this.connectivity,
    this.onNotice,
  });

  EngineSnapshot _buildSnapshot() => EngineSnapshot(
        state: _state,
        remainingSeconds: _endAt == null ? 0 : clock.remainingSeconds(_endAt!),
        offline: _offline,
        pendingEvents: 0,
        paper: _paper,
        endAtUtc: _endAt,
      );

  void _emit() {
    if (!_stateCtl.isClosed) _stateCtl.add(_buildSnapshot());
  }

  // ---------- شروع آزمون ----------
  Future<void> startExam(ExamDto exam) async {
    _examId = exam.id;
    _state = EngineState.idle;
    _paper = null;
    _emit();

    // ۱) همگام‌سازی ساعت با سرور + تشخیص دستکاری ساعت دستگاه
    try {
      await clock.sync();
      if (clock.lastDrift.inSeconds.abs() > 90) {
        // ناهنجاری ساعت — پیش از ثبت هر رویدادی گزارش می‌شود
        await _record(EventType.clockAnomaly, payload: '{"driftSeconds":${clock.lastDrift.inSeconds}}');
        onNotice?.call('اختلاف ساعت دستگاه با سرور ${clock.lastDrift.inSeconds.abs()} ثانیه است — گزارش شد.');
      }
    } catch (_) {
      onNotice?.call('همگام‌سازی ساعت ناموفق بود؛ زمان پایان از آخرین داده سرور استفاده می‌کند.');
    }

    // ۲) ورود به نشست — اگر مهلت تمام شده باشد سرور قفل می‌کند
    final join = await api.joinSession(exam.id);
    _sessionId = join.sessionId;
    _endAt = join.endAtUtc;
    _state = EngineState.active;
    await _record(EventType.sessionJoined);
    _emit();

    // ۳) دریافت برگه — پس از آن حتی در قطع اینترنت قابل مشاهده است
    try {
      _paper = await api.paper(exam.id);
      _endAt = _paper!.endAtUtc;
      await _record(EventType.paperReceived);
    } catch (e) {
      onNotice?.call('دریافت برگه ناموفق بود؛ پس از اتصال مجدد تلاش می‌شود.');
    }
    _emit();

    // ۴) شروع تایمر، ضربان، همگام‌سازی و پایش اتصال
    _startTimers();
    _listenConnection();
    await _flush();
  }

  void _startTimers() {
    _tickTimer?.cancel();
    _tickTimer = Timer.periodic(const Duration(seconds: 1), (_) {
      if (_endAt != null && _state == EngineState.active) {
        final remaining = clock.remainingSeconds(_endAt!);
        _emit();
        if (remaining <= 0) {
          // پایان مهلت — آزمون قفل می‌شود (زمان پایان روی سرور قفل است)
          _state = EngineState.locked;
          _record(EventType.syncCompleted, payload: '{"note":"timerExpired"}');
          _emit();
          _stopTimers();
        }
      }
    });

    _heartbeatTimer?.cancel();
    _heartbeatTimer = Timer.periodic(const Duration(seconds: 10), (_) async {
      if (_sessionId != null && _state == EngineState.active && !_offline) {
        await api.heartbeat(_sessionId!, 'online');
      }
    });

    _syncTimer?.cancel();
    // صف آفلاین به‌صورت دوره‌ای هم تلاش می‌شود
    _syncTimer = Timer.periodic(const Duration(seconds: 25), (_) async {
      if (!_offline && _state == EngineState.active) await _flush();
    });
  }

  void _stopTimers() {
    _tickTimer?.cancel();
    _heartbeatTimer?.cancel();
    _syncTimer?.cancel();
    _connSub?.cancel();
  }

  void _listenConnection() {
    _connSub?.cancel();
    _connSub = connectivity.onConnectionChange.listen((online) async {
      _offline = !online;
      if (!online) {
        await _record(EventType.internetLost);
        onNotice?.call('اینترنت قطع شد — برگه و پاسخ‌ها محلی باقی می‌مانند.');
      } else {
        await _record(EventType.internetRestored);
        await _record(EventType.reconnected);
        onNotice?.call('اینترنت وصل شد — همگام‌سازی رویدادهای آفلاین…');
        await _flush();
      }
      _emit();
    });
  }

  // ---------- ثبت رویداد: همیشه اول در SQLite، سپس تلاش ارسال ----------
  Future<void> _record(int type, {String? payload}) async {
    if (_examId == null) return;
    final ev = StoredEvent(
      eventId: _uuid.v4(),
      sessionId: _sessionId ?? '',
      examId: _examId!,
      type: type,
      clientTimeUtc: clock.now(),
      payload: payload,
      synced: 0,
    );
    await store.add(ev);
    await _flush();
  }

  /// ثبت تصویر مجاز در حالت آفلاین — تصویر در گالری ذخیره و رویداد ثبت می‌شود
  Future<void> recordOfflineImage(String fileName) =>
      _record(EventType.offlineImageCaptured, payload: '{"file":"$fileName"}');

  Future<void> recordScreenShareStarted() => _record(EventType.screenShareStarted);
  Future<void> recordScreenShareStopped() => _record(EventType.screenShareStopped);

  // چرخه حیات برنامه — خروج/بازگشت از آزمون ثبت می‌شود
  Future<void> onAppPause() async {
    if (_state == EngineState.active) await _record(EventType.appExit);
  }

  Future<void> onAppResume() async {
    if (_state == EngineState.active) {
      await _record(EventType.appReturn);
      if (!_offline) await _flush();
    }
  }

  // ---------- همگام‌سازی صف آفلاین ----------
  Future<void> _flush() async {
    if (_sessionId == null || _offline) return;
    try {
      final pending = await store.pending();
      for (var i = 0; i < pending.length; i += 200) {
        final chunk = pending.sublist(i, min(i + 200, pending.length));
        await api.sendEvents(_sessionId!, chunk.map((e) => e.toApiJson()).toList());
        await store.markSynced(chunk.map((e) => e.eventId).toList());
      }
    } catch (_) {
      // خطای شبکه — رویدادها در صف می‌مانند و بعداً تلاش می‌شوند
    }
  }

  // ---------- پایان آزمون ----------
  Future<void> finish() async {
    if (_sessionId == null || _state != EngineState.active) return;
    try {
      await api.finishSession(_sessionId!);
    } catch (_) {/* حتی در قطع اینترنت رویداد SessionFinished محلی ثبت می‌شود */}
    await _record(EventType.screenShareStopped, payload: '{"silent":true}');
    _state = EngineState.ended;
    _stopTimers();
    _emit();
  }

  Future<void> dispose() async {
    _stopTimers();
    await _stateCtl.close();
  }
}
