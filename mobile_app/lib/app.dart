import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'core/network/api_client.dart';
import 'core/network/server_clock.dart';
import 'core/services/signalr_service.dart';
import 'core/providers.dart';
import 'features/auth/login_screen.dart';
import 'features/home/home_screen.dart';

// دروازه احراز هویت — اگر نشست ذخیره‌شده معتبر باشد مستقیم به خانه می‌رود
class AuthGate extends ConsumerStatefulWidget {
  const AuthGate({super.key});

  @override
  ConsumerState<AuthGate> createState() => _AuthGateState();
}

class _AuthGateState extends ConsumerState<AuthGate> {
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    _restoreSession();
  }

  Future<void> _restoreSession() async {
    final tokens = ref.read(tokenStoreProvider);
    final serverUrl = await tokens.serverUrl();
    final token = await tokens.token();
    if (serverUrl != null && token != null && mounted) {
      final api = ApiClient.create(serverUrl)..setToken(token);
      final services = AppServices(
        api: api,
        clock: ServerClock(() => api.time()),
        signalr: SignalrService(),
        screenShare: ref.read(screenShareProvider),
        events: ref.read(eventStoreProvider),
        connectivity: ref.read(connectivityProvider),
        tokens: tokens,
      );
      ref.read(servicesProvider.notifier).state = services;
      // بررسی اعتبار توکن — در صورت انقضا کاربر به صفحه ورود می‌رود
      try {
        await api.classes();
        unawaited(services.connectLive());
        ref.read(servicesProvider.notifier).state = services;
        setState(() => _loading = false);
        return;
      } on ApiException {
        await tokens.clear();
      }
    }
    if (mounted) setState(() => _loading = false);
  }

  @override
  Widget build(BuildContext context) {
    if (_loading) {
      return const Scaffold(body: Center(child: CircularProgressIndicator()));
    }
    final services = ref.watch(servicesProvider);
    return services == null ? const LoginScreen() : const HomeScreen();
  }
}

