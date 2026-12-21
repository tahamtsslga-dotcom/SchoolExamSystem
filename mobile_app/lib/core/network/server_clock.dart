// ===== ساعت سرور =====
// تایمر آزمون از روی ساعت سرور محاسبه می‌شود؛ اختلاف ساعت دستگاه ثبت و گزارش می‌شود
// و دور زدن تایمر با تغییر ساعت گوشی ممکن نیست (زمان پایان روی سرور قفل است).
class ServerClock {
  final Future<({DateTime serverTimeUtc})> Function() _fetchTime;

  /// offset = زمان سرور − زمان دستگاه (برای جبران هنگام محاسبه باقی‌مانده)
  Duration offset = Duration.zero;

  /// اختلاف مطلق آخرین همگام‌سازی — در صورت بزرگ بودن به سرور گزارش می‌شود
  Duration lastDrift = Duration.zero;
  DateTime lastSyncAt = DateTime.fromMillisecondsSinceEpoch(0);

  ServerClock(this._fetchTime);

  /// دستگاه حالا + جبران اختلاف سرور
  DateTime now() => DateTime.now().toUtc().add(offset);

  Future<void> sync() async {
    final server = await _fetchTime();
    final before = DateTime.now().toUtc();
    // نیم‌Latency: زمان دریافت پاسخ نزدیک‌تر به زمان ارسال درخواست است
    lastDrift = server.serverTimeUtc.difference(before);
    offset = lastDrift;
    lastSyncAt = DateTime.now();
  }

  int remainingSeconds(DateTime endAtUtc) =>
      endAtUtc.difference(now()).inSeconds.clamp(0, 1 << 31);
}
