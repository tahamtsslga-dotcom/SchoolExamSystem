// نرمال‌سازی آدرس سرور — خطاهای رایج تایپ کاربر را می‌پوشاند
// «192.168.1.10» → «http://192.168.1.10:5000» | حذف اسلش انتهایی
String normalizeServerAddress(String raw) {
  var s = raw.trim();
  if (s.isEmpty) return s;
  s = s.replaceAll(RegExp(r'\s+'), '');
  final lower = s.toLowerCase();
  if (!lower.startsWith('http://') && !lower.startsWith('https://')) s = 'http://$s';
  while (s.endsWith('/')) {
    s = s.substring(0, s.length - 1);
  }
  // پورت صریح؟ بعد از host باید :port بیاید (بدون احتساب مسیر)
  final authority = s.startsWith('http://') ? s.substring(7) : s.substring(8);
  final slash = authority.indexOf('/');
  final hostPart = slash == -1 ? authority : authority.substring(0, slash);
  final colon = hostPart.indexOf(':');
  final hasPort = colon > 0 && colon < hostPart.length - 1;
  if (!hasPort) s = '$s:5000';
  return s;
}
