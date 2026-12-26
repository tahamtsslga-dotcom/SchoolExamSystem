import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/network/api_client.dart';
import '../../core/network/app_config.dart';
import '../../core/network/server_clock.dart';
import '../../core/network/server_address.dart';
import '../../core/services/signalr_service.dart';
import '../home/home_screen.dart';
import '../../core/providers.dart';

// ===== ورود دانش‌آموز =====
// v1.3.0: ثبت‌نام خودکار حذف شد — حساب را معلم می‌سازد و اطلاعات ورود را می‌دهد.
// فیلد آدرس از صفحهٔ ورود حذف شد؛ دامنهٔ مدرسه یک‌بار در «⚙ مدرسه» تنظیم می‌شود.
class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key});

  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
  final _userCtl = TextEditingController();
  final _passCtl = TextEditingController();
  bool _busy = false;
  String _error = '';
  String _schoolHost = ''; // آدرس کامل نرمال‌شده (https://…)

  @override
  void initState() {
    super.initState();
    _loadSchool();
  }

  Future<void> _loadSchool() async {
    final saved = await ref.read(tokenStoreProvider).serverUrl();
    if (saved != null && saved.isNotEmpty && mounted) {
      setState(() => _schoolHost = saved);
      return;
    }
    if (kDefaultSchoolHost.isNotEmpty && mounted) {
      setState(() => _schoolHost = normalizeServerAddress(kDefaultSchoolHost));
      return;
    }
    // بار اول — یک‌بار دامنهٔ مدرسه را می‌پرسد
    if (mounted) await _showSchoolSetup();
  }

  Future<void> _showSchoolSetup() async {
    final ctl = TextEditingController(text: _schoolHost);
    final host = await showDialog<String>(
      context: context,
      barrierDismissible: _schoolHost.isNotEmpty,
      builder: (ctx) => AlertDialog(
        title: const Text('دامنهٔ مدرسه'),
        content: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            const Text('مثال: exam.myschool.ir — از معلم بپرسید. بدون http و بدون پورت.'),
            const SizedBox(height: 12),
            TextField(
              controller: ctl,
              keyboardType: TextInputType.url,
              decoration: const InputDecoration(hintText: 'exam.myschool.ir'),
            ),
          ],
        ),
        actions: [
          if (_schoolHost.isNotEmpty)
            TextButton(onPressed: () => Navigator.pop(ctx), child: const Text('انصراف')),
          FilledButton(
            onPressed: () => Navigator.pop(ctx, ctl.text.trim()),
            child: const Text('ذخیره'),
          ),
        ],
      ),
    );
    if (host != null && host.trim().isNotEmpty && mounted) {
      final normalized = normalizeServerAddress(host);
      await ref.read(tokenStoreProvider).saveServerUrl(normalized);
      setState(() => _schoolHost = normalized);
    }
  }

  Future<void> _submit() async {
    if (_schoolHost.isEmpty) {
      setState(() => _error = 'اول دامنهٔ مدرسه را وارد کنید (دکمهٔ «⚙ مدرسه»).');
      await _showSchoolSetup();
      if (_schoolHost.isEmpty && mounted) return;
      setState(() => _error = '');
    }
    setState(() {
      _busy = true;
      _error = '';
    });
    try {
      final tokens = ref.read(tokenStoreProvider);
      final api = ApiClient.create(_schoolHost);

      final user = await api.login(_userCtl.text.trim(), _passCtl.text);

      await tokens.save(token: api.token!, serverUrl: _schoolHost, fullName: user.fullName, username: user.username);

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
      // اتصال زنده در پس‌زمینه — ورود سریع است
      services.connectLive();

      if (mounted) {
        Navigator.of(context, rootNavigator: true).pushReplacement(
          MaterialPageRoute(builder: (_) => const HomeScreen()),
        );
      }
    } on ApiException catch (e) {
      setState(() => _error = e.message);
    } catch (_) {
      setState(() => _error = 'اتصال به سرور برقرار نشد. دامنهٔ مدرسه و اینترنت گوشی را بررسی کنید.');
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Scaffold(
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 420),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  const SizedBox(height: 16),
                  Icon(Icons.school, size: 64, color: theme.colorScheme.primary),
                  const SizedBox(height: 12),
                  Text(
                    'آزمون مدرسه',
                    textAlign: TextAlign.center,
                    style: theme.textTheme.headlineMedium?.copyWith(fontWeight: FontWeight.bold),
                  ),
                  Text(
                    'ورود دانش‌آموز',
                    textAlign: TextAlign.center,
                    style: theme.textTheme.bodyLarge?.copyWith(color: theme.colorScheme.onSurfaceVariant),
                  ),
                  const SizedBox(height: 8),
                  Text(
                    'حساب شما را معلم می‌سازد — اگر حساب ندارید از معلم بخواهید.',
                    textAlign: TextAlign.center,
                    style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.onSurfaceVariant),
                  ),
                  const SizedBox(height: 24),
                  TextField(
                    controller: _userCtl,
                    keyboardType: TextInputType.text,
                    decoration: const InputDecoration(hintText: 'نام کاربری', prefixIcon: Icon(Icons.account_circle_outlined)),
                  ),
                  const SizedBox(height: 10),
                  TextField(
                    controller: _passCtl,
                    obscureText: true,
                    decoration: const InputDecoration(hintText: 'رمز عبور', prefixIcon: Icon(Icons.lock_outline)),
                  ),
                  if (_error.isNotEmpty) ...[
                    const SizedBox(height: 12),
                    Text(_error, style: TextStyle(color: theme.colorScheme.error), textAlign: TextAlign.center),
                  ],
                  const SizedBox(height: 20),
                  FilledButton(
                    onPressed: _busy ? null : _submit,
                    child: _busy
                        ? const SizedBox(height: 22, width: 22, child: CircularProgressIndicator(strokeWidth: 2))
                        : const Text('ورود'),
                  ),
                  TextButton(
                    onPressed: _busy ? null : _showSchoolSetup,
                    child: Text(
                      _schoolHost.isEmpty ? '⚙ مدرسه — تنظیم دامنه' : '⚙ مدرسه: $_schoolHost',
                      style: theme.textTheme.bodySmall,
                    ),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
