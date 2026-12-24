import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../core/conn.dart';
import '../core/store.dart';
import '../core/app_updater.dart';
import 'connect_page.dart';
import 'look.dart';
import 'place_page.dart';
import 'settings_page.dart';
import 'widgets.dart';

/// Each tab's navigator has its own route observer, so a page knows when it's showing again.
final Map<String, RouteObserver<PageRoute<dynamic>>> routeObservers = {
  'Folders': RouteObserver<PageRoute<dynamic>>(),
  'All': RouteObserver<PageRoute<dynamic>>(),
};

/// The app's frame: Folders, All and Settings along the bottom. Each of Folders and All keeps its own history, so Back goes
/// up the folders you came through. While files are selected, the bar makes room for the selection's actions.
class Shell extends StatefulWidget {
  const Shell({super.key});

  static final ValueNotifier<bool> selecting = ValueNotifier(false);
  static final ValueNotifier<int> visibleTab = ValueNotifier(0);

  @override
  State<Shell> createState() => _ShellState();
}

class _ShellState extends State<Shell> {
  var _navs = [GlobalKey<NavigatorState>(), GlobalKey<NavigatorState>()];
  int _tab = 0;
  String _root = '';

  @override
  void initState() {
    super.initState();
    Conn.I.addListener(_conn);
    Store.I.addListener(_conn);
  }

  @override
  void dispose() {
    Conn.I.removeListener(_conn);
    Store.I.removeListener(_conn);
    super.dispose();
  }

  /// When Kestrel's folder changes on the PC, Folders and All start again from it.
  void _conn() {
    final r = Conn.I.state?.root ?? '';
    if (r.isNotEmpty && _root.isNotEmpty && r.toLowerCase() != _root.toLowerCase()) {
      setState(() {
        _navs = [GlobalKey<NavigatorState>(), GlobalKey<NavigatorState>()];
      });
    }
    if (r.isNotEmpty) _root = r;
    if (mounted) setState(() {});
  }

  void _go(int i) {
    if (i == _tab && i < 2) {
      // tapping the tab you're on goes back to its top
      _navs[i].currentState?.popUntil((r) => r.isFirst);
      return;
    }
    setState(() => _tab = i);
    Shell.visibleTab.value = i;
    Shell.selecting.value = false;
  }

  Widget _place(int i, String section) => Navigator(
    key: _navs[i],
    observers: [routeObservers[section]!],
    onGenerateRoute: (s) => MaterialPageRoute<void>(builder: (_) => PlacePage(section: section, isRoot: true)),
  );

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    if (Store.I.link == null && Conn.I.api == null) return const ConnectPage();
    final status = Conn.I.status;
    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) async {
        if (didPop) return;
        // the page decides first: it may clear a selection or close its search, or go back a folder
        final nav = _tab < 2 ? _navs[_tab].currentState : null;
        if (nav != null && await nav.maybePop()) return;
        if (_tab != 0) {
          _go(0);
        } else {
          await SystemNavigator.pop();
        }
      },
      child: Scaffold(
        backgroundColor: S.ground,
        body: Column(
          children: [
            if (status == PcStatus.offline || status == PcStatus.unpaired) _OfflineBanner(status: status),
            Expanded(
              child: IndexedStack(index: _tab, children: [_place(0, 'Folders'), _place(1, 'All'), const SettingsPage()]),
            ),
          ],
        ),
        bottomNavigationBar: ValueListenableBuilder<bool>(
          valueListenable: Shell.selecting,
          builder: (context, sel, _) => AnimatedSize(
            duration: const Duration(milliseconds: 200),
            curve: Curves.easeOutCubic,
            child: sel
                ? const SizedBox(width: double.infinity)
                : ListenableBuilder(
                    listenable: AppUpdater.I,
                    builder: (context, _) => NavigationBar(
                      height: 64,
                      selectedIndex: _tab,
                      onDestinationSelected: _go,
                      backgroundColor: L.solidBars ? S.panel : S.ground,
                      indicatorColor: L.tint(0.22, S.ground),
                      surfaceTintColor: Colors.transparent,
                      labelBehavior: NavigationDestinationLabelBehavior.alwaysShow,
                      destinations: [
                        NavigationDestination(
                          icon: Icon(Icons.folder_outlined, color: S.sec),
                          selectedIcon: Icon(Icons.folder_rounded, color: L.accent),
                          label: 'Folders',
                        ),
                        NavigationDestination(
                          icon: Icon(Icons.photo_library_outlined, color: S.sec),
                          selectedIcon: Icon(Icons.photo_library_rounded, color: L.accent),
                          label: 'All',
                        ),
                        NavigationDestination(
                          icon: Badge(
                            isLabelVisible: AppUpdater.I.available,
                            backgroundColor: L.accent,
                            child: Icon(Icons.settings_outlined, color: S.sec),
                          ),
                          selectedIcon: Icon(Icons.settings_rounded, color: L.accent),
                          label: 'Settings',
                        ),
                      ],
                    ),
                  ),
          ),
        ),
      ),
    );
  }
}

class _OfflineBanner extends StatelessWidget {
  const _OfflineBanner({required this.status});
  final PcStatus status;

  @override
  Widget build(BuildContext context) {
    final unpaired = status == PcStatus.unpaired;
    return Material(
      color: Color.lerp(S.panel, unpaired ? Look.danger : Look.warn, 0.18),
      child: SafeArea(
        bottom: false,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 10, 8, 10),
          child: Row(
            children: [
              Icon(unpaired ? Icons.link_off_rounded : Icons.wifi_off_rounded, color: unpaired ? Look.danger : Look.warn, size: 20),
              const SizedBox(width: 12),
              Expanded(
                child: Text(
                  unpaired
                      ? '${Conn.I.pcName} doesn\'t know this phone any more. Pair it again in Settings.'
                      : 'Can\'t reach Kestrel on ${Conn.I.pcName}. Is the PC awake, Kestrel open, and the phone on the home Wi-Fi?',
                  style: TextStyle(color: S.text, fontSize: 13, height: 1.3),
                ),
              ),
              TextButton(
                onPressed: () => Conn.I.check(),
                child: Text(
                  'Retry',
                  style: TextStyle(color: L.accent, fontWeight: FontWeight.w800),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
