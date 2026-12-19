import 'store.dart';

/// The phone's own choices for the grid and the viewer (Settings on the phone).
class Prefs {
  static String get layout => Store.I.get<String>('grid.layout', 'masonry'); // masonry | rows | grid
  static set layout(String v) => Store.I.set('grid.layout', v);

  /// About how wide a tile is, in points. Pinching changes it; the number of columns follows the screen (folded or open).
  static double get tileWidth => Store.I.get<double>('grid.tile', 128.0);
  static set tileWidth(double v) => Store.I.set('grid.tile', v.clamp(70.0, 420.0));

  static bool get gridGifs => Store.I.get<bool>('grid.gifs', true);
  static set gridGifs(bool v) => Store.I.set('grid.gifs', v);
  static bool get gridVideos => Store.I.get<bool>('grid.videos', false);
  static set gridVideos(bool v) => Store.I.set('grid.videos', v);
  static bool get folderCovers => Store.I.get<bool>('grid.covers', true);
  static set folderCovers(bool v) => Store.I.set('grid.covers', v);

  static bool get autoplay => Store.I.get<bool>('viewer.autoplay', true);
  static set autoplay(bool v) => Store.I.set('viewer.autoplay', v);
  static bool get loop => Store.I.get<bool>('viewer.loop', true);
  static set loop(bool v) => Store.I.set('viewer.loop', v);
  static bool get muted => Store.I.get<bool>('viewer.muted', false);
  static set muted(bool v) => Store.I.set('viewer.muted', v);

  /// "screen": pictures sized to the phone (fast), the original once zoomed in; "original": always the original.
  static String get quality => Store.I.get<String>('viewer.quality', 'screen');
  static set quality(String v) => Store.I.set('viewer.quality', v);
  static bool get viewerInfo => Store.I.get<bool>('viewer.info', false);
  static set viewerInfo(bool v) => Store.I.set('viewer.info', v);

  static bool get askDelete => Store.I.get<bool>('delete.ask', false);
  static set askDelete(bool v) => Store.I.set('delete.ask', v);
  static bool get haptics => Store.I.get<bool>('haptics', true);
  static set haptics(bool v) => Store.I.set('haptics', v);
}
