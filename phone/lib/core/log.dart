import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:path/path.dart' as p;

class LogEntry {
  LogEntry(this.time, this.level, this.text);
  final DateTime time;
  final String level; // info | warn | error
  final String text;
}

/// The phone app's own log (Settings › Logs), also written to a file kept for a week.
class AppLog extends ChangeNotifier {
  AppLog._();
  static final AppLog I = AppLog._();

  final List<LogEntry> lines = [];
  IOSink? _file;

  void init(String folder) {
    try {
      final dir = Directory(folder)..createSync(recursive: true);
      final old = dir.listSync().whereType<File>().toList()..sort((a, b) => b.statSync().modified.compareTo(a.statSync().modified));
      for (final f in old.skip(7)) {
        try {
          f.deleteSync();
        } catch (_) {}
      }
      final stamp = DateTime.now().toIso8601String().replaceAll(':', '-').split('.').first;
      _file = File(p.join(folder, 'kestrel-$stamp.log')).openWrite();
    } catch (_) {}
  }

  void info(String t) => _add('info', t);
  void warn(String t) => _add('warn', t);
  void error(String t, [Object? e, StackTrace? st]) => _add('error', e == null ? t : '$t: $e${st == null ? '' : '\n$st'}');

  void _add(String level, String text) {
    final e = LogEntry(DateTime.now(), level, text);
    lines.add(e);
    if (lines.length > 2000) lines.removeRange(0, lines.length - 2000);
    try {
      _file?.writeln('${e.time.toIso8601String()} [$level] $text');
    } catch (_) {}
    if (kDebugMode) debugPrint('[$level] $text');
    notifyListeners();
  }

  String asText() => lines.map((e) => '${e.time.toIso8601String().substring(11, 19)} [${e.level}] ${e.text}').join('\n');
}
