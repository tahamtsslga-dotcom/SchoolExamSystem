import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/network/api_client.dart';
import '../../core/network/server_address.dart';
import '../../core/network/server_clock.dart';
import '../../core/services/signalr_service.dart';
import '../home/home_screen.dart';
import '../../core/providers.dart';

// ===== ورود / ثبت‌نام دانش‌آموز =====
class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key});

  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
  final _userCtl = TextEditingController();
  final _passCtl = TextEditingController();
  final _nameCtl = TextEditingController();
  final _serverCtl = TextEditingController(text: 'http://192.168.1.10:5000');
  bool _isRegister = false;
  bool _busy = false;
  String _error = '';

  @override
  void initState() {
    super.initState();
    _loadSavedServer();
  }

  Future<void> _loadSavedServer() async {
    final saved = await ref.read(tokenStoreProvider).serverUrl();
    if (saved != null && saved.isNotEmpty && mounted) {
      setState(() => _serverCtl.text = saved);
    }
  }

  Future<void> _submit() async {
    setState(() {
      _busy = true;
      _error = '';
    });
    try {
      // v1.1.2: نرمال‌سازی آدرس — افزودن خودکار http:// و پورت ۵۰۰۰
      final serverUrl = normalizeServerAddress(_serverCtl.text);
      if (serverUrl.isEmpty) {
        setState(() => _error = 'آدرس سرور را وارد کنید — مثال: http://192.168.1.10:5000');
        return;
      }

      final tokens = ref.read(tokenStoreProvider);
      final api = ApiClient.create(serverUrl);

      if (_isRegister) {
        await api.register(_nameCtl.text.trim(), _userCtl.text.trim(), _passCtl.text);
        // پس از ثبت‌نام، ورود خودکار
      }
      final user = await api.login(_userCtl.text.trim(), _passCtl.text);

      await tokens.save(token: api.token!, serverUrl: serverUrl, fullName: user.fullName, username: user.username);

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
      setState(() => _error = 'اتصال به سرور برقرار نشد. آدرس و اتصال Wi-Fi را بررسی کنید.');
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
                    _isRegister ? 'ساخت حساب دانش‌آموز' : 'ورود دانش‌آموز',
                    textAlign: TextAlign.center,
                    style: theme.textTheme.bodyLarge?.copyWith(color: theme.colorScheme.onSurfaceVariant),
                  ),
                  const SizedBox(height: 24),
                  if (_isRegister) ...[
                    TextField(
                      controller: _nameCtl,
                      decoration: const InputDecoration(hintText: 'نام و نام خانوادگی', prefixIcon: Icon(Icons.person_outline)),
                    ),
                    const SizedBox(height: 10),
                  ],
                  TextField(
                    controller: _serverCtl,
                    keyboardType: TextInputType.url,
                    decoration: const InputDecoration(hintText: 'آدرس سرور مدرسه', prefixIcon: Icon(Icons.lan_outlined)),
                  ),
                  const SizedBox(height: 10),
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
                        : Text(_isRegister ? 'ثبت‌نام' : 'ورود'),
                  ),
                  TextButton(
                    onPressed: _busy ? null : () => setState(() => _isRegister = !_isRegister),
                    child: Text(_isRegister ? 'حساب دارید؟ ورود' : 'حساب ندارید؟ ثبت‌نام'),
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
