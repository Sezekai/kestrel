import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';
import 'package:url_launcher/url_launcher.dart';

import '../core/api.dart';
import '../core/conn.dart';
import '../core/log.dart';
import '../core/models.dart';
import '../core/prefs.dart';
import '../core/store.dart';
import '../core/updates.dart';
import '../core/version.dart';
import 'look.dart';
import 'look_page.dart';
import 'widgets.dart';

/// The phone's settings. The look, the grid and the viewer are the phone's own; "Kestrel on the PC" changes the PC's.
class SettingsPage extends StatefulWidget {
  const SettingsPage({super.key});
  @override
  State<SettingsPage> createState() => _SettingsPageState();
}

class _SettingsPageState extends State<SettingsPage> {
  void _set(VoidCallback f) => setState(f);

  Future<void> _push(Widget page) => Navigator.of(context, rootNavigator: true).push(MaterialPageRoute<void>(builder: (_) => page));

  Future<void> _changeRoot() async {
    final api = Conn.I.api;
    if (api == null) return;
    final root = Conn.I.state?.root ?? '';
    final picked = await pickPcFolder(context, api, root, title: 'Kestrel\'s folder', action: 'Use this folder');
    if (picked == null || !mounted) return;
    if (!await confirm(
      context,
      'Work in ${picked.split('\\').last}?',
      'Kestrel on the PC switches to $picked. Folders and All start again from it.',
      'Switch',
      danger: false,
    ))
      return;
    try {
      final r = await api.settings({'root': picked});
      await Conn.I.check();
      if (mounted) toast(context, r.ok ? 'Kestrel now works in $picked.' : r.message, error: !r.ok);
    } on ApiError catch (e) {
      if (mounted) toast(context, e.message, error: true);
    }
  }

  Future<void> _resetDefault(bool all) async {
    try {
      await Conn.I.api?.settings({all ? 'defaultAll' : 'defaultFolders': Query().toJson()});
      await Conn.I.check();
      if (mounted) toast(context, 'Back to name order with no filters.');
    } on ApiError catch (e) {
      if (mounted) toast(context, e.message, error: true);
    }
  }

  String _summary(Query? q) {
    if (q == null) return '–';
    final chips = q.chips((_) => 'a tag');
    return 'Sorted by ${Query.sortLabel(q.sort).toLowerCase()}${q.reverse ? ', reversed' : ''}${chips.isEmpty ? '; no filters' : '; ${chips.map((c) => c.$1).join('; ')}'}';
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return ListenableBuilder(
      listenable: Listenable.merge([Conn.I, Updates.I, Look.I]),
      builder: (context, _) {
        final st = Conn.I.state;
        final link = Store.I.link;
        final status = Conn.I.status;
        final online = status == PcStatus.online;
        return Scaffold(
          backgroundColor: S.ground,
          body: ListView(
            padding: EdgeInsets.fromLTRB(0, MediaQuery.paddingOf(context).top + 14, 0, 30),
            children: [
              Padding(
                padding: const EdgeInsets.fromLTRB(20, 4, 20, 6),
                child: Text(
                  'Settings',
                  style: TextStyle(color: S.text, fontSize: 30, fontWeight: FontWeight.w800),
                ),
              ),
              if (Updates.I.available)
                Container(
                  margin: const EdgeInsets.fromLTRB(14, 10, 14, 4),
                  padding: const EdgeInsets.all(16),
                  decoration: BoxDecoration(
                    color: L.tint(0.14),
                    borderRadius: BorderRadius.circular(L.corner.clamp(8, 22)),
                    border: Border.all(color: L.accent.withValues(alpha: 0.6)),
                  ),
                  child: Row(
                    children: [
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              'Kestrel ${Updates.I.latest} is out',
                              style: TextStyle(color: S.text, fontWeight: FontWeight.w800, fontSize: 16),
                            ),
                            Text(
                              'This is $appVersion. Install the new APK over this one; update the PC app too.',
                              style: TextStyle(color: S.sec, fontSize: 13, height: 1.35),
                            ),
                          ],
                        ),
                      ),
                      const SizedBox(width: 10),
                      GradButton(
                        label: 'Update',
                        onTap: () => launchUrl(Uri.parse(Updates.I.pageUrl), mode: LaunchMode.externalApplication),
                      ),
                    ],
                  ),
                ),
              const Head('Your PC'),
              Group(
                children: [
                  ListTile(
                    leading: Container(
                      width: 40,
                      height: 40,
                      decoration: BoxDecoration(gradient: online ? L.grad : null, color: online ? null : S.raised2, borderRadius: BorderRadius.circular(12)),
                      child: Icon(Icons.computer_rounded, color: online ? L.onAccent : S.sec),
                    ),
                    title: Text(Conn.I.pcName, style: const TextStyle(fontWeight: FontWeight.w800)),
                    subtitle: Text(switch (status) {
                      PcStatus.online => 'Connected · Kestrel ${st?.version ?? ''} · ${link?.ip ?? ''}',
                      PcStatus.connecting => 'Connecting…',
                      PcStatus.unpaired => 'Not paired any more: pair again',
                      PcStatus.offline => 'Can\'t reach Kestrel. Is it open on the PC?',
                      PcStatus.notSetUp => 'Not paired',
                    }, style: TextStyle(color: online ? Look.ok : S.faint, fontSize: 12.5)),
                  ),
                  if (st?.version.isNotEmpty == true && st!.version != appVersion && appVersion != 'dev')
                    ListTile(
                      leading: const Icon(Icons.info_outline_rounded, color: Look.warn),
                      title: Text('The PC has Kestrel ${st.version}; this is $appVersion.', style: const TextStyle(fontSize: 14)),
                      subtitle: Text('Keep both on the same version so everything works.', style: TextStyle(color: S.faint, fontSize: 12.5)),
                    ),
                  ListTile(
                    leading: Icon(Icons.link_off_rounded, color: S.sec),
                    title: Text(status == PcStatus.unpaired ? 'Pair again' : 'Forget this PC'),
                    subtitle: Text('Then pair again with a code from Kestrel\'s Settings › Phone.', style: TextStyle(color: S.faint, fontSize: 12.5)),
                    onTap: () async {
                      if (status != PcStatus.unpaired &&
                          !await confirm(context, 'Forget ${Conn.I.pcName}?', 'The phone stops connecting to it until you pair again.', 'Forget')) {
                        return;
                      }
                      await Conn.I.unpair(tellPc: status != PcStatus.unpaired);
                    },
                  ),
                ],
              ),
              const Head('Kestrel on the PC'),
              Group(
                children: [
                  ListTile(
                    leading: Icon(Icons.folder_special_outlined, color: S.sec),
                    title: const Text('Kestrel\'s folder'),
                    subtitle: Text(st?.root ?? '–', style: TextStyle(color: S.faint, fontSize: 12.5)),
                    trailing: Icon(Icons.chevron_right_rounded, color: S.faint),
                    onTap: online ? _changeRoot : null,
                  ),
                  ListTile(
                    leading: Icon(Icons.folder_outlined, color: S.sec),
                    title: const Text('How folders start'),
                    subtitle: Text(_summary(st?.defaultFolders), style: TextStyle(color: S.faint, fontSize: 12.5)),
                    trailing: TextButton(
                      onPressed: online ? () => _resetDefault(false) : null,
                      child: Text('Reset', style: TextStyle(color: L.accent)),
                    ),
                  ),
                  ListTile(
                    leading: Icon(Icons.photo_library_outlined, color: S.sec),
                    title: const Text('How All starts'),
                    subtitle: Text(_summary(st?.defaultAll), style: TextStyle(color: S.faint, fontSize: 12.5)),
                    trailing: TextButton(
                      onPressed: online ? () => _resetDefault(true) : null,
                      child: Text('Reset', style: TextStyle(color: L.accent)),
                    ),
                  ),
                  ListTile(
                    leading: Icon(Icons.push_pin_outlined, color: S.sec),
                    title: const Text('Pinned folders for Move to'),
                    subtitle: Text(
                      st == null || st.pinned.isEmpty ? 'None yet: pin one in Move to…' : st.pinned.map((p) => p.split('\\').last).join(', '),
                      style: TextStyle(color: S.faint, fontSize: 12.5),
                    ),
                  ),
                ],
              ),
              const Head('This phone'),
              Group(
                children: [
                  ListTile(
                    leading: Container(
                      width: 40,
                      height: 40,
                      decoration: BoxDecoration(gradient: L.grad, borderRadius: BorderRadius.circular(12)),
                    ),
                    title: const Text('Look', style: TextStyle(fontWeight: FontWeight.w700)),
                    subtitle: Text(
                      '${backgrounds.firstWhere((b) => b.id == L.bgId, orElse: () => backgrounds.first).name} · ${L.font} · the phone\'s own, apart from the PC',
                      style: TextStyle(color: S.faint, fontSize: 12.5),
                    ),
                    trailing: Icon(Icons.chevron_right_rounded, color: S.faint),
                    onTap: () => _push(const LookPage()),
                  ),
                ],
              ),
              const Head('Grid'),
              Group(
                children: [
                  Padding(
                    padding: const EdgeInsets.fromLTRB(16, 12, 16, 12),
                    child: Row(
                      children: [
                        Expanded(
                          child: Text('Layout', style: TextStyle(color: S.text, fontSize: 15)),
                        ),
                        SegmentedButton<String>(
                          segments: const [
                            ButtonSegment(value: 'masonry', icon: Icon(Icons.dashboard_outlined), tooltip: 'Masonry'),
                            ButtonSegment(value: 'rows', icon: Icon(Icons.view_stream_outlined), tooltip: 'Rows'),
                            ButtonSegment(value: 'grid', icon: Icon(Icons.grid_view_rounded), tooltip: 'Square grid'),
                          ],
                          selected: {Prefs.layout},
                          showSelectedIcon: false,
                          style: SegmentedButton.styleFrom(
                            selectedBackgroundColor: L.tint(0.3),
                            selectedForegroundColor: L.accent,
                            side: BorderSide(color: S.line2),
                          ),
                          onSelectionChanged: (v) => _set(() => Prefs.layout = v.first),
                        ),
                      ],
                    ),
                  ),
                  Padding(
                    padding: const EdgeInsets.fromLTRB(16, 6, 8, 2),
                    child: Row(
                      children: [
                        Expanded(
                          child: Text('Tile size (or pinch the grid)', style: TextStyle(color: S.text, fontSize: 15)),
                        ),
                        Text('${Prefs.tileWidth.round()}', style: TextStyle(color: S.faint)),
                      ],
                    ),
                  ),
                  Slider(min: 70, max: 360, value: Prefs.tileWidth.clamp(70, 360), onChanged: (v) => _set(() => Prefs.tileWidth = v)),
                  SwitchListTile(title: const Text('GIFs play in the grid'), value: Prefs.gridGifs, onChanged: (v) => _set(() => Prefs.gridGifs = v)),
                  SwitchListTile(
                    title: const Text('Videos play in the grid'),
                    subtitle: Text('Muted, two at a time, nearest the middle, once scrolling stops', style: TextStyle(color: S.faint, fontSize: 12.5)),
                    value: Prefs.gridVideos,
                    onChanged: (v) => _set(() => Prefs.gridVideos = v),
                  ),
                  SwitchListTile(
                    title: const Text('Folder covers'),
                    subtitle: Text('A folder shows its first picture', style: TextStyle(color: S.faint, fontSize: 12.5)),
                    value: Prefs.folderCovers,
                    onChanged: (v) => _set(() => Prefs.folderCovers = v),
                  ),
                ],
              ),
              const Head('Viewer'),
              Group(
                children: [
                  SwitchListTile(title: const Text('Videos play by themselves'), value: Prefs.autoplay, onChanged: (v) => _set(() => Prefs.autoplay = v)),
                  SwitchListTile(title: const Text('Videos loop'), value: Prefs.loop, onChanged: (v) => _set(() => Prefs.loop = v)),
                  SwitchListTile(title: const Text('Start muted'), value: Prefs.muted, onChanged: (v) => _set(() => Prefs.muted = v)),
                  SwitchListTile(
                    title: const Text('Always load the original picture'),
                    subtitle: Text(
                      Prefs.quality == 'original' ? 'Full size every time (slower on Wi-Fi)' : 'Sized for the phone; the original loads when you zoom in',
                      style: TextStyle(color: S.faint, fontSize: 12.5),
                    ),
                    value: Prefs.quality == 'original',
                    onChanged: (v) => _set(() => Prefs.quality = v ? 'original' : 'screen'),
                  ),
                ],
              ),
              const Head('Files'),
              Group(
                children: [
                  SwitchListTile(
                    title: const Text('Ask before deleting'),
                    subtitle: Text('Deleted files always go to the Recycle Bin on the PC', style: TextStyle(color: S.faint, fontSize: 12.5)),
                    value: Prefs.askDelete,
                    onChanged: (v) => _set(() => Prefs.askDelete = v),
                  ),
                  SwitchListTile(title: const Text('Vibrate on taps and selecting'), value: Prefs.haptics, onChanged: (v) => _set(() => Prefs.haptics = v)),
                ],
              ),
              const Head('Logs'),
              Group(
                children: [
                  ListTile(
                    leading: Icon(Icons.receipt_long_outlined, color: S.sec),
                    title: const Text('File operations'),
                    subtitle: Text('Every delete, copy, move and rename, from the PC and the phone', style: TextStyle(color: S.faint, fontSize: 12.5)),
                    trailing: Icon(Icons.chevron_right_rounded, color: S.faint),
                    onTap: online ? () => _push(const LogPage(kind: 'ops')) : null,
                  ),
                  ListTile(
                    leading: Icon(Icons.computer_outlined, color: S.sec),
                    title: const Text('Kestrel\'s log on the PC'),
                    trailing: Icon(Icons.chevron_right_rounded, color: S.faint),
                    onTap: online ? () => _push(const LogPage(kind: 'pc')) : null,
                  ),
                  ListTile(
                    leading: Icon(Icons.phone_android_rounded, color: S.sec),
                    title: const Text('This app\'s log'),
                    trailing: Icon(Icons.chevron_right_rounded, color: S.faint),
                    onTap: () => _push(const LogPage(kind: 'app')),
                  ),
                ],
              ),
              const Head('About'),
              Group(
                children: [
                  ListTile(
                    leading: ClipRRect(borderRadius: BorderRadius.circular(9), child: Image.asset('assets/logo.png', width: 36, height: 36)),
                    title: Text('Kestrel $appVersion', style: const TextStyle(fontWeight: FontWeight.w700)),
                    subtitle: Text(
                      Updates.I.checking
                          ? 'Checking for updates…'
                          : Updates.I.error.isNotEmpty
                          ? Updates.I.error
                          : Updates.I.available
                          ? '${Updates.I.latest} is out'
                          : Updates.I.latest.isEmpty
                          ? 'The phone app for Kestrel'
                          : 'Up to date',
                      style: TextStyle(color: S.faint, fontSize: 12.5),
                    ),
                    trailing: TextButton(
                      onPressed: Updates.I.checking ? null : Updates.I.check,
                      child: Text('Check', style: TextStyle(color: L.accent)),
                    ),
                  ),
                  ListTile(
                    leading: Icon(Icons.open_in_new_rounded, color: S.sec),
                    title: const Text('All releases'),
                    onTap: () => launchUrl(Uri.parse('https://github.com/${Updates.repo}/releases'), mode: LaunchMode.externalApplication),
                  ),
                ],
              ),
            ],
          ),
        );
      },
    );
  }
}

/// A log: the file operations log or Kestrel's log from the PC, or this app's own.
class LogPage extends StatefulWidget {
  const LogPage({super.key, required this.kind});
  final String kind;
  @override
  State<LogPage> createState() => _LogPageState();
}

class _LogPageState extends State<LogPage> {
  List<String> _lines = [];
  String? _error;
  bool _loading = true;
  final _filter = TextEditingController();

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _filter.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    setState(() => _loading = true);
    try {
      _lines = switch (widget.kind) {
        'ops' => await Conn.I.api!.opLog(max: 1500),
        'pc' => (await Conn.I.api!.pcLog()).reversed.toList(),
        _ => AppLog.I.asText().split('\n').reversed.toList(),
      };
      _error = null;
    } on ApiError catch (e) {
      _error = e.message;
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final title = switch (widget.kind) {
      'ops' => 'File operations',
      'pc' => 'Kestrel\'s log on the PC',
      _ => 'This app\'s log',
    };
    final q = _filter.text.trim().toLowerCase();
    final shown = q.isEmpty ? _lines : _lines.where((l) => l.toLowerCase().contains(q)).toList();
    return Scaffold(
      backgroundColor: S.ground,
      appBar: AppBar(
        title: Text(title, style: const TextStyle(fontWeight: FontWeight.w800)),
        actions: [
          IconButton(
            icon: const Icon(Icons.copy_rounded),
            tooltip: 'Copy',
            onPressed: () {
              Clipboard.setData(ClipboardData(text: shown.join('\n')));
              toast(context, 'Copied ${count(shown.length, 'line', 'lines')}.');
            },
          ),
          IconButton(icon: const Icon(Icons.refresh_rounded), onPressed: _load),
        ],
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(14, 4, 14, 8),
            child: TextField(
              controller: _filter,
              onChanged: (_) => setState(() {}),
              decoration: InputDecoration(
                hintText: 'Find',
                prefixIcon: Icon(Icons.search_rounded, color: S.faint),
              ),
            ),
          ),
          if (_loading) LinearProgressIndicator(minHeight: 2, color: L.accent, backgroundColor: Colors.transparent),
          if (_error != null)
            Padding(
              padding: const EdgeInsets.all(16),
              child: Text(_error!, style: const TextStyle(color: Look.danger)),
            ),
          Expanded(
            child: shown.isEmpty && !_loading
                ? Center(
                    child: Text('Nothing here yet.', style: TextStyle(color: S.faint)),
                  )
                : ListView.separated(
                    padding: const EdgeInsets.fromLTRB(14, 0, 14, 24),
                    itemCount: shown.length,
                    separatorBuilder: (_, _) => Divider(height: 1, color: S.line),
                    itemBuilder: (c, i) {
                      final parts = shown[i].split('\t');
                      if (widget.kind == 'ops' && parts.length >= 3) {
                        final bad = parts[1].contains('ailed') || parts[1].startsWith('Not');
                        return Padding(
                          padding: const EdgeInsets.symmetric(vertical: 9),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Row(
                                children: [
                                  Text(
                                    parts[1],
                                    style: TextStyle(color: bad ? Look.danger : S.text, fontWeight: FontWeight.w800, fontSize: 13.5),
                                  ),
                                  const Spacer(),
                                  Text(parts[0], style: TextStyle(color: S.faint, fontSize: 11.5)),
                                ],
                              ),
                              const SizedBox(height: 2),
                              SelectableText(parts.sublist(2).join('\n'), style: TextStyle(color: S.sec, fontSize: 12.5, height: 1.35)),
                            ],
                          ),
                        );
                      }
                      final bad = shown[i].contains('ERROR') || shown[i].contains('[error]');
                      final warn = shown[i].contains('WARN') || shown[i].contains('[warn]');
                      return Padding(
                        padding: const EdgeInsets.symmetric(vertical: 7),
                        child: SelectableText(
                          shown[i],
                          style: TextStyle(
                            color: bad
                                ? Look.danger
                                : warn
                                ? Look.warn
                                : S.sec,
                            fontSize: 12.5,
                            fontFamily: 'JetBrains Mono',
                            height: 1.35,
                          ),
                        ),
                      );
                    },
                  ),
          ),
        ],
      ),
    );
  }
}

/// Picks any folder on the PC (for Kestrel's folder).
Future<String?> pickPcFolder(BuildContext context, Api api, String start, {required String title, required String action}) => showModalBottomSheet<String>(
  useRootNavigator: true,
  context: context,
  isScrollControlled: true,
  useSafeArea: true,
  builder: (c) => _FolderPicker(api: api, start: start, title: title, action: action),
);

class _FolderPicker extends StatefulWidget {
  const _FolderPicker({required this.api, required this.start, required this.title, required this.action});
  final Api api;
  final String start, title, action;
  @override
  State<_FolderPicker> createState() => _FolderPickerState();
}

class _FolderPickerState extends State<_FolderPicker> {
  BrowseResult? _b;
  String? _error;

  @override
  void initState() {
    super.initState();
    _open(widget.start);
  }

  Future<void> _open(String p) async {
    try {
      final b = await widget.api.browse(p);
      if (mounted) setState(() => _b = b);
    } on ApiError catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final b = _b;
    return SizedBox(
      height: MediaQuery.sizeOf(context).height * 0.85,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(20, 0, 20, 4),
            child: Text(
              widget.title,
              style: TextStyle(color: S.text, fontSize: 20, fontWeight: FontWeight.w800),
            ),
          ),
          Padding(
            padding: const EdgeInsets.fromLTRB(20, 0, 20, 8),
            child: Text(b == null || b.path.isEmpty ? 'This PC' : b.path, style: TextStyle(color: S.faint, fontSize: 12.5)),
          ),
          if (b?.parent != null)
            ListTile(
              leading: Icon(Icons.arrow_upward_rounded, color: S.sec),
              title: const Text('Up'),
              onTap: () => _open(b!.parent!),
            ),
          if (_error != null)
            Padding(
              padding: const EdgeInsets.all(16),
              child: Text(_error!, style: const TextStyle(color: Look.danger)),
            ),
          Expanded(
            child: b == null
                ? const Center(child: CircularProgressIndicator())
                : ListView(
                    children: [
                      for (final f in b.folders)
                        ListTile(
                          leading: Icon(f.kind == 'drive' ? Icons.storage_rounded : Icons.folder_rounded, color: f.kind == 'folder' ? L.accent : S.sec),
                          title: Text(f.name),
                          trailing: Icon(Icons.chevron_right_rounded, color: S.faint),
                          onTap: () => _open(f.path),
                        ),
                    ],
                  ),
          ),
          SafeArea(
            top: false,
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: GradButton(label: widget.action, onTap: b == null || b.path.isEmpty ? null : () => Navigator.pop(context, b.path), expand: true),
            ),
          ),
        ],
      ),
    );
  }
}
