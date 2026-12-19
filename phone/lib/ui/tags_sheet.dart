import 'package:material_ui/material_ui.dart';

import '../core/api.dart';
import '../core/conn.dart';
import '../core/models.dart';
import '../core/place.dart';
import 'look.dart';
import 'widgets.dart';

/// A place's tags: General / NSFW / Very (built in everywhere), the folder's own (or All's), and presets to add. Each tag has a
/// name, a colour (its ring on the tiles) and a key (the key that puts it on files on the PC).
Future<void> showTagsSheet(BuildContext context, PlaceModel m) => showModalBottomSheet<void>(
  useRootNavigator: true,
  context: context,
  isScrollControlled: true,
  useSafeArea: true,
  builder: (c) => _TagsSheet(m: m),
);

class _TagsSheet extends StatefulWidget {
  const _TagsSheet({required this.m});
  final PlaceModel m;
  @override
  State<_TagsSheet> createState() => _TagsSheetState();
}

class _TagsSheetState extends State<_TagsSheet> {
  List<Tag> _tags = [];
  List<Tag> _presets = [];
  bool _loading = true;
  final _name = TextEditingController();
  String _colour = categoryColours.first;
  String? _error;

  Api get api => widget.m.api;
  String get scope => widget.m.scope;
  List<String> get reserved => Conn.I.state?.reservedKeys ?? const ['F', 'H', 'I', 'K', 'L', 'M', 'Q', 'R', 'S', 'X', '0', '1'];

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _name.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final (t, p, _) = await api.tags(scope);
      if (!mounted) return;
      setState(() {
        _tags = t;
        _presets = p;
        _loading = false;
        _colour = categoryColours.firstWhere(
          (c) => !_tags.any((x) => x.colour.toLowerCase() == c),
          orElse: () => categoryColours[_tags.length % categoryColours.length],
        );
      });
    } on ApiError catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  bool _taken(String k) => reserved.contains(k) || const ['G', 'N', 'V'].contains(k);

  /// The first key not used by Kestrel or another tag here, preferring the name's letters.
  String _freeKey(String name, [Tag? self]) {
    final used = {
      for (final t in _tags)
        if (t.id != self?.id) t.key.toUpperCase(),
    };
    for (final ch in '${name.toUpperCase()}ABCDEJOPTUWYZ23456789'.split('')) {
      if (RegExp(r'[A-Z0-9]').hasMatch(ch) && !_taken(ch) && !used.contains(ch)) return ch;
    }
    return 'A';
  }

  Future<void> _after(Result r) async {
    if (!mounted) return;
    if (!r.ok) toast(context, r.message, error: true);
    await _load();
    await widget.m.load(quiet: true);
  }

  Future<void> _add() async {
    final name = _name.text.trim();
    if (name.isEmpty) {
      setState(() => _error = 'Give the tag a name.');
      return;
    }
    try {
      final r = await api.addTag(scope, name, _freeKey(name), _colour);
      if (r.ok) _name.clear();
      setState(() => _error = r.ok ? null : r.message);
      await _after(Result(true, ''));
    } on ApiError catch (e) {
      setState(() => _error = e.message);
    }
  }

  Future<void> _edit(Tag t) async {
    final pick = await showModalBottomSheet<String>(
      useRootNavigator: true,
      context: context,
      builder: (c) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            ListTile(
              title: Text(t.name, style: const TextStyle(fontWeight: FontWeight.w800)),
              subtitle: Text('Key ${t.key} on the PC · ${count(t.count, 'file', 'files')} here'),
            ),
            ListTile(leading: const Icon(Icons.edit_outlined), title: const Text('Rename'), onTap: () => Navigator.pop(c, 'name')),
            ListTile(leading: const Icon(Icons.palette_outlined), title: const Text('Colour'), onTap: () => Navigator.pop(c, 'colour')),
            ListTile(leading: const Icon(Icons.keyboard_outlined), title: const Text('Key on the PC'), onTap: () => Navigator.pop(c, 'key')),
            ListTile(
              leading: const Icon(Icons.star_outline_rounded),
              title: const Text('Save as a preset'),
              subtitle: const Text('To add to other folders'),
              onTap: () => Navigator.pop(c, 'preset'),
            ),
            ListTile(
              leading: const Icon(Icons.delete_outline_rounded, color: Look.danger),
              title: const Text('Remove this tag', style: TextStyle(color: Look.danger)),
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
        case 'name':
          final n = await askText(context, 'Rename tag', t.name, 'Rename', check: (v) => v.trim().isEmpty ? 'Give it a name.' : null);
          if (n != null && n != t.name) await _after(await api.editTag(t.id, name: n));
        case 'colour':
          if (!mounted) return;
          final c = await pickColour(context, t.colour);
          if (c != null) await _after(await api.editTag(t.id, colour: c));
        case 'key':
          if (!mounted) return;
          final k = await askText(
            context,
            'Key on the PC',
            t.key,
            'Save',
            note: 'One letter or number. Kestrel uses ${reserved.join(' ')} G N V itself.',
            check: (v) => v.length != 1 || !RegExp(r'^[A-Za-z0-9]$').hasMatch(v)
                ? 'One letter or number.'
                : _taken(v.toUpperCase())
                ? '${v.toUpperCase()} is one of Kestrel\'s own keys.'
                : null,
          );
          if (k != null && k.toUpperCase() != t.key) await _after(await api.editTag(t.id, key: k.toUpperCase()));
        case 'preset':
          final r = await api.savePreset(null, t.name, t.key, t.colour);
          if (mounted) toast(context, r.message, error: !r.ok);
          await _load();
        case 'delete':
          if (t.count > 0 &&
              !await confirm(
                context,
                'Remove the tag ${t.name}?',
                'It comes off the ${count(t.count, 'file', 'files')} that have it here. The files themselves stay.',
                'Remove tag',
              )) {
            return;
          }
          await _after(await api.deleteTag(t.id));
      }
    } on ApiError catch (e) {
      if (mounted) toast(context, e.message, error: true);
    }
  }

  Future<void> _levelColour(int lv) async {
    final cs = List<String>.of(Conn.I.state?.levelColours ?? ['#52d39a', '#f2b64c', '#f0616d']);
    final c = await pickColour(context, cs[lv]);
    if (c == null) return;
    cs[lv] = c;
    try {
      await api.settings({'levelColours': cs});
      await Conn.I.check();
      if (mounted) setState(() {});
    } on ApiError catch (e) {
      if (mounted) toast(context, e.message, error: true);
    }
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final where = widget.m.isAll ? 'All' : (widget.m.listing?.name ?? 'this folder');
    final available = _presets.where((p) => !_tags.any((t) => t.name.toLowerCase() == p.name.toLowerCase())).toList();
    return SizedBox(
      height: MediaQuery.sizeOf(context).height * 0.88,
      child: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(20, 0, 20, 2),
            child: Row(
              children: [
                Expanded(
                  child: Text(
                    'Tags for $where',
                    style: TextStyle(color: S.text, fontSize: 20, fontWeight: FontWeight.w800),
                  ),
                ),
              ],
            ),
          ),
          Padding(
            padding: const EdgeInsets.fromLTRB(20, 0, 20, 4),
            child: Text(
              widget.m.isAll
                  ? 'These belong to All and stay with a file wherever it moves.'
                  : 'These belong to this folder only. A file moved to another folder loses them.',
              style: TextStyle(color: S.sec, fontSize: 13, height: 1.35),
            ),
          ),
          Expanded(
            child: _loading && _error == null
                ? const Center(child: CircularProgressIndicator())
                : ListView(
                    padding: const EdgeInsets.only(bottom: 20),
                    children: [
                      const Head('Built in, one per file'),
                      Group(
                        children: [
                          for (var lv = 0; lv < 3; lv++)
                            ListTile(
                              leading: Pill(levelLetters[lv], colour: levelColour(lv)),
                              title: Text(levelNames[lv], style: const TextStyle(fontWeight: FontWeight.w700)),
                              subtitle: Text('${thousands(widget.m.levelCount(lv))} here', style: TextStyle(color: S.faint, fontSize: 12)),
                              trailing: IconButton(
                                icon: Icon(Icons.palette_outlined, color: S.sec),
                                tooltip: 'Colour (on the PC too)',
                                onPressed: () => _levelColour(lv),
                              ),
                            ),
                        ],
                      ),
                      Head(_tags.isEmpty ? 'No tags of its own yet' : 'Its own · hold and drag to reorder'),
                      if (_tags.isNotEmpty)
                        Card(
                          margin: const EdgeInsets.symmetric(horizontal: 14),
                          color: S.panel,
                          elevation: 0,
                          shape: RoundedRectangleBorder(
                            borderRadius: BorderRadius.circular(L.corner.clamp(8, 22)),
                            side: BorderSide(color: S.line),
                          ),
                          clipBehavior: Clip.antiAlias,
                          child: ReorderableListView(
                            shrinkWrap: true,
                            physics: const NeverScrollableScrollPhysics(),
                            buildDefaultDragHandles: false,
                            onReorderItem: (a, b) async {
                              setState(() => _tags.insert(b, _tags.removeAt(a)));
                              try {
                                await _after(await api.reorderTags(scope, _tags.map((t) => t.id).toList()));
                              } on ApiError catch (e) {
                                if (mounted) toast(context, e.message, error: true);
                              }
                            },
                            children: [
                              for (var i = 0; i < _tags.length; i++)
                                ListTile(
                                  key: ValueKey(_tags[i].id),
                                  onTap: () => _edit(_tags[i]),
                                  leading: Container(
                                    width: 22,
                                    height: 22,
                                    decoration: BoxDecoration(
                                      shape: BoxShape.circle,
                                      border: Border.all(color: hex(_tags[i].colour), width: 4),
                                    ),
                                  ),
                                  title: Text(_tags[i].name, style: const TextStyle(fontWeight: FontWeight.w700)),
                                  subtitle: Text(
                                    '${count(_tags[i].count, 'file', 'files')} · key ${_tags[i].key}',
                                    style: TextStyle(color: S.faint, fontSize: 12),
                                  ),
                                  trailing: ReorderableDragStartListener(
                                    index: i,
                                    child: Padding(
                                      padding: const EdgeInsets.all(8),
                                      child: Icon(Icons.drag_handle_rounded, color: S.faint),
                                    ),
                                  ),
                                ),
                            ],
                          ),
                        ),
                      const Head('Add a tag'),
                      Padding(
                        padding: const EdgeInsets.symmetric(horizontal: 16),
                        child: Row(
                          children: [
                            GestureDetector(
                              onTap: () async {
                                final c = await pickColour(context, _colour);
                                if (c != null) setState(() => _colour = c);
                              },
                              child: Container(
                                width: 44,
                                height: 44,
                                decoration: BoxDecoration(
                                  color: S.field,
                                  shape: BoxShape.circle,
                                  border: Border.all(color: hex(_colour), width: 6),
                                ),
                              ),
                            ),
                            const SizedBox(width: 10),
                            Expanded(
                              child: TextField(
                                controller: _name,
                                textCapitalization: TextCapitalization.sentences,
                                decoration: const InputDecoration(hintText: 'Its name'),
                                onSubmitted: (_) => _add(),
                              ),
                            ),
                            const SizedBox(width: 10),
                            GradButton(label: 'Add', onTap: _add),
                          ],
                        ),
                      ),
                      if (_error != null)
                        Padding(
                          padding: const EdgeInsets.fromLTRB(20, 8, 20, 0),
                          child: Text(_error!, style: const TextStyle(color: Look.danger)),
                        ),
                      Head(
                        _presets.isEmpty ? 'Presets: none yet' : 'Add from presets',
                        trailing: available.length > 1
                            ? TextButton(
                                onPressed: () async {
                                  try {
                                    final r = await api.tagsFromPresets(scope, null);
                                    if (mounted) toast(context, r.message, error: !r.ok);
                                    await _after(Result(true, ''));
                                  } on ApiError catch (e) {
                                    if (mounted) toast(context, e.message, error: true);
                                  }
                                },
                                child: Text(
                                  'Add all',
                                  style: TextStyle(color: L.accent, fontWeight: FontWeight.w800),
                                ),
                              )
                            : null,
                      ),
                      if (_presets.isEmpty)
                        Padding(
                          padding: const EdgeInsets.symmetric(horizontal: 20),
                          child: Text(
                            'Save a tag as a preset (tap it, then Save as a preset) to add it to other folders in one tap.',
                            style: TextStyle(color: S.faint, fontSize: 13, height: 1.35),
                          ),
                        ),
                      Padding(
                        padding: const EdgeInsets.symmetric(horizontal: 16),
                        child: Wrap(
                          spacing: 8,
                          runSpacing: 8,
                          children: [
                            for (final p in _presets)
                              _PresetChip(
                                preset: p,
                                here: !available.contains(p),
                                onAdd: () async {
                                  try {
                                    await _after(await api.tagsFromPresets(scope, [p.id]));
                                  } on ApiError catch (e) {
                                    if (mounted) toast(context, e.message, error: true);
                                  }
                                },
                                onDelete: () async {
                                  if (!await confirm(context, 'Delete the preset ${p.name}?', 'Folders that have the tag keep it.', 'Delete preset')) return;
                                  try {
                                    await api.deletePreset(p.id);
                                    await _load();
                                  } on ApiError catch (e) {
                                    if (mounted) toast(context, e.message, error: true);
                                  }
                                },
                              ),
                          ],
                        ),
                      ),
                    ],
                  ),
          ),
        ],
      ),
    );
  }
}

class _PresetChip extends StatelessWidget {
  const _PresetChip({required this.preset, required this.here, required this.onAdd, required this.onDelete});
  final Tag preset;
  final bool here;
  final VoidCallback onAdd, onDelete;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Material(
      color: S.raised,
      borderRadius: BorderRadius.circular(99),
      child: InkWell(
        borderRadius: BorderRadius.circular(99),
        onTap: here ? null : onAdd,
        onLongPress: onDelete,
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 9),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Container(
                width: 10,
                height: 10,
                decoration: BoxDecoration(color: hex(preset.colour), shape: BoxShape.circle),
              ),
              const SizedBox(width: 7),
              Text(
                preset.name,
                style: TextStyle(color: here ? S.faint : S.text, fontWeight: FontWeight.w700),
              ),
              const SizedBox(width: 5),
              Icon(here ? Icons.check_rounded : Icons.add_rounded, size: 16, color: here ? S.faint : L.accent),
            ],
          ),
        ),
      ),
    );
  }
}

/// Picks a colour: the tag palette and a few more, or any hex.
Future<String?> pickColour(BuildContext context, String current) {
  const more = ['#ff5f73', '#ff9d4d', '#ffd25e', '#b6f05a', '#4cc274', '#3fd3f0', '#6b98ff', '#b08cff', '#ffffff', '#a0a0a7'];
  return showModalBottomSheet<String>(
    useRootNavigator: true,
    context: context,
    builder: (c) {
      final hexBox = TextEditingController(text: current);
      return SafeArea(
        child: Padding(
          padding: EdgeInsets.fromLTRB(20, 0, 20, 16 + MediaQuery.viewInsetsOf(c).bottom),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                'Colour',
                style: TextStyle(color: S.text, fontSize: 20, fontWeight: FontWeight.w800),
              ),
              const SizedBox(height: 14),
              Wrap(
                spacing: 12,
                runSpacing: 12,
                children: [
                  for (final h in [...categoryColours, ...more])
                    GestureDetector(
                      onTap: () => Navigator.pop(c, h),
                      child: Container(
                        width: 42,
                        height: 42,
                        decoration: BoxDecoration(
                          color: hex(h),
                          shape: BoxShape.circle,
                          border: Border.all(color: h.toLowerCase() == current.toLowerCase() ? S.text : Colors.transparent, width: 3),
                        ),
                      ),
                    ),
                ],
              ),
              const SizedBox(height: 16),
              Row(
                children: [
                  Expanded(
                    child: TextField(
                      controller: hexBox,
                      decoration: const InputDecoration(hintText: '#ff8a5c', labelText: 'Or a hex colour'),
                    ),
                  ),
                  const SizedBox(width: 10),
                  GradButton(
                    label: 'Use',
                    onTap: () {
                      final v = hexBox.text.trim();
                      if (RegExp(r'^#?([0-9a-fA-F]{6})$').hasMatch(v)) Navigator.pop(c, v.startsWith('#') ? v : '#$v');
                    },
                  ),
                ],
              ),
            ],
          ),
        ),
      );
    },
  );
}
