import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'models.dart';

class Found {
  Found(this.hello, this.ip);
  final Hello hello;
  final String ip;
  String get baseUrl => 'http://$ip:${hello.port}';
}

/// Finding Kestrel on the home Wi-Fi: the phone shouts "KESTREL?" on UDP port 47830 and Kestrel answers with its name and port.
class Net {
  static const discoveryPort = 47830;

  static Future<List<Found>> discover({Duration wait = const Duration(seconds: 2)}) async {
    final found = <String, Found>{};
    RawDatagramSocket? s;
    try {
      s = await RawDatagramSocket.bind(InternetAddress.anyIPv4, 0);
      s.broadcastEnabled = true;
      final msg = utf8.encode('KESTREL?');
      void shout() => s?.send(msg, InternetAddress('255.255.255.255'), discoveryPort);
      shout();
      final again = Timer(const Duration(milliseconds: 600), shout);
      final sub = s.listen((ev) {
        if (ev != RawSocketEvent.read) return;
        final d = s?.receive();
        if (d == null) return;
        try {
          final m = jsonDecode(utf8.decode(d.data)) as Map;
          if (m['app'] != 'kestrel') return;
          final h = Hello.fromJson(m);
          found[h.id.isEmpty ? d.address.address : h.id] = Found(h, d.address.address);
        } catch (_) {}
      });
      await Future<void>.delayed(wait);
      again.cancel();
      await sub.cancel();
    } catch (_) {
    } finally {
      s?.close();
    }
    return found.values.toList();
  }
}
