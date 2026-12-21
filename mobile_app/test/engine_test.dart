import 'package:flutter_test/flutter_test.dart';
import 'package:sqflite_common_ffi/sqflite_ffi.dart';
import 'package:school_exam/core/engine/connectivity_watcher.dart';
import 'package:school_exam/core/engine/exam_session_engine.dart';
import 'package:school_exam/core/network/api_client.dart';
import 'package:school_exam/core/network/models.dart';
import 'package:school_exam/core/network/server_clock.dart';
import 'package:school_exam/core/storage/event_store.dart';

// ===== تست واقعی موتور آزمون کلاینت =====
// ساعت فیک + API فیک + EventStore واقعی (SQLite درون‌حافظه‌ای FFI)

class FakeExamApi implements ExamApi {
  bool failEvents = false;
  int eventsSent = 0;
  final List<List<Map<String, dynamic>>> receivedBatches = [];

  @override
  Future<JoinExamResponse> joinSession(String examId) => Future.value(JoinExamResponse(
        sessionId: 's1',
        endAtUtc: DateTime.now().toUtc().add(const Duration(minutes: 30)),
        serverTimeUtc: DateTime.now().toUtc(),
        durationRemainingSeconds: 1800,
      ));

  @override
  Future<ExamPaperDto> paper(String examId) => Future.value(ExamPaperDto(
        examId: examId,
        title: 'آزمون تستی',
        endAtUtc: DateTime.now().toUtc().add(const Duration(minutes: 30)),
        serverTimeUtc: DateTime.now().toUtc(),
        questions: [
          PaperQuestion(order: 1, text: 'سوال اول', imageFileId: 'img-1', score: 2),
        ],
      ));

  @override
  Future<void> sendEvents(String sessionId, List<Map<String, dynamic>> events) async {
    if (failEvents) throw Exception('network down');
    eventsSent += events.length;
    receivedBatches.add(events);
  }

  @override
  Future<void> finishSession(String sessionId) async {}

  @override
  Future<void> heartbeat(String sessionId, String status) async {}

  @override
  Future<List<int>> downloadFile(String fileId) => Future.value([1, 2, 3]);
}

// ساعت سرور فیک — همیشه با سرور همگام فرض می‌شود
class FixedClock extends ServerClock {
  FixedClock() : super(() async => (serverTimeUtc: DateTime.now().toUtc()));
}

void main() {
  setUpAll(() {
    // SQLite واقعی برای تست‌های واحد (FFI)
    sqfliteFfiInit();
    databaseFactory = databaseFactoryFfi;
  });

  group('ServerClock', () {
    test('جبران اختلاف ساعت دستگاه با سرور', () async {
      final deviceNow = DateTime.now().toUtc();
      // ساعت سرور ۷ دقیقه جلوتر — یعنی دستگاه عقب است
      final fakeServerTime = deviceNow.add(const Duration(minutes: 7));
      final clock = ServerClock(() async => (serverTimeUtc: fakeServerTime));
      await clock.sync();
      expect(clock.offset.inMinutes, greaterThanOrEqualTo(6));
      final diff = clock.now().difference(fakeServerTime).inSeconds.abs();
      expect(diff, lessThan(5), reason: 'now() باید نزدیک زمان سرور باشد');
    });

    test('remainingSeconds پس از پایان مهلت صفر است', () {
      final clock = ServerClock(() async => (serverTimeUtc: DateTime.now().toUtc()));
      final endAt = DateTime.now().toUtc().subtract(const Duration(minutes: 1));
      expect(clock.remainingSeconds(endAt), 0);
    });

    test('remainingSeconds برای آزمون فعال مثبت است', () {
      final clock = ServerClock(() async => (serverTimeUtc: DateTime.now().toUtc()));
      final endAt = DateTime.now().toUtc().add(const Duration(minutes: 5));
      expect(clock.remainingSeconds(endAt), greaterThan(280));
    });
  });

  group('صف رویدادها — EventStore واقعی', () {
    test('رویداد تکراری با شناسه یکسان درج نمی‌شود', () async {
      final store = EventStore(dbName: 't1.db');
      final ev = StoredEvent(
        eventId: 'evt-1',
        sessionId: 's1',
        examId: 'e1',
        type: EventType.internetLost,
        clientTimeUtc: DateTime.now().toUtc(),
        synced: 0,
      );
      await store.add(ev);
      await store.add(ev); // همگام‌سازی مجدد
      expect(await store.pending(), hasLength(1));
    });

    test('پس از markSynced از صف حذف می‌شود', () async {
      final store = EventStore(dbName: 't2.db');
      await store.add(StoredEvent(
        eventId: 'evt-2', sessionId: 's1', examId: 'e1',
        type: EventType.appExit, clientTimeUtc: DateTime.now().toUtc(), synced: 0,
      ));
      await store.markSynced(['evt-2']);
      expect(await store.pending(), isEmpty);
      expect(await store.pendingCount(), 0);
    });

    test('چند رویداد با ترتیب زمانی برمی‌گردند', () async {
      final store = EventStore(dbName: 't3.db');
      final base = DateTime.now().toUtc();
      await store.add(StoredEvent(eventId: 'a', sessionId: 's1', examId: 'e1', type: 1, clientTimeUtc: base.add(const Duration(seconds: 3)), synced: 0));
      await store.add(StoredEvent(eventId: 'b', sessionId: 's1', examId: 'e1', type: 2, clientTimeUtc: base, synced: 0));
      final pending = await store.pending();
      expect(pending.map((e) => e.eventId).toList(), ['b', 'a']);
      expect(await store.allForExam('e1'), hasLength(2));
    });
  });

  group('ExamSessionEngine — چرخه کامل با API فیک', () {
    test('شروع آزمون: ورود، دریافت برگه و ارسال رویدادها', () async {
      final api = FakeExamApi();
      final store = EventStore(dbName: 'e1.db');
      final engine = ExamSessionEngine(
        api: api,
        store: store,
        clock: FixedClock(),
        connectivity: ConnectivityWatcher(),
      );

      await engine.startExam(ExamDto.fromJson({
        'id': 'e1', 'title': 'آزمون', 'status': 'Active',
        'durationMinutes': 30, 'questionCount': 1, 'className': 'دهم',
      }));

      expect(engine.state, EngineState.active);
      expect(engine.paper, isNotNull);
      expect(engine.paper!.questions.first.text, 'سوال اول');
      // رویدادهای SessionJoined + PaperReceived ارسال شده‌اند
      expect(api.eventsSent, greaterThanOrEqualTo(2));
      await engine.dispose();
    });

    test('شکست ارسال → رویدادها در صف می‌مانند → بعد از رفع خطا همگام می‌شوند', () async {
      final api = FakeExamApi();
      final store = EventStore(dbName: 'e2.db');
      final engine = ExamSessionEngine(
        api: api, store: store, clock: FixedClock(), connectivity: ConnectivityWatcher(),
      );
      await engine.startExam(ExamDto.fromJson({
        'id': 'e1', 'title': 't', 'status': 'Active', 'durationMinutes': 30, 'questionCount': 1, 'className': '',
      }));

      api.failEvents = true;
      await engine.recordScreenShareStarted();
      expect(await store.pendingCount(), greaterThan(0), reason: 'رویداد نباید گم شود');

      api.failEvents = false;
      // flush خصوصی است — رویداد جدیدی ثبت می‌کنیم تا flush دوباره اجرا شود
      await engine.recordOfflineImage('q1');
      expect(await store.pendingCount(), 0, reason: 'همه رویدادها پس از رفع خطا همگام شده‌اند');
      expect(api.eventsSent, greaterThan(0));
      await engine.dispose();
    });

    test('finish وضعیت را به ended می‌برد', () async {
      final api = FakeExamApi();
      final store = EventStore(dbName: 'e2.db');
      final engine = ExamSessionEngine(
        api: api, store: store, clock: FixedClock(), connectivity: ConnectivityWatcher(),
      );
      await engine.startExam(ExamDto.fromJson({
        'id': 'e1', 'title': 't', 'status': 'Active', 'durationMinutes': 30, 'questionCount': 1, 'className': '',
      }));
      await engine.finish();
      expect(engine.state, EngineState.ended);
      await engine.dispose();
    });
  });

  group('مدل‌ها', () {
    test('پارس ExamPaperDto با فیلدهای null', () {
      final paper = ExamPaperDto.fromJson({
        'examId': 'e1',
        'title': 'آزمون',
        'endAtUtc': '2026-01-01T10:00:00Z',
        'serverTimeUtc': '2026-01-01T09:00:00Z',
        'questions': [
          {'order': 1, 'score': 5, 'text': null, 'imageFileId': 'f1', 'pdfFileId': null}
        ],
      });
      expect(paper.questions.first.imageFileId, 'f1');
      expect(paper.questions.first.pdfFileId, isNull);
      expect(paper.questions.first.score, 5);
    });

    test('پارس تاریخ ISO و وضعیت', () {
      final e = ExamDto.fromJson({
        'id': 'e1', 'title': 't', 'status': 'Active', 'durationMinutes': 30,
        'questionCount': 1, 'className': 'c', 'endAtUtc': '2026-01-01T12:00:00Z',
      });
      expect(e.isActive, true);
      expect(e.endAtUtc!.isUtc, true);
      expect(e.isUpcoming, false);
    });
  });
}
