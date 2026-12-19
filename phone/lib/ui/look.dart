import 'dart:math' as math;

import 'package:material_ui/material_ui.dart';

import '../core/store.dart';

/// The phone's own look (Settings › Look), kept on the phone and separate from the PC app's. Every colour on screen comes
/// from these tokens.

Color hex(String s, [Color fallback = const Color(0xFF9B86FF)]) {
  var h = s.trim().replaceAll('#', '');
  if (h.length == 3) h = h.split('').map((c) => '$c$c').join();
  if (h.length != 6) return fallback;
  final v = int.tryParse(h, radix: 16);
  return v == null ? fallback : Color(0xFF000000 | v);
}

String toHex(Color c) => '#${(c.toARGB32() & 0xFFFFFF).toRadixString(16).padLeft(6, '0')}';

double contrast(Color a, Color b) {
  final la = a.computeLuminance(), lb = b.computeLuminance();
  return (math.max(la, lb) + 0.05) / (math.min(la, lb) + 0.05);
}

class Surfaces {
  const Surfaces(this.ground, this.panel, this.raised, this.raised2, this.field, this.line, this.line2, this.text, this.sec, this.faint, this.stage);
  final Color ground, panel, raised, raised2, field, line, line2, text, sec, faint, stage;
  bool get light => ground.computeLuminance() > 0.4;
}

class Preset<T> {
  const Preset(this.id, this.name, this.value);
  final String id, name;
  final T value;
}

Surfaces _s(String g, String p, String r, String r2, String f, String l, String l2, String t, String s, String fa, String st) =>
    Surfaces(hex(g), hex(p), hex(r), hex(r2), hex(f), hex(l), hex(l2), hex(t), hex(s), hex(fa), hex(st));

final backgrounds = <Preset<Surfaces>>[
  Preset('dusk', 'Dusk', _s('#0e0b0a', '#171311', '#211b18', '#2c2420', '#0a0807', '#2a221e', '#3b302a', '#f4eee9', '#bcb0a6', '#968a80', '#000000')),
  Preset('oled', 'OLED black', _s('#000000', '#0b0b0c', '#151517', '#1f1f22', '#050506', '#1c1c1f', '#2b2b2f', '#eeeef0', '#a5a5ab', '#85858b', '#000000')),
  Preset('obsidian', 'Obsidian', _s('#0a0a0b', '#111113', '#19191c', '#232327', '#070708', '#212125', '#2e2e33', '#ececee', '#a0a0a7', '#7d7d84', '#040405')),
  Preset('midnight', 'Midnight', _s('#0c0e15', '#121521', '#1a1e2d', '#252a3d', '#0a0c12', '#232839', '#30364b', '#e8eaf2', '#9ba1b6', '#7b8095', '#07080d')),
  Preset('ink', 'Ink blue', _s('#08101f', '#0e1829', '#152237', '#1d2d47', '#060c17', '#1b2840', '#273754', '#e6edf8', '#94a3bd', '#76849b', '#040912')),
  Preset('aubergine', 'Aubergine', _s('#110d16', '#18121f', '#21192b', '#2c2239', '#0c0910', '#2a2135', '#3a2e48', '#efe9f5', '#a99cb8', '#887c95', '#08060b')),
  Preset('wine', 'Wine', _s('#140b0e', '#1c1014', '#26161c', '#321e25', '#0f0709', '#2e1b21', '#3f262e', '#f3e9eb', '#b39aa1', '#917c82', '#0a0507')),
  Preset('forest', 'Forest', _s('#0b110d', '#111912', '#18231a', '#212e23', '#080c09', '#1d2a20', '#29392c', '#e8f1ea', '#97ab9b', '#758678', '#050906')),
  Preset('teal', 'Deep teal', _s('#0a1214', '#101a1d', '#172427', '#203033', '#070e10', '#1d2b2e', '#29393d', '#e5f0ef', '#93aaa8', '#738887', '#050b0c')),
  Preset('mocha', 'Mocha', _s('#13110f', '#1a1715', '#231f1c', '#2e2925', '#0e0c0b', '#2b2622', '#3a332e', '#efebe6', '#ada49b', '#898078', '#090807')),
  Preset('slate', 'Slate', _s('#151a21', '#1b2129', '#232b35', '#2d3641', '#11161c', '#2b333e', '#38424e', '#e7ebf0', '#9ba5b2', '#818a95', '#0d1116')),
  Preset('daylight', 'Daylight', _s('#eef0f3', '#f8f9fb', '#ffffff', '#e8ebf0', '#ffffff', '#d9dde4', '#c7ccd5', '#1b1e24', '#545b66', '#6b727c', '#dfe2e7')),
];

final accents = <Preset<List<Color>>>[
  Preset('kestrel', 'Kestrel', [hex('#ffc24b'), hex('#ff5a36')]),
  Preset('ember', 'Ember', [hex('#ff9d4d'), hex('#ff4f6d')]),
  Preset('sunset', 'Sunset', [hex('#ffb347'), hex('#ff6a88'), hex('#b47cff')]),
  Preset('amber-pink', 'Amber › Pink', [hex('#ffb547'), hex('#ff6f91')]),
  Preset('coral', 'Coral › Orange', [hex('#ff7a6b'), hex('#ffb04d')]),
  Preset('rose', 'Rose › Peach', [hex('#ff8fb1'), hex('#ffc59b')]),
  Preset('gold-lime', 'Gold › Lime', [hex('#ffd25e'), hex('#b6f05a')]),
  Preset('lime-teal', 'Lime › Teal', [hex('#b6f05a'), hex('#2fd6b4')]),
  Preset('mint-sky', 'Mint › Sky', [hex('#7ef0b6'), hex('#7cc4ff')]),
  Preset('aurora', 'Aurora', [hex('#5ef0c0'), hex('#5aa8ff'), hex('#c08cff')]),
  Preset('teal-violet', 'Teal › Violet', [hex('#2fe0c0'), hex('#9b86ff')]),
  Preset('blue-cyan', 'Blue › Cyan', [hex('#6b98ff'), hex('#3fd3f0')]),
  Preset('violet-blue', 'Violet › Blue', [hex('#a497ff'), hex('#74a0ff')]),
  Preset('violet-pink', 'Violet › Pink', [hex('#b08cff'), hex('#ff7ab6')]),
  Preset('orange', 'Orange', [hex('#ff9d4d')]),
  Preset('pink', 'Pink', [hex('#ff7ab6')]),
  Preset('blue', 'Blue', [hex('#5aa6ff')]),
  Preset('green', 'Green', [hex('#4cc274')]),
];

const fonts = <String>['Manrope', 'Inter', 'Outfit', 'Figtree', 'Sora', 'Lexend', 'Atkinson Hyperlegible Next'];

const cornerPresets = <(String, double)>[('Square', 2), ('Sharp', 6), ('Standard', 12), ('Soft', 18), ('Round', 26)];
const gapPresets = <(String, double)>[('None', 0), ('Hairline', 1.5), ('Small', 3), ('Medium', 6), ('Large', 10)];
const textSizes = <(String, double)>[('Small', 0.92), ('Normal', 1.0), ('Large', 1.1), ('Larger', 1.2)];

/// The categories' colours (the PC's tag palette).
const categoryColours = ['#9b86ff', '#2fe0c0', '#ff6fb1', '#ffbf5a', '#5aa8ff', '#5be38a', '#ff8a5c', '#d07bff', '#7fd4ff', '#f2e05a'];

/// Changes with every change of look, so ThemeData differs and every widget that reads the look rebuilds.
class LookVersion extends ThemeExtension<LookVersion> {
  const LookVersion(this.v);
  final int v;
  @override
  LookVersion copyWith({int? v}) => LookVersion(v ?? this.v);
  @override
  LookVersion lerp(LookVersion? other, double t) => t < 0.5 ? this : (other ?? this);
  @override
  bool operator ==(Object other) => other is LookVersion && other.v == v;
  @override
  int get hashCode => v.hashCode;
}

class Look extends ChangeNotifier {
  Look._();
  static final Look I = Look._();
  int version = 0;

  String bgId = 'dusk';
  String accentId = 'kestrel';
  List<Color>? customAccent;
  String font = 'Manrope';
  double corner = 12;
  double gap = 3;
  double textScale = 1.0;
  bool tileNames = false;
  bool solidBars = false;

  Surfaces get s => backgrounds.firstWhere((b) => b.id == bgId, orElse: () => backgrounds.first).value;
  List<Color> get stops => customAccent ?? accents.firstWhere((a) => a.id == accentId, orElse: () => accents.first).value;
  Color get accent => stops.length == 1 ? stops.first : Color.lerp(stops.first, stops.last, 0.45)!;
  Gradient get grad => LinearGradient(colors: stops.length == 1 ? [stops.first, stops.first] : stops, begin: Alignment.topLeft, end: Alignment.bottomRight);

  /// Text on the accent: dark or white, whichever reads better on every stop.
  Color get onAccent {
    const dark = Color(0xFF0B0C0F);
    final worstDark = stops.map((c) => contrast(c, dark)).reduce(math.min);
    final worstLight = stops.map((c) => contrast(c, Colors.white)).reduce(math.min);
    return worstDark >= worstLight ? dark : Colors.white;
  }

  static const ok = Color(0xFF52D39A), warn = Color(0xFFF2B64C), danger = Color(0xFFF0616D);

  Color tint(double amount, [Color? on]) => Color.lerp(on ?? s.panel, accent, amount)!;

  void load() {
    final m = Store.I.get<Map>('look', const {});
    bgId = m['bg'] as String? ?? bgId;
    accentId = m['accent'] as String? ?? accentId;
    final ca = m['customAccent'];
    customAccent = ca is List && ca.isNotEmpty ? ca.map((e) => hex(e.toString())).toList() : null;
    font = fonts.contains(m['font']) ? m['font'] as String : font;
    corner = (m['corner'] as num?)?.toDouble() ?? corner;
    gap = (m['gap'] as num?)?.toDouble() ?? gap;
    textScale = (m['textScale'] as num?)?.toDouble() ?? textScale;
    tileNames = m['tileNames'] as bool? ?? tileNames;
    solidBars = m['solidBars'] as bool? ?? solidBars;
  }

  void save() {
    Store.I.set('look', {
      'bg': bgId,
      'accent': accentId,
      'customAccent': customAccent?.map(toHex).toList(),
      'font': font,
      'corner': corner,
      'gap': gap,
      'textScale': textScale,
      'tileNames': tileNames,
      'solidBars': solidBars,
    });
    version++;
    notifyListeners();
  }

  void reset() {
    bgId = 'dusk';
    accentId = 'kestrel';
    customAccent = null;
    font = 'Manrope';
    corner = 12;
    gap = 3;
    textScale = 1.0;
    tileNames = false;
    solidBars = false;
    save();
  }

  ThemeData theme() {
    final c = s;
    final base = c.light ? ThemeData.light(useMaterial3: true) : ThemeData.dark(useMaterial3: true);
    final scheme = ColorScheme.fromSeed(seedColor: accent, brightness: c.light ? Brightness.light : Brightness.dark).copyWith(
      primary: accent,
      onPrimary: onAccent,
      secondary: accent,
      surface: c.panel,
      onSurface: c.text,
      onSurfaceVariant: c.sec,
      surfaceContainerHighest: c.raised2,
      surfaceContainerHigh: c.raised,
      surfaceContainer: c.panel,
      surfaceContainerLow: c.panel,
      outline: c.line2,
      outlineVariant: c.line,
      error: danger,
    );
    final r = BorderRadius.circular(math.min(corner, 16));
    final text = base.textTheme.apply(fontFamily: font, bodyColor: c.text, displayColor: c.text);
    return base.copyWith(
      extensions: [LookVersion(version)],
      colorScheme: scheme,
      scaffoldBackgroundColor: c.ground,
      canvasColor: c.panel,
      textTheme: text,
      primaryTextTheme: text,
      dividerColor: c.line,
      splashFactory: InkSparkle.splashFactory,
      appBarTheme: AppBarTheme(
        backgroundColor: c.ground,
        foregroundColor: c.text,
        elevation: 0,
        scrolledUnderElevation: 0,
        surfaceTintColor: Colors.transparent,
      ),
      bottomSheetTheme: BottomSheetThemeData(
        backgroundColor: c.panel,
        surfaceTintColor: Colors.transparent,
        showDragHandle: true,
        dragHandleColor: c.line2,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.vertical(top: Radius.circular(math.max(14, corner + 6)))),
      ),
      dialogTheme: DialogThemeData(
        backgroundColor: c.panel,
        surfaceTintColor: Colors.transparent,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(math.max(12, corner + 4))),
      ),
      snackBarTheme: SnackBarThemeData(
        backgroundColor: c.raised2,
        contentTextStyle: TextStyle(color: c.text, fontFamily: font, fontSize: 14),
        behavior: SnackBarBehavior.floating,
        shape: RoundedRectangleBorder(borderRadius: r),
        actionTextColor: accent,
      ),
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: c.field,
        isDense: true,
        contentPadding: const EdgeInsets.symmetric(horizontal: 14, vertical: 13),
        border: OutlineInputBorder(
          borderRadius: r,
          borderSide: BorderSide(color: c.line2),
        ),
        enabledBorder: OutlineInputBorder(
          borderRadius: r,
          borderSide: BorderSide(color: c.line2),
        ),
        focusedBorder: OutlineInputBorder(
          borderRadius: r,
          borderSide: BorderSide(color: accent, width: 1.6),
        ),
        hintStyle: TextStyle(color: c.faint),
        labelStyle: TextStyle(color: c.sec),
      ),
      switchTheme: SwitchThemeData(
        thumbColor: WidgetStateProperty.resolveWith((st) => st.contains(WidgetState.selected) ? onAccent : c.sec),
        trackColor: WidgetStateProperty.resolveWith((st) => st.contains(WidgetState.selected) ? accent : c.raised2),
        trackOutlineColor: WidgetStateProperty.resolveWith((st) => st.contains(WidgetState.selected) ? accent : c.line2),
      ),
      checkboxTheme: CheckboxThemeData(
        fillColor: WidgetStateProperty.resolveWith((st) => st.contains(WidgetState.selected) ? accent : Colors.transparent),
        checkColor: WidgetStateProperty.all(onAccent),
        side: BorderSide(color: c.line2, width: 1.6),
      ),
      radioTheme: RadioThemeData(fillColor: WidgetStateProperty.resolveWith((st) => st.contains(WidgetState.selected) ? accent : c.sec)),
      sliderTheme: SliderThemeData(activeTrackColor: accent, thumbColor: accent, inactiveTrackColor: c.raised2, overlayColor: accent.withValues(alpha: 0.15)),
      progressIndicatorTheme: ProgressIndicatorThemeData(color: accent, linearTrackColor: c.raised2, circularTrackColor: c.raised2),
      popupMenuTheme: PopupMenuThemeData(
        color: c.raised,
        surfaceTintColor: Colors.transparent,
        shape: RoundedRectangleBorder(borderRadius: r),
        textStyle: TextStyle(color: c.text, fontFamily: font),
      ),
      listTileTheme: ListTileThemeData(iconColor: c.sec, textColor: c.text),
      iconTheme: IconThemeData(color: c.text),
      textSelectionTheme: TextSelectionThemeData(cursorColor: accent, selectionColor: accent.withValues(alpha: 0.35), selectionHandleColor: accent),
      pageTransitionsTheme: const PageTransitionsTheme(builders: {TargetPlatform.android: PredictiveBackPageTransitionsBuilder()}),
    );
  }
}
