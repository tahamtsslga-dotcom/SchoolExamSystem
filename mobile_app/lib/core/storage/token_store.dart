import 'dart:convert';
import 'package:shared_preferences/shared_preferences.dart';

// ذخیره امن نشست — توکن و آدرس سرور
class TokenStore {
  static const _kToken = 'jwt_token';
  static const _kServer = 'server_url';
  static const _kName = 'full_name';
  static const _kUsername = 'username';

  Future<void> save({required String token, required String serverUrl, required String fullName, required String username}) async {
    final p = await SharedPreferences.getInstance();
    await p.setString(_kToken, token);
    await p.setString(_kServer, serverUrl);
    await p.setString(_kName, fullName);
    await p.setString(_kUsername, username);
  }

  Future<void> saveServerUrl(String url) async {
    final p = await SharedPreferences.getInstance();
    await p.setString(_kServer, url);
  }

  Future<String?> serverUrl() async {
    final p = await SharedPreferences.getInstance();
    return p.getString(_kServer);
  }

  Future<String?> token() async {
    final p = await SharedPreferences.getInstance();
    return p.getString(_kToken);
  }

  Future<String?> fullName() async {
    final p = await SharedPreferences.getInstance();
    return p.getString(_kName);
  }

  Future<void> clear() async {
    final p = await SharedPreferences.getInstance();
    await p.remove(_kToken);
    await p.remove(_kName);
    await p.remove(_kUsername);
  }
}

// تبدیل کمکی
String encodeJson(Object o) => jsonEncode(o);
