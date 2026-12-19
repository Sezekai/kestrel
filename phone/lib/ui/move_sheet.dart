import 'dart:async';

import 'package:material_ui/material_ui.dart';

import '../core/api.dart';
import '../core/conn.dart';
import '../core/models.dart';
import '../core/place.dart';
import 'look.dart';
import 'widgets.dart';

/// Move to… and Copy to…: send the selected files to any folder on the PC. Pinned and recent folders come first (the same
/// lists as on the PC), typing finds any folder under Kestrel's folder by name (or takes a pasted path), and Browse goes
/// through every drive. A new folder can be made on the way.
Future<void> showMoveSheet(BuildContext context, PlaceModel m, List<FileItem> files, bool move) => showModalBottomSheet<void>(
  useRootNavigator: true,
  context: context,
  isScrollControlled: true,
  useSafeArea: true,
  showDragHandle: false,
  builder: (c) => _MoveSheet(m: m, files: files, move: move),
);

class _MoveSheet extends StatefulWidget {
  const _MoveSheet({required this.m, required this.files, required this.move});
  final PlaceModel m;
  final List<FileItem> files;
  final bool move;

  @override
  State<_MoveSheet> createState() => _MoveSheetState();
}

class _MoveSheetState extends State<_MoveSheet> {
  late bool _move = widget.move;
  final _q = TextEditingController();
  Timer? _debounce;
  String? _dest;
  bool _busy = false;

  // browsing the PC: null when not browsing
  BrowseResult? _browse;
  bool _browseLoading = false;
  List<PcPlace> _rootFolders = [];
  List<String> _found = [];
  String? _error;

  Api get api => widget.m.api;
  List<String> get pinned => Conn.I.state?.pinned ?? const [];
  List<String> get recent => (Conn.I.state?.recent ?? const []).where((r) => !_isPinned(r)).toList();
  bool _isPinned(String p) => pinned.any((x) => _same(x, p));
  static bool _same(String a, String b) => _trim(a).toLowerCase() == _trim(b).toLowerCase();
  static String _trim(String p) => p.length > 3 ? p.replaceAll(RegExp(r'\\+$'), '') : p;
  static String nameOf(String p) {
    final t = _trim(p);
    final i = t.lastIndexOf('\\');
    return i >= 0 && i < t.length - 1 ? t.substring(i + 1) : t;
  }

  @override
  void initState() {
    super.initState();
    _loadRoot();
  }

  @override
  void dispose() {
    _q.dispose();
    _debounce?.cancel();
    super.dispose();
  }

  Future<void> _loadRoot() async {
    final root = Conn.I.state?.root ?? '';
    if (root.isEmpty) return;
    try {
      final b = await api.browse(root);
      if (mounted) setState(() => _rootFolders = b.folders);
    } catch (_) {}
  }

  Future<void> _open(String path) async {
    setState(() {
      _browseLoading = true;
      _error = null;
    });
    try {
      final b = await api.browse(path);
      if (!mounted) return;
      setState(() {
        _browse = b;
        if (b.path.isNotEmpty && b.exists) _dest = b.path;
        if (b.problem != null) _error = b.problem;
      });
    } on ApiError catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _browseLoading = false);
    }
  }

  void _search(String v) {
    _debounce?.cancel();
    _debounce = Timer(const Duration(milliseconds: 300), () async {
      final t = v.trim().replaceAll('"', '');
      if (RegExp(r'^[a-zA-Z]:[\\/]').hasMatch(t)) {
        // a pasted path: browse it
        await _open(t.replaceAll('/', '\\'));
        return;
      }
      if (t.isEmpty) {
        setState(() => _found = []);
        return;
      }
      try {
        final f = await api.findFolders(t);
        if (mounted && _q.text.trim() == t) setState(() => _found = f);
      } catch (_) {}
    });
    setState(() {});
  }

  Future<void> _pin(String path) async {
    try {
      await api.pin(path, !_isPinned(path));
      await Conn.I.check();
      if (mounted) setState(() {});
    } on ApiError catch (e) {
      if (mounted) toast(context, e.message, error: true);
    }
  }

  Future<void> _newFolder() async {
    final parent = _browse?.path ?? _dest;
    if (parent == null || parent.isEmpty) return;
    final name = await askText(
      context,
      'New folder',
      'New folder',
      'Make it',
      note: 'Inside ${nameOf(parent)}. The files then go into it.',
      check: nameProblem,
    );
    if (name == null) return;
    try {
      final r = await api.newFolder(parent, name);
      if (!r.ok) {
        if (mounted) toast(context, r.message, error: true);
        return;
      }
      await _open(r.message);
    } on ApiError catch (e) {
      if (mounted) toast(context, e.message, error: true);
    }
  }

  Future<void> _go() async {
    final dest = _dest;
    if (dest == null) return;
    setState(() => _busy = true);
    try {
      final ids = widget.files.map((f) => f.id).toList();
      final check = await api.transferCheck(ids, dest);
      if (!mounted) return;
      if (check.problem != null) {
        toast(context, check.problem!, error: true);
        return;
      }
      if (_move && check.same == ids.length) {
        toast(context, ids.length == 1 ? 'It\'s in that folder already.' : 'They\'re all in that folder already.');
        return;
      }
      var clash = 'keepBoth';
      if (check.clashes.isNotEmpty) {
        final pick = await _askClash(check.clashes);
        if (pick == null) return;
        clash = pick;
      }
      final r = await widget.m.transfer(widget.files, dest, _move, clash);
      if (!mounted) return;
      Navigator.pop(context);
      toast(context, r.message, error: !r.ok);
      unawaited(Conn.I.check());
    } on ApiError catch (e) {
      if (mounted) toast(context, e.message, error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<String?> _askClash(List<String> names) => showDialog<String>(
    context: context,
    builder: (c) => AlertDialog(
      title: Text(
        names.length == 1 ? '${names.first} is already there' : '${thousands(names.length)} names are already in use there',
        style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 18),
      ),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (names.length > 1)
            Text(
              names.take(4).join('\n') + (names.length > 4 ? '\n…and ${names.length - 4} more' : ''),
              style: TextStyle(color: S.faint, fontSize: 12.5, height: 1.4),
            ),
          const SizedBox(height: 10),
          Text(
            'Keep both adds a number to the new one\'s name. Replace sends the one that\'s there to the Recycle Bin first.',
            style: TextStyle(color: S.sec, height: 1.4),
          ),
        ],
      ),
      actionsOverflowDirection: VerticalDirection.up,
      actionsOverflowButtonSpacing: 4,
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(c),
          child: Text('Cancel', style: TextStyle(color: S.sec)),
        ),
        TextButton(
          onPressed: () => Navigator.pop(c, 'skip'),
          child: Text('Skip those', style: TextStyle(color: S.text)),
        ),
        TextButton(
          onPressed: () => Navigator.pop(c, 'replace'),
          child: const Text('Replace', style: TextStyle(color: Look.danger)),
        ),
        FilledButton(
          style: FilledButton.styleFrom(backgroundColor: L.accent, foregroundColor: L.onAccent),
          onPressed: () => Navigator.pop(c, 'keepBoth'),
          child: const Text('Keep both', style: TextStyle(fontWeight: FontWeight.w800)),
        ),
      ],
    ),
  );

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final n = widget.files.length;
    final h = MediaQuery.sizeOf(context).height;
    return ListenableBuilder(
      listenable: Conn.I,
      builder: (context, _) => SizedBox(
        height: h * 0.9,
        child: Column(
          children: [
            const SizedBox(height: 10),
            Container(
              width: 36,
              height: 4,
              decoration: BoxDecoration(color: S.line2, borderRadius: BorderRadius.circular(2)),
            ),
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 14, 12, 4),
              child: Row(
                children: [
                  Expanded(
                    child: Text(
                      '${_move ? 'Move' : 'Copy'} ${count(n, 'file', 'files')} to…',
                      style: TextStyle(color: S.text, fontSize: 20, fontWeight: FontWeight.w800),
                    ),
                  ),
                  SegmentedButton<bool>(
                    segments: const [
                      ButtonSegment(value: true, label: Text('Move')),
                      ButtonSegment(value: false, label: Text('Copy')),
                    ],
                    selected: {_move},
                    showSelectedIcon: false,
                    style: SegmentedButton.styleFrom(
                      selectedBackgroundColor: L.tint(0.3, S.panel),
                      selectedForegroundColor: S.text,
                      foregroundColor: S.sec,
                      side: BorderSide(color: S.line2),
                      visualDensity: VisualDensity.compact,
                    ),
                    onSelectionChanged: (v) => setState(() => _move = v.first),
                  ),
                ],
              ),
            ),
            if (_move)
              Container(
                alignment: Alignment.centerLeft,
                padding: const EdgeInsets.fromLTRB(20, 2, 20, 0),
                child: Text('Moved files lose this folder\'s tags; their level stays.', style: TextStyle(color: S.faint, fontSize: 12.5)),
              ),
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 12, 16, 6),
              child: TextField(
                controller: _q,
                onChanged: _search,
                decoration: InputDecoration(
                  hintText: 'Find a folder, or paste a path',
                  prefixIcon: Icon(Icons.search_rounded, color: S.faint),
                  suffixIcon: _q.text.isEmpty
                      ? null
                      : IconButton(
                          icon: Icon(Icons.close_rounded, color: S.sec),
                          onPressed: () {
                            _q.clear();
                            _search('');
                          },
                        ),
                ),
              ),
            ),
            Expanded(child: _browse != null ? _browser() : _home()),
            _footer(n),
          ],
        ),
      ),
    );
  }

  Widget _row(String path, {String? title, IconData icon = Icons.folder_rounded, bool canBrowse = true, String? subtitle}) {
    final chosen = _dest != null && _same(_dest!, path);
    return Material(
      color: chosen ? L.tint(0.16, S.panel) : Colors.transparent,
      child: InkWell(
        onTap: () => setState(() => _dest = path),
        onLongPress: () => _pin(path),
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 9, 6, 9),
          child: Row(
            children: [
              Icon(chosen ? Icons.check_circle_rounded : icon, color: chosen ? L.accent : S.sec, size: 24),
              const SizedBox(width: 14),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      title ?? nameOf(path),
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(color: S.text, fontWeight: FontWeight.w700, fontSize: 15),
                    ),
                    Text(
                      subtitle ?? path,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(color: S.faint, fontSize: 12),
                    ),
                  ],
                ),
              ),
              IconButton(
                tooltip: _isPinned(path) ? 'Unpin' : 'Pin',
                icon: Icon(_isPinned(path) ? Icons.push_pin_rounded : Icons.push_pin_outlined, size: 20, color: _isPinned(path) ? L.accent : S.faint),
                onPressed: () => _pin(path),
              ),
              if (canBrowse)
                IconButton(
                  tooltip: 'Open',
                  icon: Icon(Icons.chevron_right_rounded, color: S.sec),
                  onPressed: () => _open(path),
                ),
            ],
          ),
        ),
      ),
    );
  }

  Widget _home() {
    final q = _q.text.trim().toLowerCase();
    final pins = pinned.where((p) => q.isEmpty || p.toLowerCase().contains(q)).toList();
    final rec = recent.where((p) => q.isEmpty || p.toLowerCase().contains(q)).toList();
    final root = Conn.I.state?.root ?? '';
    return ListView(
      padding: EdgeInsets.zero,
      children: [
        if (pins.isNotEmpty) ...[const Head('Pinned', top: 10), for (final p in pins) _row(p, icon: Icons.push_pin_rounded)],
        if (rec.isNotEmpty) ...[const Head('Recent', top: 10), for (final p in rec) _row(p, icon: Icons.history_rounded)],
        if (q.isNotEmpty) ...[
          Head(_found.isEmpty ? 'No folder under ${nameOf(root)} has "${_q.text.trim()}" in its name' : 'In ${nameOf(root)}', top: 10),
          for (final p in _found) _row(p),
        ] else ...[
          if (root.isNotEmpty) ...[
            Head('In ${nameOf(root)}', top: 10),
            for (final f in _rootFolders) _row(f.path),
            _row(root, title: '${nameOf(root)} itself'),
          ],
          const Head('Anywhere on the PC', top: 10),
          ListTile(
            leading: Icon(Icons.computer_rounded, color: S.sec),
            title: const Text('Browse the PC', style: TextStyle(fontWeight: FontWeight.w700)),
            subtitle: Text('Drives, Pictures, Downloads, Desktop…', style: TextStyle(color: S.faint, fontSize: 12)),
            trailing: Icon(Icons.chevron_right_rounded, color: S.sec),
            onTap: () => _open(''),
          ),
          Padding(
            padding: const EdgeInsets.fromLTRB(20, 10, 20, 20),
            child: Text(
              'Tip: long-press a folder (or tap its pin) to pin it. Pinned folders come first here and on the PC.',
              style: TextStyle(color: S.faint, fontSize: 12.5, height: 1.35),
            ),
          ),
        ],
      ],
    );
  }

  Widget _browser() {
    final b = _browse!;
    final parts = <(String, String)>[('This PC', '')];
    if (b.path.isNotEmpty) {
      final segs = b.path.split('\\').where((s) => s.isNotEmpty).toList();
      var acc = '';
      for (var i = 0; i < segs.length; i++) {
        acc = i == 0 ? '${segs[0]}\\' : (acc.endsWith('\\') ? '$acc${segs[i]}' : '$acc\\${segs[i]}');
        parts.add((segs[i], acc));
      }
    }
    return Column(
      children: [
        SizedBox(
          height: 44,
          child: ListView(
            scrollDirection: Axis.horizontal,
            reverse: true,
            padding: const EdgeInsets.symmetric(horizontal: 10),
            children: [
              for (var i = parts.length - 1; i >= 0; i--)
                Row(
                  children: [
                    if (i > 0) Icon(Icons.chevron_right_rounded, size: 18, color: S.faint),
                    TextButton(
                      onPressed: i == parts.length - 1 ? null : () => _open(parts[i].$2),
                      child: Text(
                        parts[i].$1,
                        style: TextStyle(color: i == parts.length - 1 ? S.text : L.accent, fontWeight: FontWeight.w700),
                      ),
                    ),
                  ],
                ),
            ],
          ),
        ),
        Row(
          children: [
            TextButton.icon(
              onPressed: () => setState(() {
                _browse = null;
                _error = null;
              }),
              icon: Icon(Icons.arrow_back_rounded, size: 18, color: S.sec),
              label: Text('Pinned and recent', style: TextStyle(color: S.sec)),
            ),
            const Spacer(),
            if (b.path.isNotEmpty)
              TextButton.icon(
                onPressed: _newFolder,
                icon: Icon(Icons.create_new_folder_outlined, size: 18, color: L.accent),
                label: Text(
                  'New folder',
                  style: TextStyle(color: L.accent, fontWeight: FontWeight.w700),
                ),
              ),
            const SizedBox(width: 8),
          ],
        ),
        if (_browseLoading) LinearProgressIndicator(minHeight: 2, color: L.accent, backgroundColor: Colors.transparent),
        if (_error != null)
          Padding(
            padding: const EdgeInsets.all(12),
            child: Text(_error!, style: const TextStyle(color: Look.danger)),
          ),
        Expanded(
          child: b.folders.isEmpty
              ? Center(
                  child: Text(
                    b.path.isEmpty ? 'Nothing found on the PC.' : 'No folders in here. ${_move ? 'Move' : 'Copy'} here, or make a new one.',
                    style: TextStyle(color: S.faint),
                    textAlign: TextAlign.center,
                  ),
                )
              : ListView.builder(
                  itemCount: b.folders.length,
                  itemBuilder: (c, i) {
                    final f = b.folders[i];
                    final icon = switch (f.kind) {
                      'drive' => Icons.storage_rounded,
                      'place' => Icons.star_outline_rounded,
                      _ => Icons.folder_rounded,
                    };
                    return Material(
                      color: Colors.transparent,
                      child: InkWell(
                        onTap: () => _open(f.path),
                        onLongPress: () => _pin(f.path),
                        child: Padding(
                          padding: const EdgeInsets.fromLTRB(16, 11, 10, 11),
                          child: Row(
                            children: [
                              Icon(icon, color: f.kind == 'folder' ? L.accent.withValues(alpha: 0.85) : S.sec),
                              const SizedBox(width: 14),
                              Expanded(
                                child: Column(
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Text(
                                      f.name,
                                      maxLines: 1,
                                      overflow: TextOverflow.ellipsis,
                                      style: TextStyle(color: S.text, fontWeight: FontWeight.w600, fontSize: 15),
                                    ),
                                    if (f.kind != 'folder') Text(f.path, style: TextStyle(color: S.faint, fontSize: 12)),
                                  ],
                                ),
                              ),
                              if (_isPinned(f.path)) Icon(Icons.push_pin_rounded, size: 16, color: L.accent),
                              Icon(Icons.chevron_right_rounded, color: S.faint),
                            ],
                          ),
                        ),
                      ),
                    );
                  },
                ),
        ),
      ],
    );
  }

  Widget _footer(int n) {
    final dest = _dest;
    return Material(
      color: S.panel,
      child: SafeArea(
        top: false,
        child: Container(
          decoration: BoxDecoration(
            border: Border(top: BorderSide(color: S.line)),
          ),
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 12),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                dest ?? 'Choose a folder',
                maxLines: 2,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(color: dest == null ? S.faint : S.sec, fontSize: 12.5),
              ),
              const SizedBox(height: 10),
              GradButton(
                label: dest == null ? (_move ? 'Move here' : 'Copy here') : '${_move ? 'Move' : 'Copy'} ${n == 1 ? 'it' : 'them'} to ${nameOf(dest)}',
                icon: _move ? Icons.drive_file_move_outline : Icons.file_copy_outlined,
                onTap: dest == null ? null : _go,
                busy: _busy,
                expand: true,
              ),
            ],
          ),
        ),
      ),
    );
  }
}
