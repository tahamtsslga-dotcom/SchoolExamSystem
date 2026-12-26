// نرمال‌سازی آدرس سرور — خطاهای رایج تایپ کاربر را می‌پوشاند
// v1.3.0: پیش‌فرض https است (تونل ابری)؛ http محلی فقط با نوشتن صریح
// «exam.myschool.ir» → «https://exam.myschool.ir» | «http://192.168.1.10» → «http://192.168.1.10:5000»
String normalizeServerAddress(String raw) {
  var s = raw.trim();
  if (s.isEmpty) return s;
  s = s.replaceAll(RegExp(r'\s+'), '');
  final hadScheme = s.toLowerCase().startsWith('http://') || s.toLowerCase().startsWith('https://');
  if (!hadScheme) s = 'https://$s';
  while (s.endsWith('/')) {
    s = s.substring(0, s.length - 1);
  }
  // پورت صریح؟ بعد از host باید :port بیاید (بدون احتساب مسیر)
  final isHttps = s.toLowerCase().startsWith('https://');
  final authority = isHttps ? s.substring(8) : s.substring(7);
  final slash = authority.indexOf('/');
  final hostPart = slash == -1 ? authority : authority.substring(0, slash);
  final colon = hostPart.indexOf(':');
  final hasPort = colon > 0 && colon < hostPart.length - 1;
  // فقط http بدون پورت، پورت ۵۰۰۰ می‌گیرد (حالت محلی قدیمی)
  if (!hasPort && !isHttps) s = '$s:5000';
  return s;
}
