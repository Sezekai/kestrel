import 'dart:io';
import 'dart:math' as math;
import 'dart:typed_data';

import 'package:flutter/painting.dart';

import 'api.dart';
import 'models.dart';

/// Sample folders, files and tags for the tests and the screenshots: Kestrel without a PC. Pictures are drawn here.
class DemoApi extends Api {
  DemoApi() {
    _build();
  }

  @override
  String get baseUrl => 'http://demo';
  @override
  String get token => 'demo';

  static const root = r'E:\Pictures\IMGs\Sort';
  final Map<int, FileItem> files = {};
  final Map<String, List<Tag>> tagsOf = {};
  final List<Tag> presets = [];
  final List<String> pinned = [r'E:\Pictures\IMGs\Art\Keep', r'E:\Pictures\IMGs\Wallpapers'];
  final List<String> recent = [r'E:\Pictures\IMGs\Art\Later', r'E:\Pictures\IMGs\Sort\Pixiv', r'D:\Backup\Phone'];
  final List<String> ops = [];
  int gen = 1;
  final Map<String, Uint8List> _png = {};

  static const _folders = {'Twitter': 34, 'Pixiv': 22, 'Inbox': 14, 'Screenshots': 9};

  void _build() {
    final r = math.Random(7);
    var id = 1;
    var tagId = 100;
    for (final e in _folders.entries) {
      final folder = '$root\\${e.key}';
      tagsOf[folder] = e.key == 'Twitter'
          ? [
              Tag(tagId++, folder, 'Keep', 'A', '#2fe0c0', 0, 0),
              Tag(tagId++, folder, 'Redo', 'B', '#ff6fb1', 1, 0),
              Tag(tagId++, folder, 'Wallpaper', 'W', '#5aa8ff', 2, 0),
            ]
          : e.key == 'Pixiv'
          ? [Tag(tagId++, folder, 'Favourite', 'P', '#ffbf5a', 0, 0)]
          : [];
      for (var i = 0; i < e.value; i++) {
        final kind = i % 11 == 5
            ? Kind.video
            : i % 9 == 4
            ? Kind.gif
            : Kind.image;
        final aspect = [0.56, 0.66, 0.75, 1.0, 1.33, 1.5, 1.78, 0.8, 0.7][r.nextInt(9)];
        final w = kind == Kind.video ? 1920 : 1200 + r.nextInt(2400);
        final h = (w / aspect).round();
        final ext = kind == Kind.video
            ? 'mp4'
            : kind == Kind.gif
            ? 'gif'
            : ['jpg', 'png', 'webp', 'jpg'][r.nextInt(4)];
        final ts = tagsOf[folder]!;
        final f = FileItem(
          id: id,
          name: '${e.key.toLowerCase()}_${(1000 + id * 37) % 9973}.$ext',
          folder: folder,
          ext: ext,
          kind: kind,
          size: 200000 + r.nextInt(8000000),
          w: w,
          h: h,
          dur: kind == Kind.video ? 8.0 + r.nextInt(200) : 0,
          mtime: 1765000000 - id * 3600 * 7,
          ctime: 1765000000 - id * 3600 * 9,
          taken: 0,
          added: 1765500000 - id * 600,
          level: i % 5 == 0
              ? 0
              : i % 7 == 0
              ? 1
              : i % 13 == 0
              ? 2
              : null,
          tags: {if (ts.isNotEmpty && i % 4 == 1) ts[0].id, if (ts.length > 1 && i % 6 == 1) ts[1].id, if (ts.length > 2 && i % 8 == 3) ts[2].id},
          thumb: 1,
        );
        files[id++] = f;
      }
    }
    tagsOf['*'] = [Tag(tagId++, '*', 'Print', 'T', '#d07bff', 0, 0)];
    presets.addAll([
      Tag(900, 'preset', 'Keep', 'A', '#2fe0c0', 0, 0),
      Tag(901, 'preset', 'Wallpaper', 'W', '#5aa8ff', 0, 0),
      Tag(902, 'preset', 'Reference', 'E', '#ff8a5c', 0, 0),
    ]);
    ops.addAll([
      '2026-12-19 10:41:07\tMoved\t$root\\Twitter\\twitter_1406.jpg\t› E:\\Pictures\\IMGs\\Art\\Keep\\twitter_1406.jpg',
      '2026-12-19 10:40:52\tDeleted (Recycle Bin)\t$root\\Inbox\\inbox_3217.png\t(From the phone)',
      '2026-12-19 10:38:11\tCopied\t$root\\Pixiv\\pixiv_2012.webp\t› E:\\Pictures\\IMGs\\Wallpapers\\pixiv_2012.webp',
      '2026-12-19 10:12:40\tRenamed\t$root\\Twitter\\IMG_2231.jpg\t› $root\\Twitter\\sunset roof.jpg',
    ]);
  }

  PcState stateNow() => PcState(
    gen: gen,
    version: '0.3.0',
    pcName: 'IDEAPAD',
    root: root,
    rootOk: true,
    scan: null,
    op: busy ? Job('Moving 12 files', 'twitter_2210.jpg', 5, 12, 5 / 12, 3.4, 4.8, false) : null,
    thumbs: null,
    levelColours: const ['#52d39a', '#f2b64c', '#f0616d'],
    defaultFolders: Query(),
    defaultAll: Query(),
    pinned: pinned,
    recent: recent,
    files: files.length,
    reservedKeys: const ['F', 'H', 'I', 'K', 'L', 'M', 'Q', 'R', 'S', 'X', '0', '1'],
    lastOpError: null,
  );

  bool busy = false;

  @override
  Future<Hello> hello({Duration timeout = const Duration(seconds: 3)}) async => Hello('kestrel', 'demo-pc', 'IDEAPAD', '0.3.0', 47831, false, true);
  @override
  Future<PcState> state() async => stateNow();

  @override
  Future<Listing> list(String section, String? folder, Query? query) async {
    final all = section == 'All';
    final f = all ? '' : (folder == null || folder.isEmpty ? root : folder);
    var list = files.values.where((x) => all || x.folder.toLowerCase() == f.toLowerCase()).toList();
    final q = query ?? Query();
    if (q.kinds.isNotEmpty) list = list.where((x) => q.kinds.contains(x.kind.index)).toList();
    if (q.levels.isNotEmpty) list = list.where((x) => q.levels.contains(x.level ?? -1)).toList();
    if (q.text.isNotEmpty) list = list.where((x) => x.name.toLowerCase().contains(q.text.toLowerCase())).toList();
    if (q.tagsHave.isNotEmpty) list = list.where((x) => q.tagsHave.any(x.tags.contains)).toList();
    final total = files.values.where((x) => all || x.folder.toLowerCase() == f.toLowerCase()).length;
    int cmp(FileItem a, FileItem b) => switch (q.sort) {
      'Size' => a.size.compareTo(b.size),
      'Modified' => a.mtime.compareTo(b.mtime),
      _ => a.name.compareTo(b.name),
    };
    list.sort((a, b) => q.reverse ? cmp(b, a) : cmp(a, b));
    final scope = all ? '*' : f;
    final tags = (tagsOf[scope] ?? [])
        .map((t) => Tag(t.id, t.scope, t.name, t.key, t.colour, t.order, files.values.where((x) => x.tags.contains(t.id)).length))
        .toList();
    final folders = f == root
        ? [
            for (final e in _folders.entries)
              FolderItem(
                '$root\\${e.key}',
                e.key,
                e.value,
                e.key == 'Twitter' ? 2 : 0,
                e.value * 2400000,
                files.values.firstWhere((x) => x.folder.endsWith(e.key)).id,
              ),
            FolderItem('$root\\Empty', 'Empty', 0, 0, 0, -1),
          ]
        : <FolderItem>[];
    final crumbs = all ? [Crumb('All', '')] : [Crumb('Sort', root), if (f != root) Crumb(f.split('\\').last, f)];
    final lc = [0, 1, 2].map((l) => files.values.where((x) => (all || x.folder == f) && x.level == l).length).toList();
    return Listing(
      section: all ? 'All' : 'Folders',
      folder: f,
      name: all ? 'All' : f.split('\\').last,
      exists: true,
      crumbs: crumbs,
      folders: folders,
      files: list,
      total: total,
      tags: tags,
      levelCounts: lc,
      gen: gen,
    );
  }

  @override
  Future<Result> rescan() async => Result(true, 'Looking at the files again.');
  @override
  Future<Result> setLevel(List<int> ids, int? level) async {
    for (final i in ids) {
      files[i]?.level = level;
    }
    gen++;
    return Result(true, 'Saved.');
  }

  @override
  Future<Result> setTag(List<int> ids, int tag, bool on) async {
    for (final i in ids) {
      if (on) {
        files[i]?.tags.add(tag);
      } else {
        files[i]?.tags.remove(tag);
      }
    }
    gen++;
    return Result(true, 'Saved.');
  }

  @override
  Future<(List<Tag>, List<Tag>, List<String>)> tags(String scope) async => (
    (tagsOf[scope] ?? []).map((t) => Tag(t.id, t.scope, t.name, t.key, t.colour, t.order, files.values.where((x) => x.tags.contains(t.id)).length)).toList(),
    presets,
    const ['#9b86ff', '#2fe0c0'],
  );
  @override
  Future<Result> addTag(String scope, String name, String key, String colour) async {
    (tagsOf[scope] ??= []).add(Tag(500 + (tagsOf[scope]!.length), scope, name, key, colour, 9, 0));
    gen++;
    return Result(true, 'Added $name.');
  }

  @override
  Future<Result> editTag(int id, {String? name, String? key, String? colour}) async => Result(true, 'Saved.');
  @override
  Future<Result> deleteTag(int id) async => Result(true, 'Removed.');
  @override
  Future<Result> reorderTags(String scope, List<int> ids) async => Result(true, 'Saved.');
  @override
  Future<Result> tagsFromPresets(String scope, List<int>? ids) async => Result(true, 'Added.');
  @override
  Future<Result> savePreset(int? id, String name, String key, String colour) async => Result(true, 'Saved.');
  @override
  Future<Result> deletePreset(int id) async => Result(true, 'Removed.');

  @override
  Future<Result> delete(List<int> ids) async {
    for (final i in ids) {
      files.remove(i);
    }
    gen++;
    return Result(true, 'Sending to the Recycle Bin.');
  }

  @override
  Future<Result> rename(int id, String name) async => Result(true, 'Renamed to $name.');
  @override
  Future<TransferCheck> transferCheck(List<int> ids, String dest) async => TransferCheck([], 0, true, null);
  @override
  Future<Result> transfer(List<int> ids, String dest, bool move, String clash) async {
    if (move) {
      for (final i in ids) {
        files.remove(i);
      }
    }
    gen++;
    return Result(true, '${move ? 'Moving' : 'Copying'} ${ids.length} files to ${dest.split('\\').last}.');
  }

  @override
  Future<Result> openOnPc(int id) async => Result(true, 'Opened on the PC.');
  @override
  Future<Result> newFolder(String parent, String name) async => Result(true, '$parent\\$name');
  @override
  Future<Result> renameFolder(String path, String name) async => Result(true, 'Renamed.');
  @override
  Future<Result> deleteFolder(String path) async => Result(true, 'Sending to the Recycle Bin.');

  @override
  Future<BrowseResult> browse(String path) async {
    if (path.isEmpty) {
      return BrowseResult(
        '',
        'This PC',
        null,
        [
          PcPlace('Kestrel\'s folder (Sort)', root, 'place'),
          PcPlace('Pictures', r'C:\Users\Sam\Pictures', 'place'),
          PcPlace('Downloads', r'C:\Users\Sam\Downloads', 'place'),
          PcPlace('Local disk (C:)', r'C:\', 'drive'),
          PcPlace('Data (E:)', r'E:\', 'drive'),
        ],
        true,
        null,
      );
    }
    if (path == root) return BrowseResult(path, 'Sort', r'E:\Pictures\IMGs', [for (final e in _folders.keys) PcPlace(e, '$root\\$e', 'folder')], true, null);
    return BrowseResult(
      path,
      path.split('\\').last,
      path.contains('\\') ? path.substring(0, path.lastIndexOf('\\')) : '',
      [
        PcPlace('Art', '$path\\Art', 'folder'),
        PcPlace('Keep', '$path\\Keep', 'folder'),
        PcPlace('Later', '$path\\Later', 'folder'),
        PcPlace('Wallpapers', '$path\\Wallpapers', 'folder'),
        PcPlace('Reference', '$path\\Reference', 'folder'),
      ],
      true,
      null,
    );
  }

  @override
  Future<List<String>> findFolders(String q) async =>
      ['$root\\Twitter', r'E:\Pictures\IMGs\Art\Keep'].where((x) => x.toLowerCase().contains(q.toLowerCase())).toList();
  @override
  Future<Result> pin(String path, bool p) async {
    if (p) {
      pinned.add(path);
    } else {
      pinned.remove(path);
    }
    return Result(true, p ? 'Pinned.' : 'Unpinned.');
  }

  @override
  Future<List<String>> opLog({int max = 400}) async => ops;
  @override
  Future<List<String>> pcLog() async => ['10:40:52  From the phone: sent 1 file to the Recycle Bin.', '10:38:11  Copied: …'];
  @override
  Future<Result> settings(Map<String, Object?> patch) async => Result(true, 'Saved.');
  @override
  Future<List<PairedPhone>> devices() async => [PairedPhone('a', 'Honor', 0, true, true)];
  @override
  Future<Result> forgetMe() async => Result(true, 'Forgotten.');

  // ---- pictures, drawn here ----

  @override
  ImageProvider thumbImage(int id, {int retry = 0}) => MemoryImage(_picture(id, 360));
  @override
  ImageProvider viewImage(int id, int max) => MemoryImage(_picture(id, 900));
  @override
  ImageProvider rawImage(int id) => MemoryImage(_picture(id, 900));

  Uint8List _picture(int id, int width) {
    final f = files[id];
    final aspect = f?.aspect ?? 1.0;
    final w = width ~/ 3, h = (w / aspect).round().clamp(8, 1200);
    return _png['$id:$w'] ??= _draw(id, w, h);
  }

  static const _palettes = [
    [0xFF1E2A4A, 0xFFE07A5F, 0xFFF2CC8F],
    [0xFF0F3D3E, 0xFF5EC4A8, 0xFFE8F6EF],
    [0xFF2B193D, 0xFFB56BBF, 0xFFFFC2E2],
    [0xFF3A2E1F, 0xFFE9A23B, 0xFFFFF1C1],
    [0xFF16213E, 0xFF5AA8FF, 0xFFBDE0FE],
    [0xFF2D1E2F, 0xFFFF6F59, 0xFFFFD6A5],
    [0xFF1B3A2F, 0xFF8FD694, 0xFFF1FAEE],
  ];

  /// A little "artwork": a sky gradient, a sun and a few hills.
  static Uint8List _draw(int id, int w, int h) {
    final pal = _palettes[id % _palettes.length];
    final rnd = math.Random(id);
    final px = Uint8List(w * h * 4);
    final sunX = w * (0.2 + rnd.nextDouble() * 0.6), sunY = h * (0.18 + rnd.nextDouble() * 0.3), sunR = math.min(w, h) * (0.08 + rnd.nextDouble() * 0.1);
    final hills = List.generate(3, (k) => (rnd.nextDouble() * 6.28, 0.55 + k * 0.12 + rnd.nextDouble() * 0.05, 0.04 + rnd.nextDouble() * 0.06));
    int lerp(int a, int b, double t, int shift) => (((a >> shift) & 0xFF) + ((((b >> shift) & 0xFF) - ((a >> shift) & 0xFF)) * t)).round().clamp(0, 255);
    for (var y = 0; y < h; y++) {
      final t = y / h;
      for (var x = 0; x < w; x++) {
        var c0 = pal[0], c1 = pal[1];
        var tt = t;
        final dx = x - sunX, dy = y - sunY;
        if (dx * dx + dy * dy < sunR * sunR) {
          c0 = pal[2];
          c1 = pal[2];
        }
        for (var k = 0; k < hills.length; k++) {
          final hy = h * (hills[k].$2 + math.sin(x / w * 6 + hills[k].$1) * hills[k].$3);
          if (y > hy) {
            c0 = pal[0];
            c1 = pal[0];
            tt = 0.25 + k * 0.2;
          }
        }
        final i = (y * w + x) * 4;
        px[i] = lerp(c0, c1, tt, 16);
        px[i + 1] = lerp(c0, c1, tt, 8);
        px[i + 2] = lerp(c0, c1, tt, 0);
        px[i + 3] = 255;
      }
    }
    return _encodePng(w, h, px);
  }

  static Uint8List _encodePng(int w, int h, Uint8List rgba) {
    final raw = BytesBuilder();
    for (var y = 0; y < h; y++) {
      raw.addByte(0);
      raw.add(Uint8List.sublistView(rgba, y * w * 4, (y + 1) * w * 4));
    }
    final out = BytesBuilder()..add([137, 80, 78, 71, 13, 10, 26, 10]);
    void chunk(String type, List<int> data) {
      final t = type.codeUnits;
      final len = ByteData(4)..setUint32(0, data.length);
      out.add(len.buffer.asUint8List());
      out.add(t);
      out.add(data);
      final crc = ByteData(4)..setUint32(0, _crc([...t, ...data]));
      out.add(crc.buffer.asUint8List());
    }

    final ihdr = ByteData(13)
      ..setUint32(0, w)
      ..setUint32(4, h)
      ..setUint8(8, 8)
      ..setUint8(9, 6);
    chunk('IHDR', ihdr.buffer.asUint8List());
    chunk('IDAT', ZLibCodec(level: 1).encode(raw.toBytes()));
    chunk('IEND', const []);
    return out.toBytes();
  }

  static final List<int> _table = List.generate(256, (n) {
    var c = n;
    for (var k = 0; k < 8; k++) {
      c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
    }
    return c;
  });

  static int _crc(List<int> data) {
    var c = 0xFFFFFFFF;
    for (final b in data) {
      c = _table[(c ^ b) & 0xFF] ^ (c >> 8);
    }
    return c ^ 0xFFFFFFFF;
  }
}
