import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/network/api_client.dart';
import '../auth/login_screen.dart';
import '../../core/network/models.dart';
import '../../core/providers.dart';
import '../exams/exam_screen.dart';

// ===== صفحه اصلی — کلاس‌ها / آزمون‌ها / تاریخچه =====
class HomeScreen extends ConsumerStatefulWidget {
  const HomeScreen({super.key});

  @override
  ConsumerState<HomeScreen> createState() => _HomeScreenState();
}

class _HomeScreenState extends ConsumerState<HomeScreen> {
  int _tab = 0;
  String _fullName = '';
  bool _live = false;
  StreamSubscription<dynamic>? _startedSub;
  StreamSubscription<dynamic>? _endedSub;

  @override
  void initState() {
    super.initState();
    _loadProfile();
    final services = ref.read(servicesProvider);
    _startedSub = services?.signalr.examStarted.listen((payload) {
      if (!mounted) return;
      setState(() => _live = services.signalr.isConnected);
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(
        content: Text('آزمون «${payload['title'] ?? ''}» شروع شد! از تب آزمون‌ها وارد شوید.'),
        backgroundColor: Theme.of(context).colorScheme.primary,
      ));
      _refreshExams();
    });
    services?.signalr.connected.listen((c) {
      if (mounted) setState(() => _live = c);
    });
    _endedSub = services?.signalr.examEnded.listen((examId) {
      final engine = ref.read(engineProvider);
      if (engine != null && engine.isActive) {
        engine.finish();
      }
      _refreshExams();
    });
    if (services != null && services.signalr.isConnected) {
      setState(() => _live = true);
    }
  }

  Future<void> _loadProfile() async {
    final name = await ref.read(tokenStoreProvider).fullName();
    if (mounted) setState(() => _fullName = name ?? '');
  }

  void _refreshExams() {
    if (mounted) setState(() {}); // بازسازی تب آزمون‌ها
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(_live ? Icons.wifi : Icons.wifi_off, size: 18,
                color: _live ? Colors.green : Theme.of(context).colorScheme.error),
            const SizedBox(width: 8),
            Text(_fullName.isEmpty ? 'آزمون مدرسه' : _fullName, style: const TextStyle(fontSize: 17)),
          ],
        ),
        actions: [
          IconButton(
            icon: const Icon(Icons.logout),
            tooltip: 'خروج از حساب',
            onPressed: () async {
              final services = ref.read(servicesProvider);
              await services?.signalr.disconnect();
              await services?.tokens.clear();
              ref.read(servicesProvider.notifier).state = null;
              ref.read(engineProvider.notifier).state = null;
              if (mounted) {
                Navigator.of(context, rootNavigator: true).pushAndRemoveUntil(
                  MaterialPageRoute(builder: (_) => const LoginScreen()),
                  (_) => false,
                );
              }
            },
          ),
        ],
      ),
      body: IndexedStack(
        index: _tab,
        children: const [_ClassesTab(), _ExamsTab(), _HistoryTab()],
      ),
      bottomNavigationBar: NavigationBar(
        selectedIndex: _tab,
        onDestinationSelected: (i) => setState(() => _tab = i),
        destinations: const [
          NavigationDestination(icon: Icon(Icons.groups_outlined), label: 'کلاس‌ها'),
          NavigationDestination(icon: Icon(Icons.quiz_outlined), label: 'آزمون‌ها'),
          NavigationDestination(icon: Icon(Icons.history), label: 'تاریخچه'),
        ],
      ),
    );
  }
}

// ---------- کلاس‌ها ----------
class _ClassesTab extends ConsumerStatefulWidget {
  const _ClassesTab();

  @override
  ConsumerState<_ClassesTab> createState() => _ClassesTabState();
}

class _ClassesTabState extends ConsumerState<_ClassesTab> {
  List<ClassDto> _classes = [];
  bool _loading = true;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final classes = await ref.read(servicesProvider)!.api.classes();
      if (mounted) setState(() { _classes = classes; _loading = false; _error = null; });
    } on ApiException catch (e) {
      if (mounted) setState(() { _loading = false; _error = e.message; });
    }
  }

  Future<void> _joinDialog() async {
    final codeCtl = TextEditingController();
    final passCtl = TextEditingController();
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('عضویت در کلاس'),
        content: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            TextField(controller: codeCtl, textCapitalization: TextCapitalization.characters,
                decoration: const InputDecoration(hintText: 'کد کلاس (۶ حرف) یا رمز ورود (۸ حرف)')),
            const SizedBox(height: 10),
            TextField(controller: passCtl, obscureText: true,
                decoration: const InputDecoration(hintText: 'رمز (در صورت وجود)')),
          ],
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('انصراف')),
          FilledButton(onPressed: () => Navigator.pop(ctx, true), child: const Text('عضویت')),
        ],
      ),
    );
    if (ok != true) return;
    try {
      await ref.read(servicesProvider)!.api.joinClass(codeCtl.text.trim(), passCtl.text);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('به کلاس اضافه شدید ✅')));
        _load();
      }
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  @override
  Widget build(BuildContext context) {
    if (_loading) return const Center(child: CircularProgressIndicator());
    return RefreshIndicator(
      onRefresh: _load,
      child: ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.only(top: 8, bottom: 24),
        children: [
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 16),
            child: FilledButton.icon(
              onPressed: _joinDialog,
              icon: const Icon(Icons.add_link),
              label: const Text('عضویت با کد کلاس'),
            ),
          ),
          if (_error != null)
            Padding(padding: const EdgeInsets.all(16), child: Text(_error!, textAlign: TextAlign.center)),
          ..._classes.map((c) => Card(
                child: ListTile(
                  leading: CircleAvatar(child: Text(c.name.isEmpty ? '?' : c.name.characters.first)),
                  title: Text(c.name),
                  subtitle: Text('کد: ${c.code} • ${c.studentCount} دانش‌آموز'),
                ),
              )),
          if (_classes.isEmpty)
            const Padding(
              padding: EdgeInsets.all(32),
              child: Center(child: Text('هنوز در کلاسی عضو نیستید.\nبا کد کلاس معلم عضو شوید.', textAlign: TextAlign.center)),
            ),
        ],
      ),
    );
  }
}

// ---------- آزمون‌ها ----------
class _ExamsTab extends ConsumerStatefulWidget {
  const _ExamsTab();

  @override
  ConsumerState<_ExamsTab> createState() => _ExamsTabState();
}

class _ExamsTabState extends ConsumerState<_ExamsTab> {
  List<ExamDto> _exams = [];
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final exams = await ref.read(servicesProvider)!.api.activeExams();
      if (mounted) setState(() { _exams = exams; _loading = false; });
    } catch (_) {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _enterExam(ExamDto exam) async {
    final services = ref.read(servicesProvider)!;
    final engine = services.newEngine();
    ref.read(engineProvider.notifier).state = engine;
    if (mounted) {
      await Navigator.of(context).push(MaterialPageRoute(builder: (_) => ExamScreen(exam: exam)));
      _load();
    }
  }

  @override
  Widget build(BuildContext context) {
    if (_loading) return const Center(child: CircularProgressIndicator());
    return RefreshIndicator(
      onRefresh: _load,
      child: ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.only(top: 8, bottom: 24),
        children: [
          ..._exams.map((e) => Card(
                child: ListTile(
                  leading: Icon(
                    e.isActive ? Icons.play_circle_fill : Icons.schedule,
                    color: e.isActive ? Colors.green : Theme.of(context).colorScheme.primary,
                    size: 36,
                  ),
                  title: Text(e.title, style: const TextStyle(fontWeight: FontWeight.w600)),
                  subtitle: Text('${e.className} • ${e.durationMinutes} دقیقه • ${e.questionCount} سوال'),
                  trailing: e.isActive
                      ? FilledButton(
                          onPressed: () => _enterExam(e),
                          child: const Text('ورود'),
                        )
                      : const Chip(label: Text('در انتظار شروع')),
                ),
              )),
          if (_exams.isEmpty)
            const Padding(
              padding: EdgeInsets.all(32),
              child: Center(child: Text('الان آزمون فعالی ندارید.\nوقتی معلم آزمون را شروع کند، اعلان می‌گیرید.', textAlign: TextAlign.center)),
            ),
        ],
      ),
    );
  }
}

// ---------- تاریخچه ----------
class _HistoryTab extends ConsumerStatefulWidget {
  const _HistoryTab();

  @override
  ConsumerState<_HistoryTab> createState() => _HistoryTabState();
}

class _HistoryTabState extends ConsumerState<_HistoryTab> {
  List<StudentHistoryItem> _items = [];
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final items = await ref.read(servicesProvider)!.api.myHistory();
      if (mounted) setState(() { _items = items; _loading = false; });
    } catch (_) {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    if (_loading) return const Center(child: CircularProgressIndicator());
    return RefreshIndicator(
      onRefresh: _load,
      child: ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.only(top: 8, bottom: 24),
        children: [
          ..._items.map((h) => Card(
                child: ListTile(
                  leading: Icon(
                    h.sessionStatus == 'Locked' ? Icons.lock_outline : Icons.check_circle_outline,
                    color: h.sessionStatus == 'Locked' ? Colors.grey : Colors.green,
                  ),
                  title: Text(h.title),
                  subtitle: Text(
                    '${h.status == "Ended" ? "پایان‌یافته" : h.status} • قطع اینترنت: ${h.internetLostCount} • خروج برنامه: ${h.appExitCount}',
                  ),
                ),
              )),
          if (_items.isEmpty)
            const Padding(
              padding: EdgeInsets.all(32),
              child: Center(child: Text('تاریخچه‌ای وجود ندارد.', textAlign: TextAlign.center)),
            ),
        ],
      ),
    );
  }
}
