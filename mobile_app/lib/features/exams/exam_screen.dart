import 'dart:async';
import 'dart:io';
import 'dart:typed_data';
import 'package:flutter/material.dart';
import 'package:path_provider/path_provider.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:photo_view/photo_view.dart';
import 'package:flutter_pdfview/flutter_pdfview.dart';
import '../../core/engine/exam_session_engine.dart';
import '../../core/network/api_client.dart';
import '../../core/network/models.dart';
import '../../core/providers.dart';
import '../../core/services/screen_share_service.dart';

// ===== صفحه آزمون =====
// برگه (تصویر/PDF)، تایمر سرورمحور، وضعیت اتصال، اشتراک صفحه با رضایت صریح، ذخیره عکس سوال
class ExamScreen extends ConsumerStatefulWidget {
  final ExamDto exam;
  const ExamScreen({super.key, required this.exam});

  @override
  ConsumerState<ExamScreen> createState() => _ExamScreenState();
}

class _ExamScreenState extends ConsumerState<ExamScreen> with WidgetsBindingObserver {
  ExamSessionEngine? _engine;
  StreamSubscription<EngineSnapshot>? _snapSub;
  StreamSubscription<String>? _shareSub;
  StreamSubscription<FrameInfo>? _frameSub;
  DateTime _lastFrameSent = DateTime.fromMillisecondsSinceEpoch(0);
  bool _starting = false;
  String _notice = '';

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    final services = ref.read(servicesProvider)!;
    _engine = ref.read(engineProvider);
    _engine ??= services.newEngine();
    ref.read(engineProvider.notifier).state = _engine;

    _snapSub = _engine!.snapshotStream.listen((s) {
      if (mounted) setState(() {});
      if (s.state == EngineState.locked && _notice.isEmpty) {
        _notice = 'مهلت آزمون به پایان رسید.';
        if (mounted) setState(() {});
      }
    });

    _shareSub = services.screenShare.status.listen((s) async {
      if (s == 'started') {
        await _engine!.recordScreenShareStarted();
        _listenFrames();
        if (mounted) setState(() {});
      } else if (s == 'stopped') {
        await _engine!.recordScreenShareStopped();
        _frameSub?.cancel();
        if (mounted) setState(() {});
      } else if (s.startsWith('error')) {
        if (mounted) {
          ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(s)));
        }
      }
    });

    _start();
  }

  Future<void> _start() async {
    setState(() => _starting = true);
    try {
      await _engine!.startExam(widget.exam);
      final services = ref.read(servicesProvider)!;
      // اعلام به سرور برای گروه آزمون
      await services.signalr.studentHello(widget.exam.id);
    } on ApiException catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
        if (e.statusCode == 423) Navigator.of(context).pop();
      }
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
            const SnackBar(content: Text('ارتباط با سرور برقرار نشد؛ تلاش مجدد خودکار انجام می‌شود.')));
      }
    } finally {
      if (mounted) setState(() => _starting = false);
    }
  }

  // ارسال فریم‌های اشتراک صفحه — با فاصله حداقل ~۱٫۵ ثانیه و فقط وقتی متصل
  void _listenFrames() {
    _frameSub?.cancel();
    final services = ref.read(servicesProvider)!;
    _frameSub = services.screenShare.frames.listen((f) {
      final now = DateTime.now();
      if (now.difference(_lastFrameSent).inMilliseconds < 1500) return;
      _lastFrameSent = now;
      services.signalr.sendScreenFrame(widget.exam.id, f, DateTime.now().toUtc().toIso8601String());
    });
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.paused) _engine?.onAppPause();
    if (state == AppLifecycleState.resumed) _engine?.onAppResume();
  }

  Future<void> _toggleScreenShare() async {
    final services = ref.read(servicesProvider)!;
    if (services.screenShare.running) {
      await services.screenShare.stop();
      return;
    }
    // رضایت صریح و شفاف — توضیح کامل پیش از مجوز سیستم‌عامل
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('اشتراک صفحه'),
        content: const Text(
          'در طول آزمون، صفحه گوشی شما به‌صورت زنده برای معلم نمایش داده می‌شود تا ناظر آزمون باشد.\n\n'
          '• این کار فقط با مجوز رسمی سیستم‌عامل اندروید انجام می‌شود.\n'
          '• هر زمان می‌توانید با دکمه توقف، اشتراک را قطع کنید (توقف به سرور گزارش می‌شود).\n\n'
          'آیا موافق هستید؟',
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('خیر')),
          FilledButton(onPressed: () => Navigator.pop(ctx, true), child: const Text('موافقم و شروع می‌کنم')),
        ],
      ),
    );
    if (ok == true) {
      await services.screenShare.requestStart();
    }
  }

  Future<bool> _confirmExit() async {
    final s = _engine?.snapshot;
    if (s?.state != EngineState.active) return true;
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('خروج از آزمون'),
        content: const Text('آزمون شما در جریان است. خروج شما به سرور گزارش می‌شود. ادامه می‌دهید؟'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('بازگشت به آزمون')),
          FilledButton(onPressed: () => Navigator.pop(ctx, true), child: const Text('خروج')),
        ],
      ),
    );
    if (ok == true) await _engine?.finish();
    return ok == true;
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _snapSub?.cancel();
    _shareSub?.cancel();
    _frameSub?.cancel();
    _engine?.dispose();
    super.dispose();
  }

  String _format(int seconds) {
    final h = seconds ~/ 3600, m = (seconds % 3600) ~/ 60, s = seconds % 60;
    return '${h.toString().padLeft(2, '0')}:${m.toString().padLeft(2, '0')}:${s.toString().padLeft(2, '0')}';
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final s = _engine?.snapshot;
    final services = ref.read(servicesProvider)!;
    final sharing = services.screenShare.running;
    final locked = s?.state == EngineState.locked || s?.state == EngineState.ended;

    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) async {
        if (didPop) return;
        final exit = await _confirmExit();
        if (exit && context.mounted) Navigator.of(context).pop();
      },
      child: Scaffold(
        appBar: AppBar(
          title: Text(widget.exam.title, style: const TextStyle(fontSize: 16)),
          actions: [
            // تایمر سرورمحور
            Chip(
              avatar: Icon(Icons.timer_outlined,
                  size: 18, color: (s?.remainingSeconds ?? 0) < 120 ? theme.colorScheme.error : theme.colorScheme.primary),
              label: Text(_format(s?.remainingSeconds ?? 0),
                  style: TextStyle(fontWeight: FontWeight.bold, color: (s?.remainingSeconds ?? 0) < 120 ? theme.colorScheme.error : null)),
            ),
            const SizedBox(width: 8),
          ],
        ),
        body: _starting
            ? const Center(child: CircularProgressIndicator())
            : Column(
                children: [
                  // نوار وضعیت اتصال / آفلاین / همگام‌سازی
                  Container(
                    width: double.infinity,
                    padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
                    color: (s?.offline ?? false)
                        ? theme.colorScheme.errorContainer
                        : theme.colorScheme.primaryContainer,
                    child: Row(
                      children: [
                        Icon(
                          (s?.offline ?? false) ? Icons.cloud_off : Icons.cloud_done,
                          size: 18,
                          color: (s?.offline ?? false)
                              ? theme.colorScheme.onErrorContainer
                              : theme.colorScheme.onPrimaryContainer,
                        ),
                        const SizedBox(width: 8),
                        Expanded(
                          child: Text(
                            (s?.offline ?? false)
                                ? 'آفلاین — برگه و پاسخ‌ها محلی باقی می‌مانند و پس از وصل شدن همگام می‌شوند.'
                                : 'متصل به سرور مدرسه',
                            style: TextStyle(
                              fontSize: 12,
                              color: (s?.offline ?? false)
                                  ? theme.colorScheme.onErrorContainer
                                  : theme.colorScheme.onPrimaryContainer,
                            ),
                          ),
                        ),
                        Icon(sharing ? Icons.screen_share : Icons.screen_share_outlined, size: 18,
                            color: (s?.offline ?? false)
                                ? theme.colorScheme.onErrorContainer
                                : theme.colorScheme.onPrimaryContainer),
                      ],
                    ),
                  ),
                  if (_notice.isNotEmpty)
                    Padding(
                      padding: const EdgeInsets.all(10),
                      child: Text(_notice, style: TextStyle(color: theme.colorScheme.error, fontWeight: FontWeight.bold)),
                    ),

                  // برگه آزمون
                  Expanded(
                    child: _paperView(s?.paper),
                  ),

                  // کنترل اشتراک صفحه — شفاف با رضایت کاربر
                  SafeArea(
                    child: Padding(
                      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
                      child: locked
                          ? FilledButton.tonalIcon(
                              onPressed: () => Navigator.of(context).pop(),
                              icon: const Icon(Icons.check),
                              label: const Text('پایان — بازگشت'),
                            )
                          : OutlinedButton.icon(
                              onPressed: _toggleScreenShare,
                              icon: Icon(sharing ? Icons.stop_circle_outlined : Icons.start),
                              label: Text(sharing ? 'توقف اشتراک صفحه' : 'شروع اشتراک صفحه (با مجوز اندروید)'),
                            ),
                    ),
                  ),
                ],
              ),
      ),
    );
  }

  Widget _paperView(ExamPaperDto? paper) {
    final theme = Theme.of(context);
    if (paper == null) {
      return Center(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            const Icon(Icons.hourglass_empty, size: 48),
            const SizedBox(height: 12),
            const Text('برگه هنوز دریافت نشده است.'),
            TextButton(onPressed: _start, child: const Text('تلاش مجدد')),
          ],
        ),
      );
    }
    return PageView.builder(
      itemCount: paper.questions.length,
      itemBuilder: (context, i) {
        final q = paper.questions[i];
        return SingleChildScrollView(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text('سوال ${q.order} از ${paper.questions.length}',
                  style: theme.textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold)),
              const SizedBox(height: 10),
              if (q.text?.isNotEmpty == true) Text(q.text!, style: theme.textTheme.bodyLarge),
              if (q.imageFileId != null) ...[
                const SizedBox(height: 12),
                _QuestionImage(question: q),
              ],
              if (q.pdfFileId != null) ...[
                const SizedBox(height: 12),
                SizedBox(height: 480, child: _QuestionPdf(question: q)),
              ],
            ],
          ),
        );
      },
    );
  }
}

// تصویر سوال با بزرگ‌نمایی (PhotoView) + دکمه اختصاصی ذخیره عکس
class _QuestionImage extends ConsumerStatefulWidget {
  final PaperQuestion question;
  const _QuestionImage({required this.question});

  @override
  ConsumerState<_QuestionImage> createState() => _QuestionImageState();
}

class _QuestionImageState extends ConsumerState<_QuestionImage> {
  List<int>? _bytes;
  String? _error;
  bool _saving = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final bytes = await ref.read(servicesProvider)!.api.downloadFile(widget.question.imageFileId!);
      if (mounted) setState(() => _bytes = bytes);
    } catch (_) {
      if (mounted) setState(() => _error = 'دریافت تصویر ناموفق بود — پس از اتصال مجدد تلاش کنید.');
    }
  }

  Future<void> _save() async {
    if (_bytes == null) return;
    setState(() => _saving = true);
    final services = ref.read(servicesProvider)!;
    final ok = await services.screenShare.saveImageToGallery(
        _bytes!, 'exam_q${widget.question.order}_${DateTime.now().millisecondsSinceEpoch}.png');
    if (ok) {
      // ثبت رویداد ذخیره عکس — حتی در حالت آفلاین در صف ثبت می‌شود
      final engine = ref.read(engineProvider);
      await engine?.recordOfflineImage('q${widget.question.order}');
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('عکس در گالری ذخیره شد ✅')));
      }
    } else if (mounted) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('ذخیره ناموفق بود.')));
    }
    if (mounted) setState(() => _saving = false);
  }

  @override
  Widget build(BuildContext context) {
    if (_error != null) return Text(_error!);
    if (_bytes == null) return const Center(child: CircularProgressIndicator());
    return Column(
      children: [
        SizedBox(
          height: 420,
          child: ClipRRect(
            borderRadius: BorderRadius.circular(12),
            child: PhotoView(
              imageProvider: MemoryImage(Uint8List.fromList(_bytes!)),
              backgroundDecoration: const BoxDecoration(color: Colors.transparent),
              minScale: PhotoViewComputedScale.contained,
              maxScale: PhotoViewComputedScale.covered * 3,
            ),
          ),
        ),
        const SizedBox(height: 8),
        // دکمه اختصاصی ذخیره عکس سوال
        FilledButton.tonalIcon(
          onPressed: _saving ? null : _save,
          icon: const Icon(Icons.save_alt),
          label: const Text('ذخیره عکس سوال در گالری'),
        ),
      ],
    );
  }
}

// PDF سوال — کیفیت مناسب و قابل اسکرول
class _QuestionPdf extends ConsumerStatefulWidget {
  final PaperQuestion question;
  const _QuestionPdf({required this.question});

  @override
  ConsumerState<_QuestionPdf> createState() => _QuestionPdfState();
}

class _QuestionPdfState extends ConsumerState<_QuestionPdf> {
  String? _path;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final bytes = await ref.read(servicesProvider)!.api.downloadFile(widget.question.pdfFileId!);
      final dir = await getTemporaryDirectory();
      final file = File('${dir.path}/paper_${widget.question.order}.pdf');
      await file.writeAsBytes(bytes, flush: true);
      if (mounted) setState(() => _path = file.path);
    } catch (_) {
      if (mounted) setState(() => _error = 'دریافت PDF ناموفق بود — پس از اتصال مجدد تلاش کنید.');
    }
  }

  @override
  Widget build(BuildContext context) {
    if (_error != null) return Text(_error!);
    if (_path == null) return const Center(child: CircularProgressIndicator());
    return ClipRRect(
      borderRadius: BorderRadius.circular(12),
      child: PDFView(
        filePath: _path,
        enableSwipe: true,
        swipeHorizontal: false,
        autoSpacing: true,
        pageFling: false,
      ),
    );
  }
}
