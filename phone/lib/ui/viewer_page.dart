import 'dart:async';
import 'dart:math' as math;

import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';
import 'package:video_player/video_player.dart';

import '../core/api.dart';
import '../core/models.dart';
import '../core/place.dart';
import '../core/prefs.dart';
import 'look.dart';
import 'move_sheet.dart';
import 'tags_sheet.dart';
import 'widgets.dart';

/// The viewer: swipe between files, pinch or double-tap to zoom, swipe down to close. Videos play (sound, scrubbing, looping)
/// and GIFs move. Tap to show or hide the bars; the bottom bar tags the file on screen.
class ViewerPage extends StatefulWidget {
  const ViewerPage({super.key, required this.model, required this.start});
  final PlaceModel model;
  final int start;

  @override
  State<ViewerPage> createState() => _ViewerPageState();
}

class _ViewerPageState extends State<ViewerPage> {
  late final PageController _pages = PageController(initialPage: widget.start);
  late int _index = widget.start;
  bool _chrome = true;
  bool _zoomed = false;
  double _drag = 0;
  bool _muted = Prefs.muted;

  PlaceModel get m => widget.model;
  List<FileItem> get files => m.files;
  FileItem? get current => _index >= 0 && _index < files.length ? files[_index] : null;

  @override
  void initState() {
    super.initState();
    m.addListener(_changed);
    SystemChrome.setEnabledSystemUIMode(SystemUiMode.edgeToEdge);
  }

  @override
  void dispose() {
    m.removeListener(_changed);
    _pages.dispose();
    super.dispose();
  }

  void _changed() {
    if (!mounted) return;
    if (files.isEmpty) {
      Navigator.of(context).maybePop();
      return;
    }
    if (_index >= files.length) _index = files.length - 1;
    setState(() {});
  }

  void _toggleChrome() => setState(() => _chrome = !_chrome);

  Future<void> _level(int l) async {
    final f = current;
    if (f == null) return;
    if (Prefs.haptics) HapticFeedback.selectionClick();
    final err = await m.toggleLevel(l, [f]);
    if (err != null && mounted) toast(context, err, error: true);
  }

  Future<void> _tag(Tag t) async {
    final f = current;
    if (f == null) return;
    if (Prefs.haptics) HapticFeedback.selectionClick();
    final err = await m.toggleTag(t, [f]);
    if (err != null && mounted) toast(context, err, error: true);
  }

  Future<void> _delete() async {
    final f = current;
    if (f == null) return;
    if (Prefs.askDelete && !await confirm(context, 'Delete ${f.name}?', 'It goes to the Recycle Bin on the PC.', 'Delete')) return;
    final r = await m.delete([f]);
    if (mounted) toast(context, r.ok ? 'Sent ${f.name} to the Recycle Bin.' : r.message, error: !r.ok);
  }

  Future<void> _rename() async {
    final f = current;
    if (f == null) return;
    final name = await askText(context, 'Rename', f.name, 'Rename', note: 'It keeps its level and tags.', selectStem: true, check: nameProblem);
    if (name == null || name == f.name) return;
    final r = await m.rename(f, name);
    if (mounted) toast(context, r.message, error: !r.ok);
  }

  Future<void> _openOnPc() async {
    final f = current;
    if (f == null) return;
    try {
      final r = await m.api.openOnPc(f.id);
      if (mounted) toast(context, r.message, error: !r.ok);
    } on ApiError catch (e) {
      if (mounted) toast(context, e.message, error: true);
    }
  }

  void _info() {
    final f = current;
    if (f == null) return;
    showModalBottomSheet<void>(
      useRootNavigator: true,
      context: context,
      isScrollControlled: true,
      builder: (c) => _InfoSheet(file: f, model: m, onLevel: _level, onTag: _tag),
    );
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final f = current;
    final pad = MediaQuery.paddingOf(context);
    final fade = (1 - (_drag.abs() / 400)).clamp(0.0, 1.0);
    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: SystemUiOverlayStyle.light.copyWith(statusBarColor: Colors.transparent, systemNavigationBarColor: Colors.black),
      child: PopScope(
        child: Scaffold(
          backgroundColor: Colors.black.withValues(alpha: fade),
          body: Stack(
            children: [
              // the files, swiped sideways; swiped down (when not zoomed) to close
              GestureDetector(
                onVerticalDragUpdate: _zoomed ? null : (d) => setState(() => _drag += d.delta.dy),
                onVerticalDragEnd: _zoomed
                    ? null
                    : (d) {
                        if (_drag.abs() > 140 || d.velocity.pixelsPerSecond.dy.abs() > 900) {
                          Navigator.of(context).maybePop();
                        } else {
                          setState(() => _drag = 0);
                        }
                      },
                child: Transform.translate(
                  offset: Offset(0, _drag),
                  child: Transform.scale(
                    scale: 1 - (_drag.abs() / 2400).clamp(0.0, 0.2),
                    child: PageView.builder(
                      controller: _pages,
                      physics: _zoomed ? const NeverScrollableScrollPhysics() : const PageScrollPhysics(),
                      itemCount: files.length,
                      onPageChanged: (i) => setState(() {
                        _index = i;
                        _zoomed = false;
                      }),
                      itemBuilder: (c, i) {
                        final file = files[i];
                        return _Page(
                          key: ValueKey(file.id),
                          api: m.api,
                          file: file,
                          active: i == _index,
                          muted: _muted,
                          chrome: _chrome,
                          onMute: (v) => setState(() {
                            _muted = v;
                            Prefs.muted = v;
                          }),
                          onTap: _toggleChrome,
                          onZoom: (z) {
                            if (z != _zoomed) setState(() => _zoomed = z);
                          },
                          onOpenOnPc: _openOnPc,
                        );
                      },
                    ),
                  ),
                ),
              ),
              // the top bar
              AnimatedPositioned(
                duration: const Duration(milliseconds: 180),
                top: _chrome && _drag == 0 ? 0 : -(pad.top + 80),
                left: 0,
                right: 0,
                child: Container(
                  padding: EdgeInsets.fromLTRB(4, pad.top + 2, 4, 14),
                  decoration: const BoxDecoration(
                    gradient: LinearGradient(begin: Alignment.topCenter, end: Alignment.bottomCenter, colors: [Color(0xCC000000), Colors.transparent]),
                  ),
                  child: Row(
                    children: [
                      IconButton(
                        icon: const Icon(Icons.arrow_back_rounded, color: Colors.white),
                        onPressed: () => Navigator.of(context).maybePop(),
                      ),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              f?.name ?? '',
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w700, fontSize: 15),
                            ),
                            Text(
                              '${thousands(_index + 1)} of ${thousands(files.length)}${f == null ? '' : ' · ${f.w > 0 ? '${f.w}×${f.h} · ' : ''}${sizeText(f.size)}'}',
                              style: const TextStyle(color: Colors.white70, fontSize: 12),
                            ),
                          ],
                        ),
                      ),
                      if (f != null)
                        IconButton(
                          tooltip: m.selected.contains(f.id) ? 'Selected' : 'Select',
                          icon: Icon(
                            m.selected.contains(f.id) ? Icons.check_circle_rounded : Icons.radio_button_unchecked_rounded,
                            color: m.selected.contains(f.id) ? L.accent : Colors.white,
                          ),
                          onPressed: () => m.toggle(f.id),
                        ),
                      PopupMenuButton<String>(
                        icon: const Icon(Icons.more_vert_rounded, color: Colors.white),
                        onSelected: (v) {
                          switch (v) {
                            case 'info':
                              _info();
                            case 'rename':
                              _rename();
                            case 'pc':
                              _openOnPc();
                            case 'tags':
                              showTagsSheet(context, m);
                          }
                        },
                        itemBuilder: (c) => const [
                          PopupMenuItem(value: 'info', child: Text('Details')),
                          PopupMenuItem(value: 'rename', child: Text('Rename')),
                          PopupMenuItem(value: 'pc', child: Text('Open on the PC')),
                          PopupMenuItem(value: 'tags', child: Text('Edit tags')),
                        ],
                      ),
                    ],
                  ),
                ),
              ),
              // the bottom bar: level, tags, actions
              AnimatedPositioned(
                duration: const Duration(milliseconds: 180),
                bottom: _chrome && _drag == 0 ? 0 : -(pad.bottom + 170),
                left: 0,
                right: 0,
                child: Container(
                  padding: EdgeInsets.only(bottom: pad.bottom + 4, top: 26),
                  decoration: const BoxDecoration(
                    gradient: LinearGradient(begin: Alignment.bottomCenter, end: Alignment.topCenter, colors: [Color(0xE6000000), Colors.transparent]),
                  ),
                  child: f == null
                      ? null
                      : Column(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            SizedBox(
                              height: 42,
                              child: ListView(
                                scrollDirection: Axis.horizontal,
                                padding: const EdgeInsets.symmetric(horizontal: 10),
                                children: [
                                  for (var lv = 0; lv < 3; lv++)
                                    _ViewerTag(label: levelNames[lv], colour: levelColour(lv), on: f.level == lv, onTap: () => _level(lv)),
                                  if (m.tags.isNotEmpty)
                                    Container(width: 1, margin: const EdgeInsets.symmetric(horizontal: 6, vertical: 8), color: Colors.white24),
                                  for (final t in m.tags) _ViewerTag(label: t.name, colour: hex(t.colour), on: f.tags.contains(t.id), onTap: () => _tag(t)),
                                ],
                              ),
                            ),
                            const SizedBox(height: 4),
                            Row(
                              children: [
                                _VAction(Icons.info_outline_rounded, 'Details', _info),
                                _VAction(Icons.drive_file_move_outline, 'Move to', () => showMoveSheet(context, m, [f], true)),
                                _VAction(Icons.file_copy_outlined, 'Copy to', () => showMoveSheet(context, m, [f], false)),
                                _VAction(Icons.delete_outline_rounded, 'Delete', _delete, danger: true),
                              ],
                            ),
                          ],
                        ),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _ViewerTag extends StatelessWidget {
  const _ViewerTag({required this.label, required this.colour, required this.on, required this.onTap});
  final String label;
  final Color colour;
  final bool on;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Padding(
      padding: const EdgeInsets.only(right: 6),
      child: Material(
        color: on ? colour : Colors.white.withValues(alpha: 0.1),
        borderRadius: BorderRadius.circular(99),
        child: InkWell(
          borderRadius: BorderRadius.circular(99),
          onTap: onTap,
          child: Container(
            padding: const EdgeInsets.symmetric(horizontal: 13),
            alignment: Alignment.center,
            decoration: BoxDecoration(
              borderRadius: BorderRadius.circular(99),
              border: Border.all(color: on ? colour : colour.withValues(alpha: 0.75), width: 1.4),
            ),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Icon(on ? Icons.check_rounded : Icons.add_rounded, size: 15, color: on ? textOn(colour) : colour),
                const SizedBox(width: 5),
                Text(
                  label,
                  style: TextStyle(color: on ? textOn(colour) : Colors.white, fontWeight: FontWeight.w700, fontSize: 13),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _VAction extends StatelessWidget {
  const _VAction(this.icon, this.label, this.onTap, {this.danger = false});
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
          padding: const EdgeInsets.symmetric(vertical: 7),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(icon, color: danger ? const Color(0xFFFF7A84) : Colors.white, size: 23),
              const SizedBox(height: 3),
              Text(
                label,
                style: TextStyle(color: danger ? const Color(0xFFFF7A84) : Colors.white70, fontSize: 11.5, fontWeight: FontWeight.w700),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

/// One file in the viewer.
class _Page extends StatefulWidget {
  const _Page({
    super.key,
    required this.api,
    required this.file,
    required this.active,
    required this.muted,
    required this.chrome,
    required this.onMute,
    required this.onTap,
    required this.onZoom,
    required this.onOpenOnPc,
  });
  final Api api;
  final FileItem file;
  final bool active, muted, chrome;
  final ValueChanged<bool> onMute, onZoom;
  final VoidCallback onTap, onOpenOnPc;

  @override
  State<_Page> createState() => _PageState();
}

class _PageState extends State<_Page> {
  final _t = TransformationController();
  bool _full = Prefs.quality == 'original';
  TapDownDetails? _tap;

  @override
  void initState() {
    super.initState();
    _t.addListener(() {
      final s = _t.value.getMaxScaleOnAxis();
      widget.onZoom(s > 1.02);
      if (s > 1.6 && !_full && widget.file.kind == Kind.image) setState(() => _full = true);
    });
  }

  @override
  void didUpdateWidget(_Page old) {
    super.didUpdateWidget(old);
    if (!widget.active && old.active) _t.value = Matrix4.identity();
  }

  @override
  void dispose() {
    _t.dispose();
    super.dispose();
  }

  void _doubleTap() {
    if (_t.value.getMaxScaleOnAxis() > 1.02) {
      _t.value = Matrix4.identity();
      return;
    }
    final p = _tap?.localPosition ?? Offset.zero;
    const s = 2.6;
    _t.value = Matrix4.identity()
      ..translateByDouble(-p.dx * (s - 1), -p.dy * (s - 1), 0, 1)
      ..scaleByDouble(s, s, 1, 1);
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final f = widget.file;
    if (f.isVideo) {
      return GestureDetector(
        onTap: widget.onTap,
        child: f.playsOnPhone
            ? _Video(api: widget.api, file: f, active: widget.active, muted: widget.muted, chrome: widget.chrome, onMute: widget.onMute)
            : _CantPlay(api: widget.api, file: f, onOpenOnPc: widget.onOpenOnPc),
      );
    }
    final size = MediaQuery.sizeOf(context);
    final dpr = MediaQuery.devicePixelRatioOf(context);
    final max = (math.max(size.width, size.height) * dpr).round().clamp(1080, 3200);
    final image = f.isGif || _full ? widget.api.rawImage(f.id) : widget.api.viewImage(f.id, max);
    return GestureDetector(
      onTap: widget.onTap,
      onDoubleTapDown: (d) => _tap = d,
      onDoubleTap: _doubleTap,
      child: InteractiveViewer(
        transformationController: _t,
        minScale: 1,
        maxScale: 10,
        child: SizedBox.expand(
          child: Image(
            image: image,
            fit: BoxFit.contain,
            gaplessPlayback: true,
            filterQuality: FilterQuality.medium,
            loadingBuilder: (c, child, p) => p == null
                ? child
                : Stack(
                    fit: StackFit.expand,
                    children: [
                      ThumbImage(api: widget.api, file: f, fit: BoxFit.contain),
                      Center(
                        child: SizedBox(
                          width: 34,
                          height: 34,
                          child: CircularProgressIndicator(
                            strokeWidth: 3,
                            color: Colors.white70,
                            value: p.expectedTotalBytes == null ? null : p.cumulativeBytesLoaded / p.expectedTotalBytes!,
                          ),
                        ),
                      ),
                    ],
                  ),
            errorBuilder: (c, e, s) => Stack(
              fit: StackFit.expand,
              children: [
                ThumbImage(api: widget.api, file: f, fit: BoxFit.contain),
                const Center(child: Icon(Icons.broken_image_outlined, color: Colors.white54, size: 40)),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _CantPlay extends StatelessWidget {
  const _CantPlay({required this.api, required this.file, required this.onOpenOnPc});
  final Api api;
  final FileItem file;
  final VoidCallback onOpenOnPc;

  @override
  Widget build(BuildContext context) => Stack(
    fit: StackFit.expand,
    children: [
      Opacity(
        opacity: 0.35,
        child: ThumbImage(api: api, file: file, fit: BoxFit.contain),
      ),
      Center(
        child: Padding(
          padding: const EdgeInsets.all(32),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              const Icon(Icons.videocam_off_outlined, color: Colors.white70, size: 40),
              const SizedBox(height: 12),
              Text(
                'Android can\'t play ${file.ext.toUpperCase()} videos. You can still tag, move and delete it here.',
                textAlign: TextAlign.center,
                style: const TextStyle(color: Colors.white, fontSize: 15, height: 1.4),
              ),
              const SizedBox(height: 16),
              GradButton(label: 'Play it on the PC', icon: Icons.computer_rounded, onTap: onOpenOnPc),
            ],
          ),
        ),
      ),
    ],
  );
}

/// A video, streamed from the PC. Only the one on screen has a player.
class _Video extends StatefulWidget {
  const _Video({required this.api, required this.file, required this.active, required this.muted, required this.chrome, required this.onMute});
  final Api api;
  final FileItem file;
  final bool active, muted, chrome;
  final ValueChanged<bool> onMute;

  @override
  State<_Video> createState() => _VideoState();
}

class _VideoState extends State<_Video> {
  VideoPlayerController? _c;
  String? _error;
  bool _scrubbing = false;

  @override
  void initState() {
    super.initState();
    if (widget.active) _start();
  }

  @override
  void didUpdateWidget(_Video old) {
    super.didUpdateWidget(old);
    if (widget.active && !old.active) _start();
    if (!widget.active && old.active) _stop();
    if (widget.muted != old.muted) _c?.setVolume(widget.muted ? 0 : 1);
  }

  @override
  void dispose() {
    _stop();
    super.dispose();
  }

  Future<void> _start() async {
    if (_c != null) return;
    final c = VideoPlayerController.networkUrl(Uri.parse(widget.api.rawUrl(widget.file.id)), httpHeaders: widget.api.headers);
    _c = c;
    c.addListener(_tick);
    try {
      await c.initialize();
      await c.setLooping(Prefs.loop);
      await c.setVolume(widget.muted ? 0 : 1);
      if (Prefs.autoplay && widget.active) await c.play();
    } catch (e) {
      if (mounted) setState(() => _error = 'This video couldn\'t be played on the phone.');
    }
    if (mounted) setState(() {});
  }

  void _stop() {
    final c = _c;
    _c = null;
    c?.removeListener(_tick);
    c?.dispose();
  }

  void _tick() {
    if (mounted && !_scrubbing) setState(() {});
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final c = _c;
    final ready = c != null && c.value.isInitialized;
    return Stack(
      fit: StackFit.expand,
      children: [
        if (!ready) ThumbImage(api: widget.api, file: widget.file, fit: BoxFit.contain),
        if (ready)
          Center(
            child: AspectRatio(aspectRatio: c.value.aspectRatio, child: VideoPlayer(c)),
          ),
        if (!ready && _error == null && widget.active) const Center(child: CircularProgressIndicator(color: Colors.white70)),
        if (_error != null)
          Center(
            child: Text(_error!, style: const TextStyle(color: Colors.white)),
          ),
        if (ready && (widget.chrome || !c.value.isPlaying))
          Center(
            child: GestureDetector(
              onTap: () => c.value.isPlaying ? c.pause() : c.play(),
              child: Container(
                width: 68,
                height: 68,
                decoration: BoxDecoration(color: Colors.black.withValues(alpha: 0.45), shape: BoxShape.circle),
                child: Icon(c.value.isPlaying ? Icons.pause_rounded : Icons.play_arrow_rounded, color: Colors.white, size: 42),
              ),
            ),
          ),
        if (ready && widget.chrome)
          Positioned(
            left: 0,
            right: 0,
            bottom: MediaQuery.paddingOf(context).bottom + 128,
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 14),
              child: Row(
                children: [
                  Text(
                    clock(c.value.position.inMilliseconds / 1000),
                    style: const TextStyle(color: Colors.white, fontSize: 12, fontFeatures: [FontFeature.tabularFigures()]),
                  ),
                  Expanded(
                    child: SliderTheme(
                      data: SliderTheme.of(
                        context,
                      ).copyWith(trackHeight: 3, thumbShape: const RoundSliderThumbShape(enabledThumbRadius: 7), overlayShape: SliderComponentShape.noOverlay),
                      child: Padding(
                        padding: const EdgeInsets.symmetric(horizontal: 12),
                        child: Slider(
                          value: c.value.duration.inMilliseconds == 0 ? 0 : (c.value.position.inMilliseconds / c.value.duration.inMilliseconds).clamp(0.0, 1.0),
                          onChangeStart: (_) => _scrubbing = true,
                          onChanged: (v) {
                            c.seekTo(Duration(milliseconds: (v * c.value.duration.inMilliseconds).round()));
                            setState(() {});
                          },
                          onChangeEnd: (_) => _scrubbing = false,
                        ),
                      ),
                    ),
                  ),
                  Text(clock(c.value.duration.inMilliseconds / 1000), style: const TextStyle(color: Colors.white, fontSize: 12)),
                  IconButton(
                    icon: Icon(widget.muted ? Icons.volume_off_rounded : Icons.volume_up_rounded, color: Colors.white),
                    onPressed: () => widget.onMute(!widget.muted),
                  ),
                ],
              ),
            ),
          ),
      ],
    );
  }
}

/// Everything about a file, with its level and tags to change.
class _InfoSheet extends StatefulWidget {
  const _InfoSheet({required this.file, required this.model, required this.onLevel, required this.onTag});
  final FileItem file;
  final PlaceModel model;
  final Future<void> Function(int) onLevel;
  final Future<void> Function(Tag) onTag;

  @override
  State<_InfoSheet> createState() => _InfoSheetState();
}

class _InfoSheetState extends State<_InfoSheet> {
  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final f = widget.file;
    final mp = f.w * f.h / 1000000;
    Widget row(String k, String v) => Padding(
      padding: const EdgeInsets.symmetric(horizontal: 20, vertical: 6),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SizedBox(
            width: 110,
            child: Text(k, style: TextStyle(color: S.faint, fontSize: 13.5)),
          ),
          Expanded(
            child: SelectableText(v, style: TextStyle(color: S.text, fontSize: 14)),
          ),
        ],
      ),
    );
    return ConstrainedBox(
      constraints: BoxConstraints(maxHeight: MediaQuery.sizeOf(context).height * 0.85),
      child: SafeArea(
        child: ListView(
          shrinkWrap: true,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 0, 20, 8),
              child: Text(
                f.name,
                style: TextStyle(color: S.text, fontSize: 18, fontWeight: FontWeight.w800),
              ),
            ),
            row('Folder', f.folder),
            row('Size', sizeText(f.size)),
            if (f.w > 0) row('Resolution', '${f.w} × ${f.h}  (${mp.toStringAsFixed(mp >= 10 ? 0 : 1)} MP)'),
            row(
              'Type',
              '${f.ext.toUpperCase()} ${switch (f.kind) {
                Kind.image => 'picture',
                Kind.gif => 'GIF',
                Kind.video => 'video',
              }}',
            ),
            if (f.isVideo && f.dur > 0) row('Length', clock(f.dur)),
            row('Modified', dateText(f.mtime)),
            row('Created', dateText(f.ctime)),
            if (f.taken > 0) row('Taken', dateText(f.taken)),
            row('Added', dateText(f.added)),
            const Head('Level'),
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: 16),
              child: Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  for (var lv = 0; lv < 3; lv++)
                    ChoiceChip(
                      label: Text(levelNames[lv]),
                      selected: f.level == lv,
                      selectedColor: levelColour(lv),
                      labelStyle: TextStyle(color: f.level == lv ? textOn(levelColour(lv)) : S.text, fontWeight: FontWeight.w700),
                      onSelected: (_) async {
                        await widget.onLevel(lv);
                        if (mounted) setState(() {});
                      },
                    ),
                ],
              ),
            ),
            if (widget.model.tags.isNotEmpty) ...[
              const Head('Tags'),
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: 16),
                child: Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    for (final t in widget.model.tags)
                      FilterChip(
                        label: Text(t.name),
                        selected: f.tags.contains(t.id),
                        selectedColor: hex(t.colour),
                        checkmarkColor: textOn(hex(t.colour)),
                        labelStyle: TextStyle(color: f.tags.contains(t.id) ? textOn(hex(t.colour)) : S.text, fontWeight: FontWeight.w700),
                        side: BorderSide(color: hex(t.colour)),
                        onSelected: (_) async {
                          await widget.onTag(t);
                          if (mounted) setState(() {});
                        },
                      ),
                  ],
                ),
              ),
            ],
            const SizedBox(height: 20),
          ],
        ),
      ),
    );
  }
}
