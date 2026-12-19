import 'dart:convert';
import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:path/path.dart' as p;

/// The PC this phone is paired with.
class PcLink {
  PcLink({required this.id, required this.name, required this.ip, required this.port, required this.token, this.phoneId = ''});

  factory PcLink.fromJson(Map m) => PcLink(
    id: m['id'] as String? ?? '',
    name: m['name'] as String? ?? 'PC',
    ip: m['ip'] as String? ?? '',
    port: (m['port'] as num?)?.toInt() ?? 47831,
    token: m['token'] as String? ?? '',
    phoneId: m['phoneId'] as String? ?? '',
  );

  String id, name, ip, token, phoneId;
  int port;
  String get baseUrl => 'http://$ip:$port';

  Map<String, Object?> toJson() => {'id': id, 'name': name, 'ip': ip, 'port': port, 'token': token, 'phoneId': phoneId};
}

/// The phone's own saved things: the paired PC and its preferences (kestrel.json in the app's folder).
class Store extends ChangeNotifier {
  Store._();
  static final Store I = Store._();

  String folder = '';
  PcLink? link;
  Map<String, Object?> prefs = {};

  File get _file => File(p.join(folder, 'kestrel.json'));

  void load(String dir) {
    folder = dir;
    Directory(dir).createSync(recursive: true);
    try {
      if (_file.existsSync()) {
        final m = jsonDecode(_file.readAsStringSync()) as Map;
        link = m['pc'] is Map ? PcLink.fromJson(m['pc'] as Map) : null;
        prefs = ((m['prefs'] as Map?) ?? {}).cast<String, Object?>();
      }
    } catch (_) {
      try {
        _file.copySync('${_file.path}.broken');
      } catch (_) {}
    }
  }

  void save() {
    if (folder.isNotEmpty) {
      try {
        final tmp = File('${_file.path}.tmp');
        tmp.writeAsStringSync(jsonEncode({'pc': link?.toJson(), 'prefs': prefs}));
        tmp.renameSync(_file.path);
      } catch (_) {}
    }
    notifyListeners();
  }

  T get<T>(String key, T fallback) {
    final v = prefs[key];
    if (v is T) return v;
    if (fallback is double && v is num) return v.toDouble() as T;
    if (fallback is int && v is num) return v.toInt() as T;
    return fallback;
  }

  void set(String key, Object? value) {
    prefs[key] = value;
    save();
  }
}
