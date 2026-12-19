import 'dart:async';
import 'dart:math' as math;

import 'package:flutter/services.dart';
import 'package:flutter_staggered_grid_view/flutter_staggered_grid_view.dart';
import 'package:material_ui/material_ui.dart';

import '../core/api.dart';
import '../core/conn.dart';
import '../core/models.dart';
import '../core/place.dart';
import '../core/prefs.dart';
import 'grid.dart';
import 'look.dart';
import 'move_sheet.dart';
import 'query_sheets.dart';
import 'shell.dart';
import 'tags_sheet.dart';
import 'viewer_page.dart';
import 'widgets.dart';

/// A folder (or All): its folders, then its files in a masonry, rows or square grid. Long-press selects (keep the finger
/// down and drag to select a run); the bar at the bottom puts General / NSFW / Very and the folder's tags on the selected
/// files, and holds Move to, Copy to and Delete.
class PlacePage extends StatefulWidget {
  const PlacePage({super.key, required this.section, this.folder = '', this.isRoot = false});
  final String section;
  final String folder;
  final bool isRoot;

  @override
  State<PlacePage> createState() => PlacePageState();
}

class PlacePageState extends State<PlacePage> with RouteAware {
  late final PlaceModel m = PlaceModel(widget.section, widget.folder);
  final _scroll = ScrollController();
  final _registry = TileRegistry();
  bool _stale = false;
  bool _searching = false;
  final _search = TextEditingController();
  Timer? _searchDebounce;

  // dragging a selection
  int? _dragAnchor;
  Set<int> _dragBefore = {};
  bool _dragOn = true;
  Timer? _autoScroll;
  Offset? _lastDrag;

  // videos playing in the grid (Settings → Grid), picked once scrolling stops
  final _playing = ValueNotifier<Set<int>>({});
  Timer? _settleTimer;

  void _scrolled() {
    if (!Prefs.gridVideos) return;
    if (_playing.value.isNotEmpty) _playing.value = {};
    _settleTimer?.cancel();
    _settleTimer = Timer(const Duration(milliseconds: 450), _pickVideos);
  }

  void _pickVideos() {
    if (!mounted || !Prefs.gridVideos || !(ModalRoute.of(context)?.isCurrent ?? false)) return;
    final size = MediaQuery.sizeOf(context);
    final screen = Rect.fromLTWH(0, 80, size.width, size.height - 220);
    final ids = <int>{};
    for (final i in _registry.onScreen(screen)) {
      if (i >= m.files.length) continue;
      final f = m.files[i];
      if (f.isVideo && f.playsOnPhone) ids.add(f.id);
      if (ids.length == 2) break;
    }
    _playing.value = ids;
  }

  // pinching the grid
  final Map<int, Offset> _pointers = {};
  double? _pinchStart;
  double _tileAtStart = 128;

  @override
  void initState() {
    super.initState();
    m.addListener(_changed);
    Conn.I.changes.addListener(_pcChanged);
    WidgetsBinding.instance.addPostFrameCallback((_) => m.load().then((_) => _scrolled()));
    _scroll.addListener(_scrolled);
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    final r = ModalRoute.of(context);
    if (r is PageRoute) routeObservers[widget.section]?.subscribe(this, r);
  }

  @override
  void dispose() {
    routeObservers[widget.section]?.unsubscribe(this);
    m.removeListener(_changed);
    Conn.I.changes.removeListener(_pcChanged);
    if (m.selecting) Shell.selecting.value = false;
    m.dispose();
    _scroll.dispose();
    _search.dispose();
    _autoScroll?.cancel();
    _searchDebounce?.cancel();
    _settleTimer?.cancel();
    _playing.dispose();
    super.dispose();
  }

  void _changed() {
    if (!mounted) return;
    final isCurrent = ModalRoute.of(context)?.isCurrent ?? true;
    if (isCurrent && Shell.visibleTab.value == (widget.section == 'All' ? 1 : 0)) Shell.selecting.value = m.selecting;
    setState(() {});
  }

  /// Something changed on the PC (or from this phone): reload now if this page is showing, else when it shows again.
  void _pcChanged() {
    if (!mounted) return;
    if (ModalRoute.of(context)?.isCurrent ?? true) {
      unawaited(m.load(quiet: true));
    } else {
      _stale = true;
    }
  }

  @override
  void didPushNext() => _playing.value = {};

  @override
  void didPopNext() {
    Shell.selecting.value = m.selecting;
    if (_stale) {
      _stale = false;
      unawaited(m.load(quiet: true));
    }
    _scrolled();
  }

  void reloadIfStale() => didPopNext();

  void _haptic() {
    if (Prefs.haptics) HapticFeedback.selectionClick();
  }

  // ---- opening things ----

  void _openFolder(FolderItem f) {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => PlacePage(section: 'Folders', folder: f.path),
      ),
    );
  }

  void _openFile(int index) {
    _playing.value = {};
    Navigator.of(context, rootNavigator: true).push(
      PageRouteBuilder<void>(
        opaque: false,
        transitionDuration: const Duration(milliseconds: 220),
        reverseTransitionDuration: const Duration(milliseconds: 180),
        pageBuilder: (_, a, b) => ViewerPage(model: m, start: index),
        transitionsBuilder: (_, a, b, child) => FadeTransition(
          opacity: CurvedAnimation(parent: a, curve: Curves.easeOut),
          child: child,
        ),
      ),
    );
  }

  void _onTileTap(int index) {
    if (m.selecting) {
      _haptic();
      m.toggle(m.files[index].id);
    } else {
      _openFile(index);
    }
  }

  // ---- long-press, then drag to select a run ----

  void _onLongPress(int index) {
    _haptic();
    final id = m.files[index].id;
    _dragOn = !m.selected.contains(id);
    _dragBefore = Set.of(m.selected);
    _dragAnchor = index;
    if (_dragOn) {
      m.selected.add(id);
    } else {
      m.selected.remove(id);
    }
    _changed();
  }

  void _onDragTo(Offset global) {
    if (_dragAnchor == null) return;
    _lastDrag = global;
    final i = _registry.indexAt(global);
    if (i != null) _applyRange(i);
    // near the top or bottom edge: scroll so the run can go on
    final h = MediaQuery.sizeOf(context).height;
    final edge = global.dy < 140
        ? -1
        : global.dy > h - 190
        ? 1
        : 0;
    if (edge != 0) {
      _autoScroll ??= Timer.periodic(const Duration(milliseconds: 16), (_) {
        if (!_scroll.hasClients || _lastDrag == null) return;
        final dy = _lastDrag!.dy < 140
            ? -14.0
            : _lastDrag!.dy > h - 190
            ? 14.0
            : 0.0;
        if (dy == 0) return;
        _scroll.jumpTo((_scroll.offset + dy).clamp(0, _scroll.position.maxScrollExtent));
        final j = _registry.indexAt(_lastDrag!);
        if (j != null) _applyRange(j);
      });
    } else {
      _autoScroll?.cancel();
      _autoScroll = null;
    }
  }

  int _lastRangeEnd = -1;
  void _applyRange(int to) {
    if (to == _lastRangeEnd) return;
    _lastRangeEnd = to;
    final a = math.min(_dragAnchor!, to), b = math.max(_dragAnchor!, to);
    m.selected
      ..clear()
      ..addAll(_dragBefore);
    for (var k = a; k <= b && k < m.files.length; k++) {
      if (_dragOn) {
        m.selected.add(m.files[k].id);
      } else {
        m.selected.remove(m.files[k].id);
      }
    }
    _haptic();
    _changed();
  }

  void _onDragEnd() {
    _dragAnchor = null;
    _lastRangeEnd = -1;
    _autoScroll?.cancel();
    _autoScroll = null;
    _lastDrag = null;
  }

  // ---- pinch to change the tile size ----

  void _pointerDown(PointerDownEvent e) {
    _pointers[e.pointer] = e.position;
    if (_pointers.length == 2) {
      final p = _pointers.values.toList();
      _pinchStart = (p[0] - p[1]).distance;
      _tileAtStart = Prefs.tileWidth;
    }
  }

  void _pointerMove(PointerMoveEvent e) {
    if (!_pointers.containsKey(e.pointer)) return;
    _pointers[e.pointer] = e.position;
    if (_pointers.length != 2 || _pinchStart == null || _pinchStart! < 20) return;
    final p = _pointers.values.toList();
    final ratio = (p[0] - p[1]).distance / _pinchStart!;
    final width = MediaQuery.sizeOf(context).width;
    final startCols = math.max(1, (width / _tileAtStart).round());
    final cols = (startCols / ratio).round().clamp(1, 10);
    final next = width / cols;
    if ((next - Prefs.tileWidth).abs() > 1) {
      Prefs.tileWidth = next;
      _haptic();
      setState(() {});
    }
  }

  void _pointerUp(PointerEvent e) {
    _pointers.remove(e.pointer);
    if (_pointers.length < 2) _pinchStart = null;
  }

  // ---- actions on the selected files ----

  Future<void> _level(int l, [List<FileItem>? on]) async {
    final files = on ?? m.selectedFiles;
    _haptic();
    final err = await m.toggleLevel(l, files);
    if (err != null && mounted) toast(context, err, error: !err.startsWith('Select'));
  }

  Future<void> _tag(Tag t, [List<FileItem>? on]) async {
    final files = on ?? m.selectedFiles;
    _haptic();
    final err = await m.toggleTag(t, files);
    if (err != null && mounted) toast(context, err, error: !err.startsWith('Select'));
  }

  Future<void> _delete() async {
    final files = m.selectedFiles;
    if (files.isEmpty) return;
    if (Prefs.askDelete && !await confirm(context, 'Delete ${count(files.length, 'file', 'files')}?', 'They go to the Recycle Bin on the PC.', 'Delete')) {
      return;
    }
    final r = await m.delete(files);
    if (mounted)
      toast(
        context,
        r.ok
            ? (files.length == 1 ? 'Sent ${files.first.name} to the Recycle Bin.' : 'Sent ${count(files.length, 'file', 'files')} to the Recycle Bin.')
            : r.message,
        error: !r.ok,
      );
  }

  Future<void> _move(bool move) async {
    final files = m.selectedFiles;
    if (files.isEmpty) return;
    await showMoveSheet(context, m, files, move);
  }

  Future<void> _rename() async {
    final files = m.selectedFiles;
    if (files.length != 1) return;
    final f = files.first;
    final name = await askText(context, 'Rename', f.name, 'Rename', note: 'It keeps its level and tags.', selectStem: true, check: nameProblem);
    if (name == null || name == f.name) return;
    final r = await m.rename(f, name);
    if (mounted) toast(context, r.message, error: !r.ok);
  }

  Future<void> _openOnPc() async {
    final files = m.selectedFiles;
    if (files.length != 1) return;
    try {
      final r = await m.api.openOnPc(files.first.id);
      if (mounted) toast(context, r.message, error: !r.ok);
    } on ApiError catch (e) {
      if (mounted) toast(context, e.message, error: true);
    }
  }

  // ---- folders ----

  Future<void> _newFolder() async {
    final parent = m.listing?.folder ?? m.folder;
    if (m.isAll || parent.isEmpty) return;
    final name = await askText(context, 'New folder', 'New folder', 'Make it', note: 'Inside ${m.listing?.name ?? 'this folder'}.', check: nameProblem);
    if (name == null) return;
    try {
      final r = await m.api.newFolder(parent, name);
      if (mounted) toast(context, r.ok ? 'Made $name.' : r.message, error: !r.ok);
      await m.load(quiet: true);
    } on ApiError catch (e) {
      if (mounted) toast(context, e.message, error: true);
    }
  }

  Future<void> _folderMenu(FolderItem f) async {
    _haptic();
    final pick = await showModalBottomSheet<String>(
      useRootNavigator: true,
      context: context,
      builder: (c) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            ListTile(
              title: Text(f.name, style: const TextStyle(fontWeight: FontWeight.w800)),
              subtitle: Text(f.path, style: TextStyle(color: S.faint, fontSize: 12)),
            ),
            ListTile(leading: const Icon(Icons.folder_open_rounded), title: const Text('Open'), onTap: () => Navigator.pop(c, 'open')),
            ListTile(leading: const Icon(Icons.drive_file_rename_outline_rounded), title: const Text('Rename'), onTap: () => Navigator.pop(c, 'rename')),
            ListTile(
              leading: Icon(Icons.push_pin_outlined, color: S.sec),
              title: Text((Conn.I.state?.pinned ?? []).any((p) => p.toLowerCase() == f.path.toLowerCase()) ? 'Unpin from Move to' : 'Pin for Move to'),
              onTap: () => Navigator.pop(c, 'pin'),
            ),
            ListTile(
              leading: const Icon(Icons.delete_outline_rounded, color: Look.danger),
              title: const Text('Send to the Recycle Bin', style: TextStyle(color: Look.danger)),
              onTap: () => Navigator.pop(c, 'delete'),
            ),
            const SizedBox(height: 8),
          ],
        ),
      ),
    );
    if (!mounted || pick == null) return;
    try {
      switch (pick) {
        case 'open':
          _openFolder(f);
        case 'rename':
          final name = await askText(context, 'Rename folder', f.name, 'Rename', note: 'Its tags, and its files\' tags, go with it.', check: nameProblem);
          if (name == null || name == f.name) return;
          final r = await m.api.renameFolder(f.path, name);
          if (mounted) toast(context, r.ok ? 'Renamed to $name.' : r.message, error: !r.ok);
        case 'pin':
          final pinned = (Conn.I.state?.pinned ?? []).any((p) => p.toLowerCase() == f.path.toLowerCase());
          final r = await m.api.pin(f.path, !pinned);
          await Conn.I.check();
          if (mounted) toast(context, r.message, error: !r.ok);
        case 'delete':
          if (!await confirm(
            context,
            'Send ${f.name} to the Recycle Bin?',
            'The folder and everything in it (${count(f.files, 'picture or video', 'pictures and videos')}, ${sizeText(f.size)}) go to the Recycle Bin on the PC. Its tags are forgotten.',
            'Delete folder',
          )) {
            return;
          }
          final r = await m.api.deleteFolder(f.path);
          if (mounted) toast(context, r.message, error: !r.ok);
      }
      await m.load(quiet: true);
    } on ApiError catch (e) {
      if (mounted) toast(context, e.message, error: true);
    }
  }

  // ---- the page ----

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final l = m.listing;
    return PopScope(
      canPop: !m.selecting && !_searching,
      onPopInvokedWithResult: (didPop, _) {
        if (didPop) return;
        if (m.selecting) {
          m.clearSelection();
        } else if (_searching) {
          _closeSearch();
        }
      },
      child: Scaffold(
        backgroundColor: S.ground,
        body: Listener(
          onPointerDown: _pointerDown,
          onPointerMove: _pointerMove,
          onPointerUp: _pointerUp,
          onPointerCancel: _pointerUp,
          child: RefreshIndicator(
            color: L.accent,
            backgroundColor: S.panel,
            onRefresh: () => m.load(quiet: true),
            child: CustomScrollView(
              controller: _scroll,
              physics: const AlwaysScrollableScrollPhysics(),
              slivers: [
                _appBar(l),
                const SliverToBoxAdapter(child: PcActivity()),
                SliverToBoxAdapter(child: _chips()),
                ..._body(l),
                SliverToBoxAdapter(child: SizedBox(height: 24 + MediaQuery.paddingOf(context).bottom)),
              ],
            ),
          ),
        ),
        bottomNavigationBar: l == null || (l.total == 0 && l.tags.isEmpty) ? null : _bottom(l),
      ),
    );
  }

  Widget _appBar(Listing? l) {
    final sel = m.selecting;
    final title = widget.section == 'All' ? 'All' : (l?.name ?? (widget.folder.isEmpty ? 'Folders' : widget.folder.split('\\').last));
    final crumbs = l?.crumbs ?? const <Crumb>[];
    final q = m.query;
    final filters = q.chips((_) => '').length;
    if (sel) {
      return SliverAppBar(
        pinned: true,
        backgroundColor: S.ground,
        leading: IconButton(icon: const Icon(Icons.close_rounded), onPressed: m.clearSelection, tooltip: 'Clear the selection'),
        title: Text('${thousands(m.selected.length)} selected', style: const TextStyle(fontWeight: FontWeight.w800)),
        actions: [
          BarIcon(Icons.select_all_rounded, onTap: m.selectAll, tip: 'Select all'),
          PopupMenuButton<String>(
            icon: const Icon(Icons.more_vert_rounded),
            onSelected: (v) {
              switch (v) {
                case 'invert':
                  m.invertSelection();
                case 'rename':
                  _rename();
                case 'pc':
                  _openOnPc();
              }
            },
            itemBuilder: (c) => [
              const PopupMenuItem(value: 'invert', child: Text('Invert the selection')),
              PopupMenuItem(value: 'rename', enabled: m.selected.length == 1, child: const Text('Rename')),
              PopupMenuItem(value: 'pc', enabled: m.selected.length == 1, child: const Text('Open on the PC')),
            ],
          ),
        ],
      );
    }
    if (_searching) {
      return SliverAppBar(
        pinned: true,
        backgroundColor: S.ground,
        leading: IconButton(icon: const Icon(Icons.arrow_back_rounded), onPressed: _closeSearch),
        title: TextField(
          controller: _search,
          autofocus: true,
          textInputAction: TextInputAction.search,
          decoration: InputDecoration(
            hintText: 'Filter by name',
            filled: false,
            border: InputBorder.none,
            enabledBorder: InputBorder.none,
            focusedBorder: InputBorder.none,
            hintStyle: TextStyle(color: S.faint),
          ),
          style: TextStyle(color: S.text, fontSize: 17),
          onChanged: (v) {
            _searchDebounce?.cancel();
            _searchDebounce = Timer(const Duration(milliseconds: 350), () => m.setQuery(m.query.copy()..text = v));
          },
        ),
        actions: [
          if (_search.text.isNotEmpty)
            IconButton(
              icon: const Icon(Icons.close_rounded),
              onPressed: () {
                _search.clear();
                m.setQuery(m.query.copy()..text = '');
              },
            ),
        ],
      );
    }
    return SliverAppBar(
      floating: true,
      snap: true,
      backgroundColor: S.ground,
      titleSpacing: widget.isRoot ? 16 : 0,
      toolbarHeight: 60,
      title: GestureDetector(
        onTap: crumbs.length > 1 ? () => _crumbSheet(crumbs) : null,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              title,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 21),
            ),
            Text(
              widget.section == 'All'
                  ? 'Every file under ${Conn.I.state?.root.split('\\').last ?? 'Kestrel\'s folder'}'
                  : crumbs.length > 1
                  ? crumbs.take(crumbs.length - 1).map((c) => c.name).join('  ›  ')
                  : 'On ${Conn.I.pcName}',
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(fontSize: 12.5, color: S.faint, fontWeight: FontWeight.w500),
            ),
          ],
        ),
      ),
      actions: [
        BarIcon(
          Icons.search_rounded,
          onTap: () => setState(() {
            _searching = true;
            _search.text = q.text;
          }),
          tip: 'Filter by name',
          active: q.text.isNotEmpty,
        ),
        BarIcon(Icons.swap_vert_rounded, onTap: () => showSortSheet(context, m), tip: 'Sort', active: !q.sortIsDefault),
        BarIcon(Icons.filter_list_rounded, onTap: () => showFilterSheet(context, m), tip: 'Filters', active: filters > 0, badge: filters),
        PopupMenuButton<String>(
          icon: const Icon(Icons.more_vert_rounded),
          onSelected: _menu,
          itemBuilder: (c) => [
            _check('masonry', 'Masonry', Prefs.layout == 'masonry', Icons.dashboard_outlined),
            _check('rows', 'Rows', Prefs.layout == 'rows', Icons.view_stream_outlined),
            _check('grid', 'Square grid', Prefs.layout == 'grid', Icons.grid_view_rounded),
            const PopupMenuDivider(),
            const PopupMenuItem(
              value: 'tags',
              child: ListTile(dense: true, contentPadding: EdgeInsets.zero, leading: Icon(Icons.sell_outlined), title: Text('Tags')),
            ),
            const PopupMenuItem(
              value: 'select',
              child: ListTile(dense: true, contentPadding: EdgeInsets.zero, leading: Icon(Icons.checklist_rounded), title: Text('Select all')),
            ),
            if (!m.isAll)
              const PopupMenuItem(
                value: 'newfolder',
                child: ListTile(dense: true, contentPadding: EdgeInsets.zero, leading: Icon(Icons.create_new_folder_outlined), title: Text('New folder')),
              ),
            if (q.sort == 'Random')
              const PopupMenuItem(
                value: 'shuffle',
                child: ListTile(dense: true, contentPadding: EdgeInsets.zero, leading: Icon(Icons.shuffle_rounded), title: Text('Shuffle again')),
              ),
            const PopupMenuItem(
              value: 'rescan',
              child: ListTile(dense: true, contentPadding: EdgeInsets.zero, leading: Icon(Icons.refresh_rounded), title: Text('Look at the files again')),
            ),
          ],
        ),
        const SizedBox(width: 4),
      ],
    );
  }

  PopupMenuItem<String> _check(String v, String label, bool on, IconData icon) => PopupMenuItem(
    value: v,
    child: ListTile(
      dense: true,
      contentPadding: EdgeInsets.zero,
      leading: Icon(icon, color: on ? L.accent : null),
      title: Text(
        label,
        style: TextStyle(color: on ? L.accent : S.text, fontWeight: on ? FontWeight.w800 : FontWeight.w500),
      ),
      trailing: on ? Icon(Icons.check_rounded, color: L.accent) : null,
    ),
  );

  void _menu(String v) {
    switch (v) {
      case 'masonry' || 'rows' || 'grid':
        Prefs.layout = v;
        setState(() {});
      case 'tags':
        showTagsSheet(context, m);
      case 'select':
        m.selectAll();
      case 'newfolder':
        _newFolder();
      case 'shuffle':
        m.setQuery(m.query.copy()..seed = DateTime.now().millisecondsSinceEpoch % 100000);
      case 'rescan':
        m.api
            .rescan()
            .then((r) {
              if (mounted) toast(context, r.message);
            })
            .catchError((Object e) {
              if (mounted) toast(context, e.toString(), error: true);
            });
    }
  }

  void _closeSearch() {
    setState(() => _searching = false);
    FocusManager.instance.primaryFocus?.unfocus();
  }

  Future<void> _crumbSheet(List<Crumb> crumbs) async {
    final to = await showModalBottomSheet<int>(
      useRootNavigator: true,
      context: context,
      builder: (c) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            const Head('Go up to', top: 0),
            for (var i = 0; i < crumbs.length - 1; i++)
              ListTile(
                contentPadding: EdgeInsets.only(left: 20.0 + i * 14, right: 16),
                leading: Icon(i == 0 ? Icons.home_rounded : Icons.subdirectory_arrow_right_rounded, color: S.sec),
                title: Text(crumbs[i].name, style: const TextStyle(fontWeight: FontWeight.w700)),
                onTap: () => Navigator.pop(c, i),
              ),
            const SizedBox(height: 10),
          ],
        ),
      ),
    );
    if (to == null || !mounted) return;
    final steps = crumbs.length - 1 - to;
    final nav = Navigator.of(context);
    var popped = 0;
    nav.popUntil((r) => popped++ >= steps || r.isFirst);
  }

  Widget _chips() {
    final q = m.query;
    final chips = q.chips((id) => m.tags.firstWhere((t) => t.id == id, orElse: () => Tag(id, '', '(removed tag)', '', '#888888', 0, 0)).name);
    if (chips.isEmpty && q.sortIsDefault) return const SizedBox.shrink();
    return SizedBox(
      height: 44,
      child: ListView(
        scrollDirection: Axis.horizontal,
        padding: const EdgeInsets.fromLTRB(12, 2, 12, 8),
        children: [
          if (!q.sortIsDefault)
            _Chip(
              icon: q.reverse ? Icons.arrow_upward_rounded : Icons.arrow_downward_rounded,
              label: Query.sortLabel(q.sort),
              onTap: () => showSortSheet(context, m),
              onClear: () => m.setQuery(q.copy()..clearSort()),
            ),
          for (final c in chips)
            _Chip(
              label: c.$1,
              onTap: () => showFilterSheet(context, m),
              onClear: () {
                final n = q.copy();
                c.$2(n);
                m.setQuery(n);
              },
            ),
          if (chips.length > 1)
            Padding(
              padding: const EdgeInsets.only(left: 2),
              child: TextButton(
                onPressed: () => m.setQuery(q.copy()..clearFilters()),
                child: Text(
                  'Clear filters',
                  style: TextStyle(color: L.accent, fontWeight: FontWeight.w700),
                ),
              ),
            ),
        ],
      ),
    );
  }

  List<Widget> _body(Listing? l) {
    if (l == null) {
      if (m.error != null)
        return [
          SliverFillRemaining(
            hasScrollBody: false,
            child: _Problem(text: m.error!, onRetry: () => m.load()),
          ),
        ];
      return [const SliverFillRemaining(hasScrollBody: false, child: Center(child: CircularProgressIndicator()))];
    }
    final width = MediaQuery.sizeOf(context).width;
    final gap = L.gap;
    final pad = gap > 0 ? math.max(gap, 6.0) : 0.0;
    final out = <Widget>[];
    if (!l.exists) {
      out.add(
        SliverFillRemaining(
          hasScrollBody: false,
          child: _Problem(
            text: l.isAll ? 'Kestrel\'s folder (${Conn.I.state?.root ?? ''}) can\'t be reached on the PC.' : 'This folder isn\'t there any more.',
            onRetry: () => m.load(),
          ),
        ),
      );
      return out;
    }
    if (m.error != null)
      out.add(
        SliverToBoxAdapter(
          child: _Problem(text: m.error!, onRetry: () => m.load(), small: true),
        ),
      );
    if (l.folders.isNotEmpty) {
      final fcols = math.max(2, (width / 190).floor());
      out.add(
        SliverPadding(
          padding: EdgeInsets.fromLTRB(12, 4, 12, l.files.isEmpty ? 12 : 4),
          sliver: SliverGrid(
            gridDelegate: SliverGridDelegateWithFixedCrossAxisCount(crossAxisCount: fcols, mainAxisSpacing: 10, crossAxisSpacing: 10, childAspectRatio: 0.92),
            delegate: SliverChildBuilderDelegate(
              (c, i) => FolderCard(api: m.api, folder: l.folders[i], onTap: () => _openFolder(l.folders[i]), onLongPress: () => _folderMenu(l.folders[i])),
              childCount: l.folders.length,
            ),
          ),
        ),
      );
    }
    if (l.files.isNotEmpty || l.total > 0) {
      out.add(
        SliverToBoxAdapter(
          child: Padding(
            padding: const EdgeInsets.fromLTRB(16, 10, 16, 8),
            child: Text(
              l.files.length == l.total ? count(l.total, 'file', 'files') : '${thousands(l.files.length)} of ${count(l.total, 'file', 'files')}',
              style: TextStyle(color: S.faint, fontSize: 12.5, fontWeight: FontWeight.w700),
            ),
          ),
        ),
      );
    }
    if (l.files.isEmpty) {
      if (l.total > 0) {
        out.add(
          SliverToBoxAdapter(
            child: _Empty(
              icon: Icons.filter_alt_off_outlined,
              text: 'None of the ${count(l.total, 'file', 'files')} here match the filters.',
              action: 'Clear filters',
              onAction: () => m.setQuery(m.query.copy()..clearFilters()),
            ),
          ),
        );
      } else if (l.folders.isEmpty) {
        out.add(
          SliverFillRemaining(
            hasScrollBody: false,
            child: _Empty(
              icon: Icons.photo_library_outlined,
              text: l.isAll ? 'There are no pictures or videos under Kestrel\'s folder yet.' : 'This folder has no pictures, videos or folders.',
            ),
          ),
        );
      }
      return out;
    }

    final inner = width - pad * 2;
    final cols = math.max(1, (inner / Prefs.tileWidth).round());
    final tagColour = {for (final t in l.tags) t.id: hex(t.colour)};
    final order = {for (var i = 0; i < l.tags.length; i++) l.tags[i].id: i};
    Widget tile(int i) {
      final f = l.files[i];
      final rings = f.tags.where(tagColour.containsKey).toList()..sort((a, b) => order[a]!.compareTo(order[b]!));
      return FileTile(
        key: ValueKey(f.id),
        api: m.api,
        file: f,
        index: i,
        registry: _registry,
        selected: m.selected.contains(f.id),
        selecting: m.selecting,
        tagColours: [for (final t in rings) tagColour[t]!],
        onTap: () => _onTileTap(i),
        onLongPress: () => _onLongPress(i),
        onDragTo: _onDragTo,
        onDragEnd: _onDragEnd,
        playing: Prefs.gridVideos ? _playing : null,
      );
    }

    switch (Prefs.layout) {
      case 'grid':
        out.add(
          SliverPadding(
            padding: EdgeInsets.symmetric(horizontal: pad),
            sliver: SliverGrid(
              gridDelegate: SliverGridDelegateWithFixedCrossAxisCount(crossAxisCount: cols, mainAxisSpacing: gap, crossAxisSpacing: gap),
              delegate: SliverChildBuilderDelegate((c, i) => tile(i), childCount: l.files.length),
            ),
          ),
        );
      case 'rows':
        final rows = justifiedRows(l.files, inner, inner / cols * 0.95, gap);
        out.add(
          SliverPadding(
            padding: EdgeInsets.symmetric(horizontal: pad),
            sliver: SliverList(
              delegate: SliverChildBuilderDelegate((c, r) {
                final row = rows[r];
                final sum = row.fold<double>(0, (a, i) => a + l.files[i].aspect);
                final last = r == rows.length - 1;
                var h = (inner - gap * (row.length - 1)) / sum;
                if (last && h > inner / cols * 1.3) h = inner / cols * 0.95;
                return Padding(
                  padding: EdgeInsets.only(bottom: gap),
                  child: SizedBox(
                    height: h,
                    child: Row(
                      children: [
                        for (var k = 0; k < row.length; k++) ...[
                          if (k > 0) SizedBox(width: gap),
                          SizedBox(width: h * l.files[row[k]].aspect, child: tile(row[k])),
                        ],
                      ],
                    ),
                  ),
                );
              }, childCount: rows.length),
            ),
          ),
        );
      default:
        out.add(
          SliverPadding(
            padding: EdgeInsets.symmetric(horizontal: pad),
            sliver: SliverMasonryGrid.count(
              crossAxisCount: cols,
              mainAxisSpacing: gap,
              crossAxisSpacing: gap,
              childCount: l.files.length,
              itemBuilder: (c, i) => AspectRatio(aspectRatio: l.files[i].aspect, child: tile(i)),
            ),
          ),
        );
    }
    return out;
  }

  // ---- the bottom: tags, and the actions while selecting ----

  Widget _bottom(Listing l) {
    final sel = m.selecting;
    final files = m.selectedFiles;
    return Material(
      color: L.solidBars ? S.panel : S.ground,
      child: SafeArea(
        top: false,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Container(height: 1, color: S.line),
            SizedBox(
              height: 52,
              child: ListView(
                scrollDirection: Axis.horizontal,
                padding: const EdgeInsets.fromLTRB(10, 8, 10, 6),
                children: [
                  for (var lv = 0; lv < 3; lv++)
                    _TagButton(
                      label: levelNames[lv],
                      colour: levelColour(lv),
                      count: sel ? null : m.levelCount(lv),
                      state: sel ? _stateOf(files, (f) => f.level == lv) : 0,
                      dim: !sel,
                      level: true,
                      onTap: () => _level(lv),
                    ),
                  Container(width: 1, margin: const EdgeInsets.symmetric(horizontal: 6, vertical: 6), color: S.line2),
                  for (final t in l.tags)
                    _TagButton(
                      label: t.name,
                      colour: hex(t.colour),
                      count: sel ? null : t.count,
                      state: sel ? _stateOf(files, (f) => f.tags.contains(t.id)) : 0,
                      dim: !sel,
                      onTap: () => _tag(t),
                    ),
                  _AddTagButton(onTap: () => showTagsSheet(context, m), empty: l.tags.isEmpty),
                ],
              ),
            ),
            AnimatedSize(
              duration: const Duration(milliseconds: 200),
              curve: Curves.easeOutCubic,
              child: sel
                  ? Padding(
                      padding: const EdgeInsets.fromLTRB(6, 0, 6, 6),
                      child: Row(
                        children: [
                          _Action(Icons.drive_file_move_outline, 'Move to', () => _move(true)),
                          _Action(Icons.file_copy_outlined, 'Copy to', () => _move(false)),
                          if (files.length == 1) _Action(Icons.drive_file_rename_outline_rounded, 'Rename', _rename),
                          _Action(Icons.delete_outline_rounded, 'Delete', _delete, danger: true),
                        ],
                      ),
                    )
                  : const SizedBox(width: double.infinity),
            ),
          ],
        ),
      ),
    );
  }

  /// 0: none of the selected files has it, 1: some do, 2: all do.
  int _stateOf(List<FileItem> files, bool Function(FileItem) has) {
    if (files.isEmpty) return 0;
    final n = files.where(has).length;
    return n == 0
        ? 0
        : n == files.length
        ? 2
        : 1;
  }
}

class _TagButton extends StatelessWidget {
  const _TagButton({
    required this.label,
    required this.colour,
    required this.count,
    required this.state,
    required this.onTap,
    this.dim = false,
    this.level = false,
  });
  final String label;
  final Color colour;
  final int? count;
  final int state;
  final VoidCallback onTap;
  final bool dim, level;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final on = state == 2;
    final some = state == 1;
    final r = BorderRadius.circular(99);
    return Padding(
      padding: const EdgeInsets.only(right: 6),
      child: Material(
        color: on ? colour : (some ? Color.lerp(S.raised, colour, 0.28) : S.raised),
        borderRadius: r,
        child: InkWell(
          borderRadius: r,
          onTap: onTap,
          child: Container(
            padding: const EdgeInsets.symmetric(horizontal: 12),
            decoration: BoxDecoration(
              borderRadius: r,
              border: Border.all(color: on ? colour : colour.withValues(alpha: some ? 0.9 : 0.55), width: 1.4),
            ),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                if (!on)
                  Container(
                    width: 8,
                    height: 8,
                    decoration: BoxDecoration(
                      color: colour,
                      shape: level ? BoxShape.rectangle : BoxShape.circle,
                      borderRadius: level ? BorderRadius.circular(2) : null,
                    ),
                  ),
                if (on) Icon(Icons.check_rounded, size: 15, color: textOn(colour)),
                const SizedBox(width: 6),
                Text(
                  label,
                  style: TextStyle(color: on ? textOn(colour) : (dim ? S.sec : S.text), fontWeight: FontWeight.w700, fontSize: 13),
                ),
                if (count != null) ...[
                  const SizedBox(width: 6),
                  Text(
                    thousands(count!),
                    style: TextStyle(color: on ? textOn(colour).withValues(alpha: 0.7) : S.faint, fontSize: 12, fontWeight: FontWeight.w600),
                  ),
                ],
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _AddTagButton extends StatelessWidget {
  const _AddTagButton({required this.onTap, required this.empty});
  final VoidCallback onTap;
  final bool empty;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Material(
      color: Colors.transparent,
      borderRadius: BorderRadius.circular(99),
      child: InkWell(
        borderRadius: BorderRadius.circular(99),
        onTap: onTap,
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 12),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(99),
            border: Border.all(color: S.line2, width: 1.2),
          ),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(empty ? Icons.add_rounded : Icons.tune_rounded, size: 16, color: S.sec),
              const SizedBox(width: 5),
              Text(
                empty ? 'Add a tag' : 'Tags',
                style: TextStyle(color: S.sec, fontWeight: FontWeight.w700, fontSize: 13),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _Action extends StatelessWidget {
  const _Action(this.icon, this.label, this.onTap, {this.danger = false});
  final IconData icon;
  final String label;
  final VoidCallback onTap;
  final bool danger;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Expanded(
      child: InkWell(
        borderRadius: BorderRadius.circular(14),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.symmetric(vertical: 8),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(icon, color: danger ? Look.danger : S.text, size: 24),
              const SizedBox(height: 3),
              Text(
                label,
                style: TextStyle(color: danger ? Look.danger : S.sec, fontSize: 12, fontWeight: FontWeight.w700),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _Chip extends StatelessWidget {
  const _Chip({required this.label, required this.onTap, required this.onClear, this.icon});
  final String label;
  final VoidCallback onTap, onClear;
  final IconData? icon;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Padding(
      padding: const EdgeInsets.only(right: 6),
      child: Material(
        color: L.tint(0.14, S.ground),
        borderRadius: BorderRadius.circular(99),
        child: InkWell(
          borderRadius: BorderRadius.circular(99),
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.only(left: 12, right: 4),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                if (icon != null)
                  Padding(
                    padding: const EdgeInsets.only(right: 4),
                    child: Icon(icon, size: 15, color: L.accent),
                  ),
                Text(
                  label,
                  style: TextStyle(color: S.text, fontSize: 12.5, fontWeight: FontWeight.w700),
                ),
                InkWell(
                  borderRadius: BorderRadius.circular(99),
                  onTap: onClear,
                  child: Padding(
                    padding: const EdgeInsets.all(6),
                    child: Icon(Icons.close_rounded, size: 15, color: S.sec),
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _Empty extends StatelessWidget {
  const _Empty({required this.icon, required this.text, this.action, this.onAction});
  final IconData icon;
  final String text;
  final String? action;
  final VoidCallback? onAction;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Padding(
      padding: const EdgeInsets.fromLTRB(32, 48, 32, 48),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(icon, size: 44, color: S.faint),
          const SizedBox(height: 14),
          Text(
            text,
            textAlign: TextAlign.center,
            style: TextStyle(color: S.sec, fontSize: 15, height: 1.4),
          ),
          if (action != null) ...[const SizedBox(height: 18), GradButton(label: action!, onTap: onAction)],
        ],
      ),
    );
  }
}

class _Problem extends StatelessWidget {
  const _Problem({required this.text, required this.onRetry, this.small = false});
  final String text;
  final VoidCallback onRetry;
  final bool small;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Padding(
      padding: EdgeInsets.all(small ? 12 : 28),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          if (!small) Icon(Icons.cloud_off_rounded, size: 44, color: S.faint),
          if (!small) const SizedBox(height: 14),
          Text(
            text,
            textAlign: TextAlign.center,
            style: TextStyle(color: S.sec, fontSize: small ? 13 : 15, height: 1.4),
          ),
          const SizedBox(height: 14),
          SoftButton(label: 'Try again', icon: Icons.refresh_rounded, onTap: onRetry),
        ],
      ),
    );
  }
}
