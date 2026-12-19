import 'dart:math' as math;

import 'package:material_ui/material_ui.dart';

import '../core/api.dart';
import '../core/models.dart';
import '../core/prefs.dart';

import 'package:video_player/video_player.dart';

import 'widgets.dart';

/// Where each tile on screen is, so a finger dragged after a long-press can select every tile it passes.
class TileRegistry {
  final Map<int, BuildContext> _tiles = {};
  void add(int index, BuildContext c) => _tiles[index] = c;
  void remove(int index, BuildContext c) {
    if (_tiles[index] == c) _tiles.remove(index);
  }

  /// Which tiles are wholly on screen, nearest the middle first.
  List<int> onScreen(Rect screen) {
    final out = <(int, double)>[];
    for (final e in _tiles.entries) {
      final ro = e.value.findRenderObject();
      if (ro is! RenderBox || !ro.attached || !ro.hasSize) continue;
      final r = ro.localToGlobal(Offset.zero) & ro.size;
      if (r.top >= screen.top - 4 && r.bottom <= screen.bottom + 4) out.add((e.key, (r.center - screen.center).distance));
    }
    out.sort((a, b) => a.$2.compareTo(b.$2));
    return [for (final o in out) o.$1];
  }

  int? indexAt(Offset global) {
    for (final e in _tiles.entries) {
      final ro = e.value.findRenderObject();
      if (ro is! RenderBox || !ro.attached || !ro.hasSize) continue;
      final local = ro.globalToLocal(global);
      if (local.dx >= 0 && local.dy >= 0 && local.dx <= ro.size.width && local.dy <= ro.size.height) return e.key;
    }
    return null;
  }
}

/// One file in the grid: the thumbnail (or the GIF itself), the General/NSFW/Very pill, a coloured ring for each tag
/// (stacked inward), and the selection mark.
class FileTile extends StatefulWidget {
  const FileTile({
    super.key,
    required this.api,
    required this.file,
    required this.index,
    required this.registry,
    required this.selected,
    required this.selecting,
    required this.tagColours,
    required this.onTap,
    required this.onLongPress,
    required this.onDragTo,
    required this.onDragEnd,
    this.showFolder = false,
    this.playing,
  });

  /// The videos playing in the grid right now (at most two, nearest the middle of the screen).
  final ValueNotifier<Set<int>>? playing;

  final Api api;
  final FileItem file;
  final int index;
  final TileRegistry registry;
  final bool selected, selecting, showFolder;
  final List<Color> tagColours;
  final VoidCallback onTap, onLongPress;
  final void Function(Offset global) onDragTo;
  final VoidCallback onDragEnd;

  @override
  State<FileTile> createState() => _FileTileState();
}

class _FileTileState extends State<FileTile> {
  @override
  void initState() {
    super.initState();
    widget.registry.add(widget.index, context);
  }

  @override
  void didUpdateWidget(FileTile old) {
    super.didUpdateWidget(old);
    if (old.index != widget.index) {
      old.registry.remove(old.index, context);
      widget.registry.add(widget.index, context);
    }
  }

  @override
  void dispose() {
    widget.registry.remove(widget.index, context);
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final f = widget.file;
    final radius = BorderRadius.circular((L.corner * 0.7).clamp(0, 18));
    final dpr = MediaQuery.devicePixelRatioOf(context);
    return LayoutBuilder(
      builder: (context, box) {
        final w = box.maxWidth.isFinite ? box.maxWidth : 160.0;
        final px = (w * dpr).round().clamp(64, 900);
        final playGif = f.isGif && Prefs.gridGifs && f.size < 25 * 1024 * 1024;
        final wide = w >= 104;
        Widget pic = playGif
            ? Image(
                image: ResizeImage.resizeIfNeeded(px, null, widget.api.rawImage(f.id)),
                fit: BoxFit.cover,
                gaplessPlayback: true,
                errorBuilder: (c, e, s) => ThumbImage(api: widget.api, file: f, cacheWidth: px),
              )
            : ThumbImage(api: widget.api, file: f, cacheWidth: px);
        return GestureDetector(
          behavior: HitTestBehavior.opaque,
          onTap: widget.onTap,
          onLongPress: widget.onLongPress,
          onLongPressMoveUpdate: (d) => widget.onDragTo(d.globalPosition),
          onLongPressEnd: (_) => widget.onDragEnd(),
          child: ClipRRect(
            borderRadius: radius,
            child: Stack(
              fit: StackFit.expand,
              children: [
                ColoredBox(color: S.raised, child: pic),
                if (f.isVideo && f.playsOnPhone && widget.playing != null)
                  ValueListenableBuilder<Set<int>>(
                    valueListenable: widget.playing!,
                    builder: (c, on, _) => on.contains(f.id) ? _GridVideo(api: widget.api, file: f) : const SizedBox.shrink(),
                  ),
                if (widget.tagColours.isNotEmpty) CustomPaint(painter: _Rings(widget.tagColours, radius)),
                if (f.level != null)
                  Positioned(left: 6, top: 6, child: Pill(wide ? levelNames[f.level!] : levelLetters[f.level!], colour: levelColour(f.level!), small: true)),
                if (f.isVideo || f.isGif)
                  Positioned(
                    right: 5,
                    bottom: 5,
                    child: Container(
                      padding: const EdgeInsets.symmetric(horizontal: 5, vertical: 2),
                      decoration: BoxDecoration(color: Colors.black.withValues(alpha: 0.62), borderRadius: BorderRadius.circular(6)),
                      child: Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Icon(f.isVideo ? Icons.play_arrow_rounded : Icons.gif_rounded, size: 14, color: Colors.white),
                          if (f.isVideo && f.dur > 0)
                            Text(
                              ' ${clock(f.dur)}',
                              style: const TextStyle(color: Colors.white, fontSize: 11, fontWeight: FontWeight.w700),
                            ),
                        ],
                      ),
                    ),
                  ),
                if (L.tileNames || widget.showFolder)
                  Positioned(
                    left: 0,
                    right: 0,
                    bottom: 0,
                    child: Container(
                      padding: const EdgeInsets.fromLTRB(7, 14, 7, 5),
                      decoration: const BoxDecoration(
                        gradient: LinearGradient(begin: Alignment.topCenter, end: Alignment.bottomCenter, colors: [Colors.transparent, Color(0xB0000000)]),
                      ),
                      child: Text(
                        widget.showFolder && !L.tileNames ? f.folder.split('\\').last : f.name,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: const TextStyle(color: Colors.white, fontSize: 11, fontWeight: FontWeight.w600),
                      ),
                    ),
                  ),
                if (widget.selected) ColoredBox(color: L.accent.withValues(alpha: 0.22)),
                if (widget.selected)
                  DecoratedBox(
                    decoration: BoxDecoration(
                      borderRadius: radius,
                      border: Border.all(color: L.accent, width: 3),
                    ),
                  ),
                if (widget.selecting)
                  Positioned(
                    right: 6,
                    top: 6,
                    child: AnimatedContainer(
                      duration: const Duration(milliseconds: 140),
                      width: 24,
                      height: 24,
                      decoration: BoxDecoration(
                        shape: BoxShape.circle,
                        gradient: widget.selected ? L.grad : null,
                        color: widget.selected ? null : Colors.black.withValues(alpha: 0.35),
                        border: Border.all(color: widget.selected ? Colors.transparent : Colors.white.withValues(alpha: 0.9), width: 2),
                      ),
                      child: widget.selected ? Icon(Icons.check_rounded, size: 16, color: L.onAccent) : null,
                    ),
                  ),
              ],
            ),
          ),
        );
      },
    );
  }
}

/// A video playing in its tile, muted and looping, over its thumbnail.
class _GridVideo extends StatefulWidget {
  const _GridVideo({required this.api, required this.file});
  final Api api;
  final FileItem file;
  @override
  State<_GridVideo> createState() => _GridVideoState();
}

class _GridVideoState extends State<_GridVideo> {
  VideoPlayerController? _c;

  @override
  void initState() {
    super.initState();
    final c = VideoPlayerController.networkUrl(Uri.parse(widget.api.rawUrl(widget.file.id)), httpHeaders: widget.api.headers);
    _c = c;
    c
        .initialize()
        .then((_) async {
          if (!mounted || _c != c) return;
          await c.setVolume(0);
          await c.setLooping(true);
          await c.play();
          if (mounted) setState(() {});
        })
        .catchError((Object _) {});
  }

  @override
  void dispose() {
    _c?.dispose();
    _c = null;
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final c = _c;
    if (c == null || !c.value.isInitialized) return const SizedBox.shrink();
    return FittedBox(
      fit: BoxFit.cover,
      clipBehavior: Clip.hardEdge,
      child: SizedBox(width: c.value.size.width, height: c.value.size.height, child: VideoPlayer(c)),
    );
  }
}

/// A ring for each tag, the first outermost.
class _Rings extends CustomPainter {
  _Rings(this.colours, this.radius);
  final List<Color> colours;
  final BorderRadius radius;

  @override
  void paint(Canvas canvas, Size size) {
    const w = 3.0;
    for (var i = 0; i < colours.length && i < 5; i++) {
      final inset = w / 2 + i * w;
      final r = Rect.fromLTWH(inset, inset, size.width - inset * 2, size.height - inset * 2);
      if (r.width <= 0 || r.height <= 0) break;
      canvas.drawRRect(
        RRect.fromRectAndRadius(r, Radius.circular(math.max(0, radius.topLeft.x - inset))),
        Paint()
          ..style = PaintingStyle.stroke
          ..strokeWidth = w
          ..color = colours[i],
      );
    }
  }

  @override
  bool shouldRepaint(_Rings old) =>
      old.colours.length != colours.length || !old.colours.asMap().entries.every((e) => colours.length > e.key && colours[e.key] == e.value);
}

/// A folder: its first picture, its name and what's in it.
class FolderCard extends StatelessWidget {
  const FolderCard({super.key, required this.api, required this.folder, required this.onTap, required this.onLongPress});
  final Api api;
  final FolderItem folder;
  final VoidCallback onTap, onLongPress;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final radius = BorderRadius.circular(L.corner.clamp(4, 22));
    final what = [
      if (folder.files > 0) count(folder.files, 'file', 'files'),
      if (folder.subfolders > 0) count(folder.subfolders, 'folder', 'folders'),
      if (folder.files == 0 && folder.subfolders == 0) 'Empty',
    ].join(' · ');
    return Material(
      color: S.panel,
      borderRadius: radius,
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        onLongPress: onLongPress,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Expanded(
              child: folder.cover >= 0 && Prefs.folderCovers
                  ? ThumbImage(
                      api: api,
                      file: FileItem(
                        id: folder.cover,
                        name: '',
                        folder: '',
                        ext: '',
                        kind: Kind.image,
                        size: 0,
                        w: 0,
                        h: 0,
                        dur: 0,
                        mtime: 0,
                        ctime: 0,
                        taken: 0,
                        added: 0,
                        level: null,
                        tags: {},
                        thumb: 1,
                      ),
                      cacheWidth: 420,
                    )
                  : ColoredBox(
                      color: S.raised,
                      child: Icon(Icons.folder_rounded, size: 40, color: L.accent.withValues(alpha: 0.8)),
                    ),
            ),
            Padding(
              padding: const EdgeInsets.fromLTRB(11, 8, 10, 9),
              child: Row(
                children: [
                  Icon(Icons.folder_rounded, size: 17, color: L.accent),
                  const SizedBox(width: 7),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          folder.name,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(color: S.text, fontWeight: FontWeight.w700, fontSize: 13.5),
                        ),
                        Text(
                          what,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(color: S.faint, fontSize: 11.5),
                        ),
                      ],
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

/// Justified rows: as many files in a row as fit at about [target] tall, the row then stretched to the full width.
List<List<int>> justifiedRows(List<FileItem> files, double width, double target, double gap) {
  final rows = <List<int>>[];
  var row = <int>[];
  var sum = 0.0;
  for (var i = 0; i < files.length; i++) {
    row.add(i);
    sum += files[i].aspect;
    final h = (width - gap * (row.length - 1)) / sum;
    if (h <= target) {
      rows.add(row);
      row = [];
      sum = 0;
    }
  }
  if (row.isNotEmpty) rows.add(row);
  return rows;
}
