import 'dart:async';

import 'package:material_ui/material_ui.dart';

import '../core/api.dart';
import '../core/conn.dart';
import '../core/models.dart';
import 'look.dart';

Surfaces get S => Look.I.s;
Look get L => Look.I;

/// A short message at the bottom. Errors stay longer and are red-edged.
void toast(BuildContext context, String text, {bool error = false, String? action, VoidCallback? onAction}) {
  final m = ScaffoldMessenger.maybeOf(context);
  if (m == null) return;
  m.hideCurrentSnackBar();
  m.showSnackBar(
    SnackBar(
      content: Row(
        children: [
          if (error)
            const Padding(
              padding: EdgeInsets.only(right: 10),
              child: Icon(Icons.error_outline_rounded, color: Look.danger, size: 20),
            ),
          Expanded(child: Text(text)),
        ],
      ),
      duration: Duration(milliseconds: error ? 6000 : 2600),
      action: action == null ? null : SnackBarAction(label: action, onPressed: onAction ?? () {}),
    ),
  );
}

/// The level colours come from the PC (Kestrel's Settings), so both show the same pills.
const levelNames = ['General', 'NSFW', 'Very'];
const levelLetters = ['G', 'N', 'V'];
Color levelColour(int l) {
  final cs = Conn.I.state?.levelColours;
  const fallback = ['#52d39a', '#f2b64c', '#f0616d'];
  return hex(cs != null && cs.length == 3 ? cs[l] : fallback[l]);
}

/// Text on a colour: dark or white.
Color textOn(Color c) => c.computeLuminance() > 0.45 ? const Color(0xFF0B0C0F) : Colors.white;

/// The progress of a job on the PC: bar, percentage, time so far and time left (and whether it's stuck).
class JobBar extends StatelessWidget {
  const JobBar(this.job, {super.key, this.compact = false});
  final Job job;
  final bool compact;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final pct = job.total > 0 ? (job.fraction * 100).floor() : null;
    final left = job.left == null ? 'working out time left' : '${clock(job.left!)} left';
    final line = [
      if (pct != null) '$pct%',
      if (job.total > 0) '${thousands(job.done)} of ${thousands(job.total)}',
      '${clock(job.elapsed)} so far',
      if (job.total > 0) left,
    ].join(' · ');
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      mainAxisSize: MainAxisSize.min,
      children: [
        Row(
          children: [
            Expanded(
              child: Text(
                job.name,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(fontWeight: FontWeight.w700, color: S.text, fontSize: 13),
              ),
            ),
            if (job.stalled) const Text('  no progress for a while', style: TextStyle(color: Look.warn, fontSize: 12)),
          ],
        ),
        const SizedBox(height: 6),
        ClipRRect(
          borderRadius: BorderRadius.circular(3),
          child: LinearProgressIndicator(
            value: job.total > 0 ? job.fraction : null,
            minHeight: 5,
            color: job.stalled ? Look.warn : L.accent,
            backgroundColor: S.raised2,
          ),
        ),
        const SizedBox(height: 5),
        Text(line, style: TextStyle(color: S.sec, fontSize: 12)),
        if (!compact && job.current.isNotEmpty)
          Text(
            job.current,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(color: S.faint, fontSize: 12),
          ),
      ],
    );
  }
}

/// What Kestrel on the PC is busy with, under the top bar. Hidden when it's idle.
class PcActivity extends StatelessWidget {
  const PcActivity({super.key});

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return ListenableBuilder(
      listenable: Conn.I,
      builder: (context, _) {
        final st = Conn.I.state;
        final job = st?.op ?? st?.scan;
        return AnimatedSize(
          duration: const Duration(milliseconds: 220),
          curve: Curves.easeOutCubic,
          child: job == null
              ? const SizedBox(width: double.infinity)
              : Container(
                  width: double.infinity,
                  margin: const EdgeInsets.fromLTRB(12, 2, 12, 8),
                  padding: const EdgeInsets.fromLTRB(14, 10, 14, 10),
                  decoration: BoxDecoration(
                    color: S.panel,
                    borderRadius: BorderRadius.circular(L.corner.clamp(6, 18)),
                    border: Border.all(color: S.line),
                  ),
                  child: JobBar(job, compact: true),
                ),
        );
      },
    );
  }
}

/// A file's thumbnail from the PC. One that isn't made yet is asked for again a few times (the PC makes it first).
class ThumbImage extends StatefulWidget {
  const ThumbImage({super.key, required this.api, required this.file, this.fit = BoxFit.cover, this.cacheWidth});
  final Api api;
  final FileItem file;
  final BoxFit fit;
  final int? cacheWidth;

  @override
  State<ThumbImage> createState() => _ThumbState();
}

class _ThumbState extends State<ThumbImage> {
  int _try = 0;
  Timer? _retry;

  @override
  void dispose() {
    _retry?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Image(
      image: ResizeImage.resizeIfNeeded(widget.cacheWidth, null, widget.api.thumbImage(widget.file.id, retry: _try)),
      fit: widget.fit,
      gaplessPlayback: true,
      filterQuality: FilterQuality.medium,
      frameBuilder: (context, child, frame, sync) => sync || frame != null
          ? AnimatedOpacity(opacity: frame == null ? 0 : 1, duration: const Duration(milliseconds: 160), child: child)
          : Placeholder2(kind: widget.file.kind),
      errorBuilder: (context, e, st) {
        if (_try < 6 && widget.file.thumb != 2) {
          _retry ??= Timer(Duration(milliseconds: 1500 + 1500 * _try), () {
            if (!mounted) return;
            setState(() {
              _try++;
              _retry = null;
            });
          });
        }
        return Placeholder2(kind: widget.file.kind, failed: _try >= 6 || widget.file.thumb == 2);
      },
    );
  }
}

class Placeholder2 extends StatelessWidget {
  const Placeholder2({super.key, required this.kind, this.failed = false});
  final Kind kind;
  final bool failed;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Container(
      color: S.raised,
      alignment: Alignment.center,
      child: Icon(
        failed
            ? Icons.broken_image_outlined
            : (kind == Kind.video
                  ? Icons.movie_outlined
                  : kind == Kind.gif
                  ? Icons.gif_box_outlined
                  : Icons.image_outlined),
        color: S.faint.withValues(alpha: 0.5),
        size: 22,
      ),
    );
  }
}

/// A small rounded pill: the level marks on tiles, chips, counts.
class Pill extends StatelessWidget {
  const Pill(this.text, {super.key, required this.colour, this.fg, this.small = false});
  final String text;
  final Color colour;
  final Color? fg;
  final bool small;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Container(
      padding: EdgeInsets.symmetric(horizontal: small ? 6 : 8, vertical: small ? 1.5 : 3),
      decoration: BoxDecoration(color: colour, borderRadius: BorderRadius.circular(99)),
      child: Text(
        text,
        style: TextStyle(color: fg ?? textOn(colour), fontSize: small ? 10.5 : 12, fontWeight: FontWeight.w800, height: 1.2),
      ),
    );
  }
}

/// The main action button: the accent gradient.
class GradButton extends StatelessWidget {
  const GradButton({super.key, required this.label, required this.onTap, this.icon, this.expand = false, this.busy = false});
  final String label;
  final VoidCallback? onTap;
  final IconData? icon;
  final bool expand, busy;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final enabled = onTap != null && !busy;
    final child = Row(
      mainAxisSize: expand ? MainAxisSize.max : MainAxisSize.min,
      mainAxisAlignment: MainAxisAlignment.center,
      children: [
        if (busy)
          Padding(
            padding: const EdgeInsets.only(right: 10),
            child: SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2, color: L.onAccent)),
          )
        else if (icon != null)
          Padding(
            padding: const EdgeInsets.only(right: 8),
            child: Icon(icon, size: 19, color: L.onAccent),
          ),
        Flexible(
          child: Text(
            label,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(color: L.onAccent, fontWeight: FontWeight.w800, fontSize: 15),
          ),
        ),
      ],
    );
    return Opacity(
      opacity: enabled ? 1 : 0.45,
      child: DecoratedBox(
        decoration: BoxDecoration(gradient: L.grad, borderRadius: BorderRadius.circular(L.corner.clamp(8, 26))),
        child: Material(
          type: MaterialType.transparency,
          child: InkWell(
            borderRadius: BorderRadius.circular(L.corner.clamp(8, 26)),
            onTap: enabled ? onTap : null,
            child: Padding(padding: const EdgeInsets.symmetric(horizontal: 20, vertical: 14), child: child),
          ),
        ),
      ),
    );
  }
}

/// A plain button on a raised surface.
class SoftButton extends StatelessWidget {
  const SoftButton({super.key, required this.label, required this.onTap, this.icon, this.danger = false, this.expand = false});
  final String label;
  final VoidCallback? onTap;
  final IconData? icon;
  final bool danger, expand;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final fg = danger ? Look.danger : S.text;
    return Opacity(
      opacity: onTap == null ? 0.45 : 1,
      child: Material(
        color: S.raised,
        borderRadius: BorderRadius.circular(L.corner.clamp(8, 26)),
        child: InkWell(
          borderRadius: BorderRadius.circular(L.corner.clamp(8, 26)),
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 13),
            child: Row(
              mainAxisSize: expand ? MainAxisSize.max : MainAxisSize.min,
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                if (icon != null)
                  Padding(
                    padding: const EdgeInsets.only(right: 8),
                    child: Icon(icon, size: 19, color: fg),
                  ),
                Flexible(
                  child: Text(
                    label,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(color: fg, fontWeight: FontWeight.w700, fontSize: 14.5),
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

/// A heading inside a sheet or a settings page.
class Head extends StatelessWidget {
  const Head(this.text, {super.key, this.trailing, this.top = 18});
  final String text;
  final Widget? trailing;
  final double top;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Padding(
      padding: EdgeInsets.fromLTRB(20, top, 16, 8),
      child: Row(
        children: [
          Expanded(
            child: Text(
              text.toUpperCase(),
              style: TextStyle(color: S.faint, fontSize: 11.5, fontWeight: FontWeight.w800, letterSpacing: 1.1),
            ),
          ),
          ?trailing,
        ],
      ),
    );
  }
}

/// A card that groups rows on a settings page.
class Group extends StatelessWidget {
  const Group({super.key, required this.children});
  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 14),
      child: Material(
        color: S.panel,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(L.corner.clamp(8, 22)),
          side: BorderSide(color: S.line),
        ),
        clipBehavior: Clip.antiAlias,
        child: Column(
          children: [
            for (var i = 0; i < children.length; i++) ...[if (i > 0) Divider(height: 1, thickness: 1, color: S.line, indent: 16), children[i]],
          ],
        ),
      ),
    );
  }
}

/// Asks before something that can't be undone. Returns true for yes.
Future<bool> confirm(BuildContext context, String title, String text, String action, {bool danger = true}) async {
  final r = await showDialog<bool>(
    context: context,
    builder: (c) => AlertDialog(
      title: Text(title, style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 19)),
      content: Text(text, style: TextStyle(color: S.sec, height: 1.4)),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(c, false),
          child: Text('Cancel', style: TextStyle(color: S.sec)),
        ),
        FilledButton(
          style: FilledButton.styleFrom(backgroundColor: danger ? Look.danger : L.accent, foregroundColor: danger ? Colors.white : L.onAccent),
          onPressed: () => Navigator.pop(c, true),
          child: Text(action, style: const TextStyle(fontWeight: FontWeight.w800)),
        ),
      ],
    ),
  );
  return r == true;
}

/// One line of text to fill in. [check] returns a problem to show, or null when it's fine.
Future<String?> askText(
  BuildContext context,
  String title,
  String value,
  String action, {
  String? note,
  String? Function(String)? check,
  bool selectStem = false,
}) {
  return showDialog<String>(
    context: context,
    builder: (c) => _AskText(title: title, value: value, action: action, note: note, check: check, selectStem: selectStem),
  );
}

class _AskText extends StatefulWidget {
  const _AskText({required this.title, required this.value, required this.action, this.note, this.check, required this.selectStem});
  final String title, value, action;
  final String? note;
  final String? Function(String)? check;
  final bool selectStem;

  @override
  State<_AskText> createState() => _AskTextState();
}

class _AskTextState extends State<_AskText> {
  late final TextEditingController _c = TextEditingController(text: widget.value);
  String? _problem;

  @override
  void initState() {
    super.initState();
    final dot = widget.value.lastIndexOf('.');
    _c.selection = TextSelection(baseOffset: 0, extentOffset: widget.selectStem && dot > 0 ? dot : widget.value.length);
  }

  void _go() {
    final v = _c.text.trim();
    final p = widget.check?.call(v);
    if (p != null) {
      setState(() => _problem = p);
      return;
    }
    Navigator.pop(context, v);
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return AlertDialog(
      title: Text(widget.title, style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 19)),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (widget.note != null)
            Padding(
              padding: const EdgeInsets.only(bottom: 12),
              child: Text(widget.note!, style: TextStyle(color: S.sec, height: 1.35)),
            ),
          TextField(controller: _c, autofocus: true, onSubmitted: (_) => _go(), textInputAction: TextInputAction.done),
          if (_problem != null)
            Padding(
              padding: const EdgeInsets.only(top: 8),
              child: Text(_problem!, style: const TextStyle(color: Look.danger)),
            ),
        ],
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: Text('Cancel', style: TextStyle(color: S.sec)),
        ),
        FilledButton(
          style: FilledButton.styleFrom(backgroundColor: L.accent, foregroundColor: L.onAccent),
          onPressed: _go,
          child: Text(widget.action, style: const TextStyle(fontWeight: FontWeight.w800)),
        ),
      ],
    );
  }
}

/// Why a file or folder name can't be used on Windows, or null.
String? nameProblem(String n) {
  if (n.trim().isEmpty) return 'Give it a name.';
  if (RegExp(r'[\\/:*?"<>|]').hasMatch(n)) return 'A name can\'t have \\ / : * ? " < > or | in it.';
  if (n.endsWith('.') || n.endsWith(' ')) return 'A name can\'t end with a dot or a space.';
  if (RegExp(r'^(con|prn|aux|nul|com\d|lpt\d)(\..*)?$', caseSensitive: false).hasMatch(n)) return 'Windows keeps that name for itself.';
  return null;
}

/// A round icon button on the bars.
class BarIcon extends StatelessWidget {
  const BarIcon(this.icon, {super.key, required this.onTap, this.tip, this.active = false, this.badge});
  final IconData icon;
  final VoidCallback? onTap;
  final String? tip;
  final bool active;
  final int? badge;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    Widget b = IconButton(
      onPressed: onTap,
      tooltip: tip,
      icon: Icon(icon, color: active ? L.accent : S.text, size: 24),
      style: IconButton.styleFrom(backgroundColor: active ? L.tint(0.16, S.ground) : null),
    );
    if (badge != null && badge! > 0) {
      b = Badge(label: Text('$badge'), backgroundColor: L.accent, textColor: L.onAccent, offset: const Offset(-4, 4), child: b);
    }
    return b;
  }
}
