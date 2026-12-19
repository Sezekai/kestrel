import 'package:material_ui/material_ui.dart';

import 'look.dart';
import 'widgets.dart';

/// The phone's look, separate from the PC app's: background, accent, font, corners, spacing, text size.
class LookPage extends StatelessWidget {
  const LookPage({super.key});

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: Look.I,
    builder: (context, _) {
      final l = Look.I;
      return Scaffold(
        backgroundColor: S.ground,
        appBar: AppBar(
          title: const Text('Look', style: TextStyle(fontWeight: FontWeight.w800)),
          actions: [
            TextButton(
              onPressed: () async {
                if (await confirm(context, 'Back to the default look?', 'Dusk, Kestrel\'s amber, Manrope, standard corners.', 'Reset', danger: false))
                  l.reset();
              },
              child: Text(
                'Reset',
                style: TextStyle(color: L.accent, fontWeight: FontWeight.w700),
              ),
            ),
          ],
        ),
        body: ListView(
          padding: const EdgeInsets.only(bottom: 32),
          children: [
            const _Preview(),
            const Head('Background'),
            SizedBox(
              height: 92,
              child: ListView(
                scrollDirection: Axis.horizontal,
                padding: const EdgeInsets.symmetric(horizontal: 12),
                children: [
                  for (final b in backgrounds)
                    _Swatch(
                      name: b.name,
                      on: l.bgId == b.id,
                      onTap: () {
                        l.bgId = b.id;
                        l.save();
                      },
                      child: Container(
                        decoration: BoxDecoration(
                          color: b.value.ground,
                          shape: BoxShape.circle,
                          border: Border.all(color: b.value.line2, width: 1.5),
                        ),
                        child: Center(
                          child: Container(
                            width: 18,
                            height: 18,
                            decoration: BoxDecoration(color: b.value.raised2, shape: BoxShape.circle),
                          ),
                        ),
                      ),
                    ),
                ],
              ),
            ),
            const Head('Accent'),
            SizedBox(
              height: 92,
              child: ListView(
                scrollDirection: Axis.horizontal,
                padding: const EdgeInsets.symmetric(horizontal: 12),
                children: [
                  for (final a in accents)
                    _Swatch(
                      name: a.name,
                      on: l.customAccent == null && l.accentId == a.id,
                      onTap: () {
                        l.accentId = a.id;
                        l.customAccent = null;
                        l.save();
                      },
                      child: Container(
                        decoration: BoxDecoration(
                          shape: BoxShape.circle,
                          gradient: LinearGradient(
                            colors: a.value.length == 1 ? [a.value.first, a.value.first] : a.value,
                            begin: Alignment.topLeft,
                            end: Alignment.bottomRight,
                          ),
                        ),
                      ),
                    ),
                ],
              ),
            ),
            const Head('Font'),
            Group(
              children: [
                for (final f in fonts)
                  ListTile(
                    title: Text(
                      f,
                      style: TextStyle(fontFamily: f, fontSize: 17, fontWeight: FontWeight.w600),
                    ),
                    subtitle: Text(
                      'Sort, tag and move from the sofa',
                      style: TextStyle(fontFamily: f, color: S.faint),
                    ),
                    trailing: l.font == f ? Icon(Icons.check_circle_rounded, color: L.accent) : null,
                    onTap: () {
                      l.font = f;
                      l.save();
                    },
                  ),
              ],
            ),
            const Head('Corners'),
            _Segments(
              options: cornerPresets,
              value: l.corner,
              onPick: (v) {
                l.corner = v;
                l.save();
              },
            ),
            const Head('Space between tiles'),
            _Segments(
              options: gapPresets,
              value: l.gap,
              onPick: (v) {
                l.gap = v;
                l.save();
              },
            ),
            const Head('Text size'),
            _Segments(
              options: textSizes,
              value: l.textScale,
              onPick: (v) {
                l.textScale = v;
                l.save();
              },
            ),
            const Head('Details'),
            Group(
              children: [
                SwitchListTile(
                  title: const Text('Names on tiles'),
                  value: l.tileNames,
                  onChanged: (v) {
                    l.tileNames = v;
                    l.save();
                  },
                ),
                SwitchListTile(
                  title: const Text('Raised bottom bar'),
                  subtitle: Text('The tag bar and tabs on a lighter panel', style: TextStyle(color: S.faint, fontSize: 12.5)),
                  value: l.solidBars,
                  onChanged: (v) {
                    l.solidBars = v;
                    l.save();
                  },
                ),
              ],
            ),
          ],
        ),
      );
    },
  );
}

class _Swatch extends StatelessWidget {
  const _Swatch({required this.name, required this.on, required this.onTap, required this.child});
  final String name;
  final bool on;
  final VoidCallback onTap;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return GestureDetector(
      onTap: onTap,
      child: SizedBox(
        width: 76,
        child: Column(
          children: [
            Container(
              width: 54,
              height: 54,
              padding: const EdgeInsets.all(3),
              decoration: BoxDecoration(
                shape: BoxShape.circle,
                border: Border.all(color: on ? L.accent : Colors.transparent, width: 2.5),
              ),
              child: child,
            ),
            const SizedBox(height: 6),
            Text(
              name,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(color: on ? S.text : S.faint, fontSize: 11.5, fontWeight: on ? FontWeight.w800 : FontWeight.w500),
            ),
          ],
        ),
      ),
    );
  }
}

class _Segments extends StatelessWidget {
  const _Segments({required this.options, required this.value, required this.onPick});
  final List<(String, double)> options;
  final double value;
  final ValueChanged<double> onPick;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 14),
      child: Row(
        children: [
          for (var i = 0; i < options.length; i++) ...[
            if (i > 0) const SizedBox(width: 6),
            Expanded(
              child: Material(
                color: (options[i].$2 - value).abs() < 0.01 ? L.tint(0.26) : S.raised,
                borderRadius: BorderRadius.circular(L.corner.clamp(6, 16)),
                child: InkWell(
                  borderRadius: BorderRadius.circular(L.corner.clamp(6, 16)),
                  onTap: () => onPick(options[i].$2),
                  child: Padding(
                    padding: const EdgeInsets.symmetric(vertical: 12),
                    child: Text(
                      options[i].$1,
                      textAlign: TextAlign.center,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(color: (options[i].$2 - value).abs() < 0.01 ? S.text : S.sec, fontWeight: FontWeight.w700, fontSize: 12.5),
                    ),
                  ),
                ),
              ),
            ),
          ],
        ],
      ),
    );
  }
}

/// A small sample of the grid in the chosen look.
class _Preview extends StatelessWidget {
  const _Preview();

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final r = BorderRadius.circular((L.corner * 0.7).clamp(0, 18));
    Widget tile(double aspect, List<Color> grad, {int? level, List<Color> rings = const [], bool sel = false}) => AspectRatio(
      aspectRatio: aspect,
      child: ClipRRect(
        borderRadius: r,
        child: Stack(
          fit: StackFit.expand,
          children: [
            DecoratedBox(
              decoration: BoxDecoration(
                gradient: LinearGradient(colors: grad, begin: Alignment.topLeft, end: Alignment.bottomRight),
              ),
            ),
            for (var i = 0; i < rings.length; i++)
              Padding(
                padding: EdgeInsets.all(i * 3.0),
                child: DecoratedBox(
                  decoration: BoxDecoration(
                    borderRadius: r,
                    border: Border.all(color: rings[i], width: 3),
                  ),
                ),
              ),
            if (level != null) Positioned(left: 6, top: 6, child: Pill(levelNames[level], colour: levelColour(level), small: true)),
            if (sel)
              DecoratedBox(
                decoration: BoxDecoration(
                  color: L.accent.withValues(alpha: 0.22),
                  borderRadius: r,
                  border: Border.all(color: L.accent, width: 3),
                ),
              ),
          ],
        ),
      ),
    );
    final g = L.gap;
    return Container(
      margin: const EdgeInsets.fromLTRB(14, 6, 14, 0),
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: S.panel,
        borderRadius: BorderRadius.circular(L.corner.clamp(8, 22)),
        border: Border.all(color: S.line),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Text(
                'Twitter',
                style: TextStyle(color: S.text, fontWeight: FontWeight.w800, fontSize: 18),
              ),
              const Spacer(),
              Pill('3 selected', colour: L.accent, fg: L.onAccent),
            ],
          ),
          const SizedBox(height: 10),
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Expanded(
                child: Column(
                  children: [
                    tile(0.75, const [Color(0xFF3B4A6B), Color(0xFF8A6FB0)], level: 0, rings: [hex('#ff6fb1')]),
                    SizedBox(height: g),
                    tile(1.3, const [Color(0xFF6B3B3B), Color(0xFFE0A060)]),
                  ],
                ),
              ),
              SizedBox(width: g),
              Expanded(
                child: Column(
                  children: [
                    tile(1.1, const [Color(0xFF2F5A55), Color(0xFF9BD0B0)], level: 1, sel: true),
                    SizedBox(height: g),
                    tile(0.8, const [Color(0xFF4A3B6B), Color(0xFF5AA8FF)], rings: [hex('#2fe0c0'), hex('#ffbf5a')]),
                  ],
                ),
              ),
              SizedBox(width: g),
              Expanded(
                child: Column(
                  children: [
                    tile(0.66, const [Color(0xFF6B5A3B), Color(0xFFFF8A5C)], level: 2, sel: true),
                    SizedBox(height: g),
                    tile(1.2, const [Color(0xFF3B6B4A), Color(0xFFB6F05A)]),
                  ],
                ),
              ),
            ],
          ),
          const SizedBox(height: 12),
          Row(
            children: [
              Expanded(
                child: GradButton(label: 'Move here', icon: Icons.drive_file_move_outline, onTap: () {}, expand: true),
              ),
            ],
          ),
        ],
      ),
    );
  }
}
