import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'network/api_client.dart';
import 'network/server_clock.dart';
import 'storage/event_store.dart';
import 'storage/token_store.dart';
import 'engine/connectivity_watcher.dart';
import 'engine/exam_session_engine.dart';
import 'services/signalr_service.dart';
import 'services/screen_share_service.dart';

// ===== سرویس‌های نشست فعال =====
// پس از ورود موفق ساخته و در Riverpod در دسترس گذاشته می‌شود
class AppServices {
  final ApiClient api;
  final ServerClock clock;
  final SignalrService signalr;
  final ScreenShareService screenShare;
  final EventStore events;
  final ConnectivityWatcher connectivity;
  final TokenStore tokens;

  AppServices({
    required this.api,
    required this.clock,
    required this.signalr,
    required this.screenShare,
    required this.events,
    required this.connectivity,
    required this.tokens,
  });

  ExamSessionEngine newEngine() => ExamSessionEngine(
        api: DioExamApi(api),
        store: events,
        clock: clock,
        connectivity: connectivity,
      );

  Future<void> connectLive() async {
    if (api.token != null) {
      try {
        await signalr.connect(api.baseUrl, api.token!);
      } catch (_) {
        // اپ بدون SignalR هم با REST کار می‌کند — نظارت زنده/اعلان لحظه‌ای محدود می‌شود
      }
    }
  }
}

final tokenStoreProvider = Provider<TokenStore>((ref) => TokenStore());
final eventStoreProvider = Provider<EventStore>((ref) => EventStore());

final connectivityProvider = Provider<ConnectivityWatcher>((ref) {
  final w = ConnectivityWatcher();
  w.start();
  ref.onDispose(w.dispose);
  return w;
});

final screenShareProvider = Provider<ScreenShareService>((ref) {
  final s = ScreenShareService();
  s.init();
  ref.onDispose(() {
    s.stop();
  });
  return s;
});

final servicesProvider = StateProvider<AppServices?>((ref) => null);
final engineProvider = StateProvider<ExamSessionEngine?>((ref) => null);
