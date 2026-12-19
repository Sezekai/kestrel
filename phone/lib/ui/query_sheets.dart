import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../core/api.dart';
import '../core/conn.dart';
import '../core/models.dart';
import '../core/place.dart';
import 'look.dart';
import 'widgets.dart';

/// Sorting: any of Kestrel's sorts, either way round. "Make default" sets how places start, on the PC and the phone.
Future<void> showSortSheet(BuildContext context, PlaceModel m) => showModalBottomSheet<void>(
  useRootNavigator: true,
  context: context,
  isScrollControlled: true,
  builder: (c) => _SortSheet(m: m),
);

class _SortSheet extends StatefulWidget {
  const _SortSheet({required this.m});
  final PlaceModel m;
  @override
  State<_SortSheet> createState() => _SortSheetState();
}

class _SortSheetState extends State<_SortSheet> {
  late Query q = widget.m.query.copy();

  void _set(Query next) {
    setState(() => q = next);
    widget.m.setQuery(next.copy());
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final h = MediaQuery.sizeOf(context).height;
    return ConstrainedBox(
      constraints: BoxConstraints(maxHeight: h * 0.85),
      child: SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 0, 12, 6),
              child: Row(
                children: [
                  Expanded(
                    child: Text(
                      'Sort',
                      style: TextStyle(color: S.text, fontSize: 20, fontWeight: FontWeight.w800),
                    ),
                  ),
                  Text(
                    'Reverse',
                    style: TextStyle(color: S.sec, fontWeight: FontWeight.w600),
                  ),
                  const SizedBox(width: 8),
                  Switch(value: q.reverse, onChanged: (v) => _set(q.copy()..reverse = v)),
                ],
              ),
            ),
            Flexible(
              child: ListView(
                shrinkWrap: true,
                children: [
                  for (final s in Query.sorts)
                    ListTile(
                      dense: true,
                      visualDensity: const VisualDensity(vertical: -1),
                      leading: Icon(
                        q.sort == s.$1 ? Icons.radio_button_checked_rounded : Icons.radio_button_off_rounded,
                        color: q.sort == s.$1 ? L.accent : S.faint,
                      ),
                      title: Text(s.$2, style: TextStyle(fontSize: 15, fontWeight: q.sort == s.$1 ? FontWeight.w800 : FontWeight.w500)),
                      trailing: s.$1 == 'Random' && q.sort == 'Random'
                          ? TextButton.icon(
                              onPressed: () => _set(q.copy()..seed = DateTime.now().millisecondsSinceEpoch % 100000),
                              icon: Icon(Icons.shuffle_rounded, size: 18, color: L.accent),
                              label: Text('Again', style: TextStyle(color: L.accent)),
                            )
                          : null,
                      onTap: () => _set(q.copy()..sort = s.$1),
                    ),
                ],
              ),
            ),
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
              child: Row(
                children: [
                  Expanded(
                    child: SoftButton(label: 'Back to name', onTap: q.sortIsDefault ? null : () => _set(q.copy()..clearSort()), expand: true),
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: SoftButton(
                      label: 'Make default',
                      icon: Icons.bookmark_add_outlined,
                      onTap: () => makeDefault(context, widget.m, sortOnly: true),
                      expand: true,
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// Saves the place's sort (and filters) as how every place of its kind starts (Folders or All), on the PC too.
Future<void> makeDefault(BuildContext context, PlaceModel m, {bool sortOnly = false}) async {
  final st = Conn.I.state;
  final current = m.query;
  final base = (m.isAll ? st?.defaultAll : st?.defaultFolders)?.copy() ?? Query();
  final next = sortOnly
      ? (base
          ..sort = current.sort
          ..reverse = current.reverse)
      : current.asDefault();
  try {
    final r = await m.api.settings({m.isAll ? 'defaultAll' : 'defaultFolders': next.toJson()});
    await Conn.I.check();
    if (context.mounted) {
      toast(
        context,
        r.ok
            ? (sortOnly
                  ? 'Every ${m.isAll ? 'All view' : 'folder'} now starts sorted like this.'
                  : 'Every ${m.isAll ? 'All view' : 'folder'} now starts like this (folder tags and the name search aren\'t kept).')
            : r.message,
        error: !r.ok,
      );
    }
  } on ApiError catch (e) {
    if (context.mounted) toast(context, e.message, error: true);
  }
}

/// Filters: each combines with the others and with the sort; each shows as a chip on the page with its own ×.
Future<void> showFilterSheet(BuildContext context, PlaceModel m) => showModalBottomSheet<void>(
  useRootNavigator: true,
  context: context,
  isScrollControlled: true,
  useSafeArea: true,
  builder: (c) => _FilterSheet(m: m),
);

class _FilterSheet extends StatefulWidget {
  const _FilterSheet({required this.m});
  final PlaceModel m;
  @override
  State<_FilterSheet> createState() => _FilterSheetState();
}

class _FilterSheetState extends State<_FilterSheet> {
  late Query q = widget.m.query.copy();

  void _apply() {
    widget.m.setQuery(q.copy());
    Navigator.pop(context);
  }

  Widget _chips<T>(List<(T, String)> options, Set<T> on, void Function(Set<T>) set, {Color Function(T)? colour}) => Padding(
    padding: const EdgeInsets.symmetric(horizontal: 16),
    child: Wrap(
      spacing: 8,
      runSpacing: 8,
      children: [
        for (final o in options)
          _Choice(
            label: o.$2,
            on: on.contains(o.$1),
            colour: colour?.call(o.$1),
            onTap: () => setState(() {
              final n = Set<T>.of(on);
              if (!n.remove(o.$1)) n.add(o.$1);
              set(n);
            }),
          ),
      ],
    ),
  );

  Widget _range(String label, String unit, num? lo, num? hi, void Function(num?, num?) set, {bool decimal = true}) {
    Widget box(num? v, String hint, void Function(num?) on) => Expanded(
      child: TextFormField(
        initialValue: v == null ? '' : (v == v.roundToDouble() ? v.toInt().toString() : v.toString()),
        keyboardType: TextInputType.numberWithOptions(decimal: decimal),
        inputFormatters: [FilteringTextInputFormatter.allow(RegExp(r'[0-9.]'))],
        decoration: InputDecoration(hintText: hint, suffixText: unit),
        onChanged: (t) => on(t.trim().isEmpty ? null : num.tryParse(t.trim())),
      ),
    );
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 0, 16, 0),
      child: Row(
        children: [
          SizedBox(
            width: 92,
            child: Text(
              label,
              style: TextStyle(color: S.sec, fontWeight: FontWeight.w600),
            ),
          ),
          box(lo, 'at least', (v) => set(v, hi)),
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 8),
            child: Text('–', style: TextStyle(color: S.faint)),
          ),
          box(hi, 'at most', (v) => set(lo, v)),
        ],
      ),
    );
  }

  Future<void> _pickDate(bool from) async {
    final now = DateTime.now();
    final d = await showDatePicker(context: context, firstDate: DateTime(1990), lastDate: DateTime(now.year + 1), initialDate: (from ? q.from : q.to) ?? now);
    if (d == null) return;
    setState(() {
      q.withinDays = null;
      if (from) {
        q.from = d;
      } else {
        q.to = d;
      }
    });
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final tags = widget.m.tags;
    final formats = {...widget.m.files.map((f) => f.ext), ...q.formats}.where((e) => e.isNotEmpty).toList()..sort();
    final n = q.chips((_) => '').length;
    return SizedBox(
      height: MediaQuery.sizeOf(context).height * 0.88,
      child: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(20, 0, 12, 4),
            child: Row(
              children: [
                Expanded(
                  child: Text(
                    'Filters',
                    style: TextStyle(color: S.text, fontSize: 20, fontWeight: FontWeight.w800),
                  ),
                ),
                if (n > 0)
                  TextButton(
                    onPressed: () => setState(() => q.clearFilters()),
                    child: Text(
                      'Clear all',
                      style: TextStyle(color: L.accent, fontWeight: FontWeight.w700),
                    ),
                  ),
              ],
            ),
          ),
          Expanded(
            child: ListView(
              padding: const EdgeInsets.only(bottom: 16),
              children: [
                const Head('Type', top: 6),
                _chips<int>(const [(0, 'Images'), (1, 'GIFs'), (2, 'Videos')], q.kinds, (s) => q.kinds = s),
                const Head('General / NSFW / Very'),
                _chips<int>(
                  const [(-1, 'No level'), (0, 'General'), (1, 'NSFW'), (2, 'Very')],
                  q.levels,
                  (s) => q.levels = s,
                  colour: (l) => l < 0 ? S.sec : levelColour(l),
                ),
                if (tags.isNotEmpty) ...[
                  Head(
                    'Has these tags',
                    trailing: q.tagsHave.length > 1
                        ? Row(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              Text(q.tagsAll ? 'all of them' : 'any of them', style: TextStyle(color: S.sec, fontSize: 12.5)),
                              Switch(value: q.tagsAll, onChanged: (v) => setState(() => q.tagsAll = v)),
                            ],
                          )
                        : null,
                  ),
                  _chips<int>(
                    [for (final t in tags) (t.id, t.name)],
                    q.tagsHave,
                    (s) => q.tagsHave = s,
                    colour: (id) => hex(tags.firstWhere((t) => t.id == id).colour),
                  ),
                  const Head('Hasn\'t these tags'),
                  _chips<int>(
                    [for (final t in tags) (t.id, t.name)],
                    q.tagsNot,
                    (s) => q.tagsNot = s,
                    colour: (id) => hex(tags.firstWhere((t) => t.id == id).colour),
                  ),
                  const SizedBox(height: 4),
                  SwitchListTile(
                    contentPadding: const EdgeInsets.symmetric(horizontal: 20),
                    title: const Text('Only files with no tags'),
                    value: q.untagged,
                    onChanged: (v) => setState(() => q.untagged = v),
                  ),
                ],
                const Head('Shape'),
                _chips<String>(
                  const [('Portrait', 'Portrait'), ('Square', 'Square'), ('Landscape', 'Landscape'), ('Wide', 'Wide')],
                  q.shapes,
                  (s) => q.shapes = s,
                ),
                const Head('File size'),
                _range('Size', 'MB', q.minMB, q.maxMB, (a, b) {
                  q.minMB = a?.toDouble();
                  q.maxMB = b?.toDouble();
                }),
                const Head('Resolution'),
                _range('Megapixels', 'MP', q.minMP, q.maxMP, (a, b) {
                  q.minMP = a?.toDouble();
                  q.maxMP = b?.toDouble();
                }),
                const SizedBox(height: 8),
                _range('Width', 'px', q.minW, q.maxW, (a, b) {
                  q.minW = a?.toInt();
                  q.maxW = b?.toInt();
                }, decimal: false),
                const SizedBox(height: 8),
                _range('Height', 'px', q.minH, q.maxH, (a, b) {
                  q.minH = a?.toInt();
                  q.maxH = b?.toInt();
                }, decimal: false),
                const Head('Video length'),
                _range('Seconds', 's', q.minLen, q.maxLen, (a, b) {
                  q.minLen = a?.toDouble();
                  q.maxLen = b?.toDouble();
                }),
                Head(
                  'Date',
                  trailing: DropdownButton<String>(
                    value: q.dateField,
                    underline: const SizedBox.shrink(),
                    dropdownColor: S.raised,
                    style: TextStyle(color: S.text, fontWeight: FontWeight.w700),
                    items: const [
                      DropdownMenuItem(value: 'Modified', child: Text('Modified')),
                      DropdownMenuItem(value: 'Created', child: Text('Created')),
                      DropdownMenuItem(value: 'Taken', child: Text('Taken')),
                      DropdownMenuItem(value: 'Added', child: Text('Added to Kestrel')),
                    ],
                    onChanged: (v) => setState(() => q.dateField = v ?? 'Modified'),
                  ),
                ),
                _chips<int>(
                  const [(1, 'Last 24 hours'), (7, 'Last 7 days'), (30, 'Last 30 days'), (365, 'Last year')],
                  {if ((q.withinDays ?? 0) > 0) q.withinDays!},
                  (s) {
                    q.withinDays = s.isEmpty ? null : s.last;
                    if (s.isNotEmpty) {
                      q.from = null;
                      q.to = null;
                    }
                  },
                ),
                Padding(
                  padding: const EdgeInsets.fromLTRB(16, 10, 16, 0),
                  child: Row(
                    children: [
                      Expanded(
                        child: SoftButton(
                          label: q.from == null ? 'From…' : 'From ${shortDate(q.from!)}',
                          icon: Icons.event_outlined,
                          onTap: () => _pickDate(true),
                          expand: true,
                        ),
                      ),
                      const SizedBox(width: 10),
                      Expanded(
                        child: SoftButton(
                          label: q.to == null ? 'To…' : 'To ${shortDate(q.to!)}',
                          icon: Icons.event_outlined,
                          onTap: () => _pickDate(false),
                          expand: true,
                        ),
                      ),
                    ],
                  ),
                ),
                if (formats.isNotEmpty) ...[
                  const Head('Format'),
                  _chips<String>([for (final f in formats) (f, f.toUpperCase())], q.formats, (s) => q.formats = s),
                ],
                const SizedBox(height: 18),
                Padding(
                  padding: const EdgeInsets.symmetric(horizontal: 16),
                  child: SoftButton(
                    label: 'Make these the default',
                    icon: Icons.bookmark_add_outlined,
                    onTap: () {
                      widget.m.setQuery(q.copy());
                      makeDefault(context, widget.m);
                    },
                    expand: true,
                  ),
                ),
              ],
            ),
          ),
          Material(
            color: S.panel,
            child: SafeArea(
              top: false,
              child: Container(
                decoration: BoxDecoration(
                  border: Border(top: BorderSide(color: S.line)),
                ),
                padding: const EdgeInsets.fromLTRB(16, 12, 16, 12),
                child: GradButton(
                  label: n == 0 ? 'Show everything' : 'Apply ${count(n, 'filter', 'filters')}',
                  icon: Icons.check_rounded,
                  onTap: _apply,
                  expand: true,
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _Choice extends StatelessWidget {
  const _Choice({required this.label, required this.on, required this.onTap, this.colour});
  final String label;
  final bool on;
  final VoidCallback onTap;
  final Color? colour;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final c = colour ?? L.accent;
    return Material(
      color: on ? Color.lerp(S.panel, c, 0.26) : S.raised,
      borderRadius: BorderRadius.circular(99),
      child: InkWell(
        borderRadius: BorderRadius.circular(99),
        onTap: onTap,
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 9),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(99),
            border: Border.all(color: on ? c : S.line2, width: 1.3),
          ),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              if (colour != null) ...[
                Container(
                  width: 9,
                  height: 9,
                  decoration: BoxDecoration(color: c, shape: BoxShape.circle),
                ),
                const SizedBox(width: 7),
              ],
              Text(
                label,
                style: TextStyle(color: on ? S.text : S.sec, fontWeight: on ? FontWeight.w800 : FontWeight.w600, fontSize: 13.5),
              ),
              if (on) ...[const SizedBox(width: 5), Icon(Icons.check_rounded, size: 15, color: S.text)],
            ],
          ),
        ),
      ),
    );
  }
}
