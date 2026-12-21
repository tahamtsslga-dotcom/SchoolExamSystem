import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'app.dart';
import 'core/theme/app_theme.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  runApp(const ProviderScope(child: SchoolExamApp()));
}

class SchoolExamApp extends StatelessWidget {
  const SchoolExamApp({super.key});

  @override
  Widget build(BuildContext context) {
    // اپ برای دانش‌آموز فارسی است — RTL کامل
    return MaterialApp(
      title: 'آزمون مدرسه',
      debugShowCheckedModeBanner: false,
      theme: AppTheme.light(),
      darkTheme: AppTheme.dark(),
      themeMode: ThemeMode.system,
      locale: const Locale('fa'),
      builder: (context, child) => Directionality(textDirection: TextDirection.rtl, child: child!),
      home: const AuthGate(),
    );
  }
}
