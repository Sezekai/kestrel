// Draws the phone app's screens with sample data and saves PNGs to build/shots, folded (412 wide) and open (840 wide),
// so the design can be checked. It also fails if a screen throws or overflows.
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:kestrel_phone/core/conn.dart';
import 'package:kestrel_phone/core/demo.dart';
import 'package:kestrel_phone/core/prefs.dart';
import 'package:kestrel_phone/core/store.dart';
import 'package:kestrel_phone/core/app_updater.dart';
import 'package:kestrel_phone/main.dart';
import 'package:kestrel_phone/ui/connect_page.dart';
import 'package:kestrel_phone/ui/grid.dart';
import 'package:kestrel_phone/ui/look.dart';
import 'package:kestrel_phone/ui/shell.dart';
import 'package:material_ui/material_ui.dart';

Future<void> _fonts() async {
  Future<void> load(String family, String id) async {
    final l = FontLoader(family);
    for (final w in [400, 600, 700]) {
      l.addFont(Future.value(ByteData.view(File('assets/fonts/$id/$id-$w.ttf').readAsBytesSync().buffer)));
    }
    await l.load();
  }

  await load('Manrope', 'manrope');
  await load('Outfit', 'outfit');
  await load('JetBrains Mono', 'jetbrains-mono');
  final sdk = Platform.environment['FLUTTER_ROOT'] ?? '/opt/flutter';
  final icons = File('$sdk/bin/cache/artifacts/material_fonts/MaterialIcons-Regular.otf');
  if (icons.existsSync()) {
    final l = FontLoader('MaterialIcons')..addFont(Future.value(ByteData.view(icons.readAsBytesSync().buffer)));
    await l.load();
  }
}

final _key = GlobalKey();

Future<void> _closeSheet(WidgetTester tester) async {
  final sheet = find.byType(BottomSheet);
  if (sheet.evaluate().isNotEmpty) Navigator.of(tester.element(sheet.last)).pop();
  await _settle(tester);
}

Future<void> _settle(WidgetTester tester, [int rounds = 6]) async {
  for (var i = 0; i < rounds; i++) {
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 40)));
    await tester.pump(const Duration(milliseconds: 120));
  }
}

Future<void> _shot(WidgetTester tester, String name) async {
  await _settle(tester);
  await tester.runAsync(() async {
    final ro = _key.currentContext!.findRenderObject()! as RenderRepaintBoundary;
    final im = await ro.toImage(pixelRatio: 1);
    final png = await im.toByteData(format: ui.ImageByteFormat.png);
    Directory('build/shots').createSync(recursive: true);
    File('build/shots/$name.png').writeAsBytesSync(png!.buffer.asUint8List());
  });
}

Future<void> _app(WidgetTester tester, Size size) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(RepaintBoundary(key: _key, child: const KestrelApp()));
  await _settle(tester);
}

void main() {
  late DemoApi api;

  setUpAll(() async {
    await _fonts();
    final tmp = Directory.systemTemp.createTempSync('kestrel-phone-test');
    Store.I.load(tmp.path);
    Look.I.load();
  });

  setUp(() {
    api = DemoApi();
    Store.I.link = PcLink(id: 'demo-pc', name: 'IDEAPAD', ip: '192.168.0.23', port: 47831, token: 'demo');
    Conn.I.useApi(api, s: api.stateNow());
    AppUpdater.setUp(const UpdateConfig(appName: 'Kestrel', repo: 'Sezekai/kestrel', current: '0.4.0'));
  });

  for (final (label, size) in [('folded', const Size(412, 915)), ('open', const Size(840, 900))]) {
    testWidgets('screens ($label)', (tester) async {
      await _app(tester, size);
      await _shot(tester, '$label-01-folders');

      // into Twitter
      await tester.tap(find.text('Twitter').first);
      await _settle(tester);
      await _shot(tester, '$label-02-folder');

      // select by long-press, then a few more
      final tiles = find.byType(FileTile);
      expect(tiles, findsWidgets);
      await tester.longPress(tiles.at(0));
      await tester.pump(const Duration(milliseconds: 200));
      await tester.tap(tiles.at(2));
      await tester.tap(tiles.at(3));
      await _shot(tester, '$label-03-selecting');

      // Move to…
      await tester.tap(find.text('Move to'));
      await _settle(tester);
      await _shot(tester, '$label-04-move-to');
      await tester.dragUntilVisible(find.text('Browse the PC'), find.text('PINNED').first, const Offset(0, -300));
      await tester.tap(find.text('Browse the PC'));
      await _settle(tester);
      await tester.tap(find.text('Data (E:)'));
      await _settle(tester);
      await tester.tap(find.text('Wallpapers').last);
      await _settle(tester);
      await _shot(tester, '$label-05-move-browse');
      await _closeSheet(tester);

      // clear the selection with Back
      final state = tester.state<NavigatorState>(find.byType(Navigator).last);
      await state.maybePop();
      await _settle(tester);

      // sort, filters and tags
      await tester.tap(find.byTooltip('Sort'));
      await _settle(tester);
      await _shot(tester, '$label-06-sort');
      await _closeSheet(tester);
      await tester.tap(find.byTooltip('Filters'));
      await _settle(tester);
      await _shot(tester, '$label-07-filters');
      await tester.tap(find.text('Images'));
      await tester.pump();
      await tester.tap(find.text('General').last);
      await tester.pump();
      await tester.tap(find.textContaining('Apply'));
      await _settle(tester);
      await _shot(tester, '$label-08-filtered');
      await tester.tap(find.text('Clear filters').first, warnIfMissed: false);
      await _settle(tester);
      await tester.tap(find.byIcon(Icons.more_vert_rounded).last);
      await _settle(tester);
      await tester.tap(find.text('Tags').last);
      await _settle(tester);
      await _shot(tester, '$label-09-tags');
      await _closeSheet(tester);

      // the viewer
      await tester.tap(find.byType(FileTile).at(1));
      await _settle(tester, 10);
      await _shot(tester, '$label-10-viewer');
      await tester.tap(find.text('Details'));
      await _settle(tester);
      await _shot(tester, '$label-11-details');
      await _closeSheet(tester);
      await tester.tap(find.byIcon(Icons.arrow_back_rounded).first);
      await _settle(tester);

      // All, as rows
      Prefs.layout = 'rows';
      await tester.tap(find.text('All').last);
      await _settle(tester);
      await _shot(tester, '$label-12-all-rows');
      Prefs.layout = 'masonry';

      // settings and look
      await tester.tap(find.text('Settings').last);
      await _settle(tester);
      await _shot(tester, '$label-13-settings');
      AppUpdater.I.showForScreenshot(
        Release(version: '0.4.1', page: '', notes: 'Fixes', asset: 'Kestrel-v0.4.1-android.apk', size: 21500000),
        done: 9200000,
      );
      await tester.dragUntilVisible(find.text('All releases'), find.byType(ListView).first, const Offset(0, -400));
      await _settle(tester);
      await _shot(tester, '$label-13b-updating');
      AppUpdater.I.resetForScreenshot();
      await tester.drag(find.byType(ListView).first, const Offset(0, 4000));
      await _settle(tester);
      await tester.tap(find.text('Look'));
      await _settle(tester);
      await _shot(tester, '$label-14-look');
      Look.I
        ..bgId = 'oled'
        ..accentId = 'aurora'
        ..font = 'Outfit'
        ..corner = 18
        ..save();
      await _settle(tester);
      await _shot(tester, '$label-15-look-oled');
      Look.I.reset();
      await tester.pageBack();
      await _settle(tester);
      Shell.selecting.value = false;
    });
  }

  testWidgets('pairing screen', (tester) async {
    Store.I.link = null;
    Conn.I.api = null;
    ConnectPage.quiet = true;
    await _app(tester, const Size(412, 915));
    await _shot(tester, 'folded-00-connect');
  });
}
