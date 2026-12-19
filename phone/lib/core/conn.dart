import 'dart:async';

import 'package:flutter/foundation.dart';

import 'api.dart';
import 'log.dart';
import 'models.dart';
import 'net.dart';
import 'store.dart';

enum PcStatus { notSetUp, connecting, online, offline, unpaired }

/// The link to Kestrel on the PC: is it there, what's it doing, and when anything changed (the PC's "gen" number goes up
/// whenever files, tags or levels change, on the PC or from the phone; open pages reload when it does).
class Conn extends ChangeNotifier {
  Conn._();
  static final Conn I = Conn._();

  Api? api;
  PcStatus status = PcStatus.notSetUp;
  PcState? state;
  String lastError = '';
  Timer? _timer;
  bool _checking = false, _again = false, _paused = false;
  DateTime _lastFind = DateTime(2000);

  /// Goes up each time the PC's gen changes, so open pages know to reload.
  final ValueNotifier<int> changes = ValueNotifier(0);

  bool get online => status == PcStatus.online;
  String get pcName => state?.pcName ?? Store.I.link?.name ?? 'your PC';

  /// For the tests and screenshots: a ready-made Api, no polling.
  void useApi(Api a, {PcState? s}) {
    api = a;
    state = s;
    status = PcStatus.online;
    notifyListeners();
  }

  void useLink(PcLink? l) {
    _timer?.cancel();
    api = l == null ? null : HttpApi(l.baseUrl, l.token);
    status = l == null ? PcStatus.notSetUp : PcStatus.connecting;
    state = null;
    notifyListeners();
    if (l == null) return;
    _timer = Timer.periodic(const Duration(seconds: 3), (_) => check());
    unawaited(check());
  }

  void pause() {
    _paused = true;
    _timer?.cancel();
  }

  void resume() {
    if (!_paused || Store.I.link == null) return;
    _paused = false;
    _timer?.cancel();
    _timer = Timer.periodic(const Duration(seconds: 3), (_) => check());
    unawaited(check());
  }

  /// Asks the PC what it's doing. Quick: the open page reloads only when something changed.
  Future<void> check() async {
    final a = api;
    if (a == null || a is! HttpApi) return;
    if (_checking) {
      _again = true;
      return;
    }
    _checking = true;
    try {
      final s = await a.state();
      final gen = state?.gen;
      final wasAway = status != PcStatus.online;
      final wasOffline = status == PcStatus.offline || status == PcStatus.unpaired;
      state = s;
      if (wasAway) AppLog.I.info('Connected to Kestrel on ${s.pcName}.');
      status = PcStatus.online;
      lastError = '';
      final l = Store.I.link;
      if (l != null && l.name != s.pcName) {
        l.name = s.pcName;
        Store.I.save();
      }
      // reload what's open when anything changed, or when the PC is back after being away
      if ((gen != null && gen != s.gen) || wasOffline) changes.value++;
    } on ApiError catch (e) {
      lastError = e.message;
      if (e.unpaired) {
        status = PcStatus.unpaired;
      } else {
        if (status == PcStatus.online) AppLog.I.warn('Lost Kestrel on the PC: ${e.message}');
        status = PcStatus.offline;
        unawaited(_findMoved());
      }
    } finally {
      _checking = false;
      notifyListeners();
      if (_again) {
        _again = false;
        unawaited(check());
      }
    }
  }

  /// The PC's address changed (a new one from the router): find it again by its id.
  Future<void> _findMoved() async {
    final l = Store.I.link;
    if (l == null || DateTime.now().difference(_lastFind) < const Duration(seconds: 20)) return;
    _lastFind = DateTime.now();
    final found = await Net.discover(wait: const Duration(milliseconds: 1500));
    final me = found.where((f) => f.hello.id == l.id).firstOrNull;
    if (me != null && (me.ip != l.ip || me.hello.port != l.port)) {
      AppLog.I.info('${l.name} is now at ${me.ip}.');
      l.ip = me.ip;
      l.port = me.hello.port;
      Store.I.save();
      api = HttpApi(l.baseUrl, l.token);
      unawaited(check());
    }
  }

  /// Pairs with the PC at [baseUrl]. Returns an error, or null when paired.
  Future<String?> pair(String baseUrl, String code, String device) async {
    try {
      final m = await HttpApi.pair(baseUrl, code.replaceAll(' ', ''), device);
      final uri = Uri.parse(baseUrl);
      final link = PcLink(
        id: m['pcId'] as String? ?? '',
        name: m['name'] as String? ?? 'PC',
        ip: uri.host,
        port: uri.port,
        token: m['token'] as String? ?? '',
        phoneId: m['phoneId'] as String? ?? '',
      );
      Store.I.link = link;
      Store.I.save();
      AppLog.I.info('Paired with ${link.name}.');
      useLink(link);
      return null;
    } on ApiError catch (e) {
      return e.message;
    }
  }

  Future<void> unpair({bool tellPc = true}) async {
    if (tellPc) {
      try {
        await api?.forgetMe();
      } catch (_) {}
    }
    Store.I.link = null;
    Store.I.save();
    useLink(null);
  }
}
