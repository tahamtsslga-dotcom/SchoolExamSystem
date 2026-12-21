import 'package:sqflite/sqflite.dart';
import 'package:path/path.dart' as p;

// ===== صف آفلاین رویدادها =====
// هر رویداد شناسه یکتا دارد و تا تأیید سرور در SQLite می‌ماند؛
// همگام‌سازی چندباره امن است (سرور با EventId تکراری‌ها را رد می‌کند) و
// با قطع اینترنت یا خروج از برنامه هیچ رویدادی از بین نمی‌رود.
class StoredEvent {
  final String eventId;
  final String sessionId;
  final String examId;
  final int type;
  final DateTime clientTimeUtc;
  final String? payload;
  final int synced; // 0 = در انتظار ارسال

  StoredEvent({
    required this.eventId,
    required this.sessionId,
    required this.examId,
    required this.type,
    required this.clientTimeUtc,
    this.payload,
    required this.synced,
  });

  Map<String, dynamic> toApiJson() => {
        'eventId': eventId,
        'type': type,
        'clientTimeUtc': clientTimeUtc.toIso8601String(),
        if (payload != null) 'payload': payload,
      };
}

class EventStore {
  Database? _db;
  // نام فایل قابل تنظیم — برای تست‌های ایزوله
  final String dbName;
  EventStore({this.dbName = 'events.db'});

  Future<Database> _open() async {
    if (_db != null) return _db!;
    final dir = await getDatabasesPath();
    _db = await openDatabase(
      p.join(dir, dbName),
      version: 1,
      onCreate: (db, v) async {
        await db.execute('''
          CREATE TABLE events (
            eventId TEXT PRIMARY KEY,
            sessionId TEXT NOT NULL,
            examId TEXT NOT NULL,
            type INTEGER NOT NULL,
            clientTimeUtc TEXT NOT NULL,
            payload TEXT,
            synced INTEGER NOT NULL DEFAULT 0
          )
        ''');
      },
    );
    return _db!;
  }

  Future<void> add(StoredEvent e) async {
    final db = await _open();
    // درج با PRIMARY KEY — در صورت تکرار بدون خطا رد می‌شود
    await db.insert('events', {
      'eventId': e.eventId,
      'sessionId': e.sessionId,
      'examId': e.examId,
      'type': e.type,
      'clientTimeUtc': e.clientTimeUtc.toIso8601String(),
      'payload': e.payload,
      'synced': e.synced,
    }, conflictAlgorithm: ConflictAlgorithm.ignore);
  }

  Future<List<StoredEvent>> pending() async {
    final db = await _open();
    final rows = await db.query('events', where: 'synced = 0', orderBy: 'clientTimeUtc');
    return rows.map(_fromRow).toList();
  }

  Future<List<StoredEvent>> allForExam(String examId) async {
    final db = await _open();
    final rows = await db.query('events', where: 'examId = ?', whereArgs: [examId], orderBy: 'clientTimeUtc');
    return rows.map(_fromRow).toList();
  }

  Future<void> markSynced(List<String> eventIds) async {
    if (eventIds.isEmpty) return;
    final db = await _open();
    await db.update('events', {'synced': 1},
        where: 'eventId IN (${List.filled(eventIds.length, '?').join(',')})', whereArgs: eventIds);
  }

  Future<int> pendingCount() async {
    final db = await _open();
    final r = await db.rawQuery('SELECT COUNT(*) c FROM events WHERE synced = 0');
    return (r.first['c'] as num).toInt();
  }

  StoredEvent _fromRow(Map<String, Object?> r) => StoredEvent(
        eventId: r['eventId'] as String,
        sessionId: r['sessionId'] as String,
        examId: r['examId'] as String,
        type: (r['type'] as num).toInt(),
        clientTimeUtc: DateTime.parse(r['clientTimeUtc'] as String).toUtc(),
        payload: r['payload'] as String?,
        synced: (r['synced'] as num).toInt(),
      );
}
