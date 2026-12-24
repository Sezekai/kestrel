import 'dart:async';
import 'dart:ui';

import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';
import 'package:path/path.dart' as p;
import 'package:path_provider/path_provider.dart';

import 'core/conn.dart';
import 'core/log.dart';
import 'core/store.dart';
import 'core/app_updater.dart';
import 'core/version.dart';
import 'ui/look.dart';
import 'ui/shell.dart';
import 'ui/update_ui.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  final support = await getApplicationSupportDirectory();
  AppLog.I.init(p.join(support.path, 'logs'));
  Store.I.load(support.path);
  Look.I.load();
  FlutterError.onError = (d) => AppLog.I.error('Flutter', d.exception, d.stack);
  PlatformDispatcher.instance.onError = (e, st) {
    AppLog.I.error('Unhandled', e, st);
    return true;
  };
  // thumbnails come in fast over Wi-Fi: keep plenty of them decoded
  PaintingBinding.instance.imageCache
    ..maximumSize = 2500
    ..maximumSizeBytes = 450 << 20;
  AppLog.I.info('Kestrel $appVersion on the phone.');
  Conn.I.useLink(Store.I.link);
  AppUpdater.setUp(
    UpdateConfig(appName: 'Kestrel', repo: 'Sezekai/kestrel', current: appVersion, log: (m, {warn = false}) => warn ? AppLog.I.warn(m) : AppLog.I.info(m)),
  );
  SystemChrome.setEnabledSystemUIMode(SystemUiMode.edgeToEdge);
  runApp(const KestrelApp());
  // "Updated to X" once after an update, then the update checks (a few seconds after start-up, and twice a day)
  WidgetsBinding.instance.addPostFrameCallback((_) {
    final m = updatedMessage();
    if (m != null) appMessenger.currentState?.showSnackBar(SnackBar(content: Text(m)));
    startUpdateChecks(
      (text, onUpdate) => appMessenger.currentState?.showSnackBar(
        SnackBar(
          content: Text(text),
          duration: const Duration(seconds: 10),
          action: SnackBarAction(label: 'Update', onPressed: onUpdate),
        ),
      ),
    );
  });
}

final appMessenger = GlobalKey<ScaffoldMessengerState>();

class KestrelApp extends StatefulWidget {
  const KestrelApp({super.key});
  @override
  State<KestrelApp> createState() => _KestrelAppState();
}

class _KestrelAppState extends State<KestrelApp> with WidgetsBindingObserver {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  /// No asking the PC while the app is in the background.
  @override
  void didChangeAppLifecycleState(AppLifecycleState s) {
    if (s == AppLifecycleState.resumed) {
      Conn.I.resume();
    } else if (s == AppLifecycleState.paused) {
      Conn.I.pause();
    }
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: Look.I,
    builder: (context, _) {
      final s = Look.I.s;
      return AnnotatedRegion<SystemUiOverlayStyle>(
        value: (s.light ? SystemUiOverlayStyle.dark : SystemUiOverlayStyle.light).copyWith(
          statusBarColor: Colors.transparent,
          systemNavigationBarColor: Colors.transparent,
          systemNavigationBarContrastEnforced: false,
        ),
        child: MaterialApp(
          title: 'Kestrel',
          debugShowCheckedModeBanner: false,
          theme: Look.I.theme(),
          builder: (context, child) => MediaQuery(
            data: MediaQuery.of(context).copyWith(textScaler: TextScaler.linear(MediaQuery.textScalerOf(context).scale(1) * Look.I.textScale)),
            child: child!,
          ),
          home: const Shell(),
        ),
      );
    },
  );
}
