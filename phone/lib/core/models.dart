// What Kestrel on the PC sends (see src/Kestrel.App/Phone/Dtos.cs). JSON names are camelCase.

int _i(Object? v, [int d = 0]) => v is num ? v.toInt() : d;
double _d(Object? v, [double d = 0]) => v is num ? v.toDouble() : d;
String _s(Object? v, [String d = '']) => v is String ? v : d;
bool _b(Object? v, [bool d = false]) => v is bool ? v : d;
List<T> _l<T>(Object? v, T Function(Object? e) f) => v is List ? v.map(f).toList() : <T>[];

enum Kind { image, gif, video }

class FileItem {
  FileItem({
    required this.id,
    required this.name,
    required this.folder,
    required this.ext,
    required this.kind,
    required this.size,
    required this.w,
    required this.h,
    required this.dur,
    required this.mtime,
    required this.ctime,
    required this.taken,
    required this.added,
    required this.level,
    required this.tags,
    required this.thumb,
  });

  factory FileItem.fromJson(Map m) => FileItem(
    id: _i(m['id']),
    name: _s(m['name']),
    folder: _s(m['folder']),
    ext: _s(m['ext']),
    kind: Kind.values[_i(m['kind']).clamp(0, 2)],
    size: _i(m['size']),
    w: _i(m['w']),
    h: _i(m['h']),
    dur: _d(m['dur']),
    mtime: _i(m['mtime']),
    ctime: _i(m['ctime']),
    taken: _i(m['taken']),
    added: _i(m['added']),
    level: m['level'] is num ? (m['level'] as num).toInt() : null,
    tags: _l(m['tags'], (e) => _i(e)).toSet(),
    thumb: _i(m['thumb']),
  );

  final int id;
  String name;
  final String folder;
  String ext;
  final Kind kind;
  final int size, w, h;
  final double dur;
  final int mtime, ctime, taken, added;
  int? level;
  Set<int> tags;
  int thumb;

  double get aspect => w > 0 && h > 0 ? (w / h).clamp(0.25, 4.0) : 1.0;
  String get path => folder.endsWith('\\') ? '$folder$name' : '$folder\\$name';
  bool get isVideo => kind == Kind.video;
  bool get isGif => kind == Kind.gif;

  /// Video types Android plays by itself.
  bool get playsOnPhone => !isVideo || const {'mp4', 'm4v', 'webm', 'mkv', 'mov', '3gp'}.contains(ext);
}

class FolderItem {
  FolderItem(this.path, this.name, this.files, this.subfolders, this.size, this.cover);
  factory FolderItem.fromJson(Map m) => FolderItem(_s(m['path']), _s(m['name']), _i(m['files']), _i(m['subfolders']), _i(m['size']), _i(m['cover'], -1));
  final String path, name;
  final int files, subfolders, size, cover;
}

class Tag {
  Tag(this.id, this.scope, this.name, this.key, this.colour, this.order, this.count);
  factory Tag.fromJson(Map m) => Tag(_i(m['id']), _s(m['scope']), _s(m['name']), _s(m['key']), _s(m['colour'], '#9b86ff'), _i(m['order']), _i(m['count']));
  final int id;
  final String scope;
  String name, key, colour;
  int order, count;
}

class Crumb {
  Crumb(this.name, this.path);
  final String name, path;
}

/// One place's folders and files, sorted and filtered by Kestrel.
class Listing {
  Listing({
    required this.section,
    required this.folder,
    required this.name,
    required this.exists,
    required this.crumbs,
    required this.folders,
    required this.files,
    required this.total,
    required this.tags,
    required this.levelCounts,
    required this.gen,
  });

  factory Listing.fromJson(Map m) => Listing(
    section: _s(m['section'], 'Folders'),
    folder: _s(m['folder']),
    name: _s(m['name']),
    exists: _b(m['exists'], true),
    crumbs: _l(m['crumbs'], (e) => Crumb(_s((e as Map)['name']), _s(e['path']))),
    folders: _l(m['folders'], (e) => FolderItem.fromJson(e as Map)),
    files: _l(m['files'], (e) => FileItem.fromJson(e as Map)),
    total: _i(m['total']),
    tags: _l(m['tags'], (e) => Tag.fromJson(e as Map)),
    levelCounts: _l(m['levelCounts'], (e) => _i(e)),
    gen: _i(m['gen']),
  );

  final String section, folder, name;
  final bool exists;
  final List<Crumb> crumbs;
  final List<FolderItem> folders;
  final List<FileItem> files;
  final int total;
  final List<Tag> tags;
  final List<int> levelCounts;
  final int gen;

  bool get isAll => section == 'All';
  String get scope => isAll ? '*' : folder;
}

class Job {
  Job(this.name, this.current, this.done, this.total, this.fraction, this.elapsed, this.left, this.stalled);
  factory Job.fromJson(Map m) => Job(
    _s(m['name']),
    _s(m['current']),
    _i(m['done']),
    _i(m['total']),
    _d(m['fraction']),
    _d(m['elapsed']),
    m['left'] is num ? (m['left'] as num).toDouble() : null,
    _b(m['stalled']),
  );
  final String name, current;
  final int done, total;
  final double fraction, elapsed;
  final double? left;
  final bool stalled;
}

class PcState {
  PcState({
    required this.gen,
    required this.version,
    required this.pcName,
    required this.root,
    required this.rootOk,
    required this.scan,
    required this.op,
    required this.thumbs,
    required this.levelColours,
    required this.defaultFolders,
    required this.defaultAll,
    required this.pinned,
    required this.recent,
    required this.files,
    required this.reservedKeys,
    required this.lastOpError,
  });

  factory PcState.fromJson(Map m) => PcState(
    gen: _i(m['gen']),
    version: _s(m['version']),
    pcName: _s(m['pcName'], 'PC'),
    root: _s(m['root']),
    rootOk: _b(m['rootOk'], true),
    scan: m['scan'] is Map ? Job.fromJson(m['scan'] as Map) : null,
    op: m['op'] is Map ? Job.fromJson(m['op'] as Map) : null,
    thumbs: m['thumbs'] is Map ? Job.fromJson(m['thumbs'] as Map) : null,
    levelColours: _l(m['levelColours'], (e) => _s(e)),
    defaultFolders: Query.fromJson((m['defaultFolders'] as Map?) ?? const {}),
    defaultAll: Query.fromJson((m['defaultAll'] as Map?) ?? const {}),
    pinned: _l(m['pinned'], (e) => _s(e)),
    recent: _l(m['recent'], (e) => _s(e)),
    files: _i(m['files']),
    reservedKeys: _l(m['reservedKeys'], (e) => _s(e)),
    lastOpError: m['lastOpError'] as String?,
  );

  final int gen;
  final String version, pcName, root;
  final bool rootOk;
  final Job? scan, op, thumbs;
  final List<String> levelColours;
  final Query defaultFolders, defaultAll;
  final List<String> pinned, recent;
  final int files;
  final List<String> reservedKeys;
  final String? lastOpError;
}

class Hello {
  Hello(this.app, this.id, this.name, this.version, this.port, this.pairing, this.paired);
  factory Hello.fromJson(Map m) =>
      Hello(_s(m['app']), _s(m['id']), _s(m['name'], 'PC'), _s(m['version']), _i(m['port'], 47831), _b(m['pairing']), _b(m['paired']));
  final String app, id, name, version;
  final int port;
  final bool pairing, paired;
}

class Result {
  Result(this.ok, this.message);
  factory Result.fromJson(Map m) => Result(_b(m['ok'], true), _s(m['message'], _s(m['error'])));
  final bool ok;
  final String message;
}

class PcPlace {
  PcPlace(this.name, this.path, this.kind);
  factory PcPlace.fromJson(Map m) => PcPlace(_s(m['name']), _s(m['path']), _s(m['kind'], 'folder'));
  final String name, path, kind;
}

class BrowseResult {
  BrowseResult(this.path, this.name, this.parent, this.folders, this.exists, this.problem);
  factory BrowseResult.fromJson(Map m) => BrowseResult(
    _s(m['path']),
    _s(m['name']),
    m['parent'] as String?,
    _l(m['folders'], (e) => PcPlace.fromJson(e as Map)),
    _b(m['exists'], true),
    m['problem'] as String?,
  );
  final String path, name;
  final String? parent;
  final List<PcPlace> folders;
  final bool exists;
  final String? problem;
}

class TransferCheck {
  TransferCheck(this.clashes, this.same, this.destExists, this.problem);
  factory TransferCheck.fromJson(Map m) => TransferCheck(_l(m['clashes'], (e) => _s(e)), _i(m['same']), _b(m['destExists'], true), m['problem'] as String?);
  final List<String> clashes;
  final int same;
  final bool destExists;
  final String? problem;
}

class PairedPhone {
  PairedPhone(this.id, this.name, this.lastSeen, this.online, this.me);
  factory PairedPhone.fromJson(Map m) => PairedPhone(_s(m['id']), _s(m['name']), _i(m['lastSeen']), _b(m['online']), _b(m['me']));
  final String id, name;
  final int lastSeen;
  final bool online, me;
}

/// How a place is sorted and filtered: the same fields as Kestrel's ViewQuery, so the PC does the work.
class Query {
  Query();

  factory Query.fromJson(Map m) {
    final q = Query();
    q.sort = _s(m['sort'], 'Name');
    q.reverse = _b(m['reverse']);
    q.seed = _i(m['seed'], 1);
    q.kinds = m['kinds'] is List ? _l(m['kinds'], (e) => _i(e)).toSet() : {};
    q.formats = m['formats'] is List ? _l(m['formats'], (e) => _s(e)).toSet() : {};
    q.levels = m['levels'] is List ? _l(m['levels'], (e) => _i(e)).toSet() : {};
    q.tagsHave = m['tagsHave'] is List ? _l(m['tagsHave'], (e) => _i(e)).toSet() : {};
    q.tagsNot = m['tagsNot'] is List ? _l(m['tagsNot'], (e) => _i(e)).toSet() : {};
    q.tagsAll = _b(m['tagsAll']);
    q.untagged = _b(m['untagged']);
    double? n(String k) => m[k] is num ? (m[k] as num).toDouble() : null;
    q.minMB = n('minMB');
    q.maxMB = n('maxMB');
    q.minW = n('minW')?.toInt();
    q.maxW = n('maxW')?.toInt();
    q.minH = n('minH')?.toInt();
    q.maxH = n('maxH')?.toInt();
    q.minMP = n('minMP');
    q.maxMP = n('maxMP');
    q.shapes = m['shapes'] is List ? _l(m['shapes'], (e) => _s(e)).toSet() : {};
    q.minLen = n('minLen');
    q.maxLen = n('maxLen');
    q.dateField = _s(m['dateField'], 'Modified');
    q.withinDays = n('withinDays')?.toInt();
    q.from = m['from'] is String ? DateTime.tryParse(m['from'] as String) : null;
    q.to = m['to'] is String ? DateTime.tryParse(m['to'] as String) : null;
    q.text = _s(m['text']);
    return q;
  }

  String sort = 'Name';
  bool reverse = false;
  int seed = 1;
  Set<int> kinds = {};
  Set<String> formats = {};
  Set<int> levels = {};
  Set<int> tagsHave = {};
  Set<int> tagsNot = {};
  bool tagsAll = false;
  bool untagged = false;
  double? minMB, maxMB, minMP, maxMP, minLen, maxLen;
  int? minW, maxW, minH, maxH;
  Set<String> shapes = {};
  String dateField = 'Modified';
  int? withinDays;
  DateTime? from, to;
  String text = '';

  Query copy() => Query.fromJson(toJson());

  Map<String, Object?> toJson() {
    String? day(DateTime? d) =>
        d == null ? null : '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}T00:00:00';
    return {
      'sort': sort,
      'reverse': reverse,
      'seed': seed,
      'kinds': kinds.isEmpty ? null : kinds.toList(),
      'formats': formats.isEmpty ? null : formats.toList(),
      'levels': levels.isEmpty ? null : levels.toList(),
      'tagsHave': tagsHave.isEmpty ? null : tagsHave.toList(),
      'tagsNot': tagsNot.isEmpty ? null : tagsNot.toList(),
      'tagsAll': tagsAll,
      'untagged': untagged,
      'minMB': minMB,
      'maxMB': maxMB,
      'minW': minW,
      'maxW': maxW,
      'minH': minH,
      'maxH': maxH,
      'minMP': minMP,
      'maxMP': maxMP,
      'shapes': shapes.isEmpty ? null : shapes.toList(),
      'minLen': minLen,
      'maxLen': maxLen,
      'dateField': dateField,
      'withinDays': withinDays,
      'from': day(from),
      'to': day(to),
      'text': text,
    };
  }

  /// Without anything that belongs to one folder (its tags, the name search): what a default may hold.
  Query asDefault() => copy()
    ..tagsHave = {}
    ..tagsNot = {}
    ..untagged = false
    ..text = '';

  bool get sortIsDefault => sort == 'Name' && !reverse;

  void clearSort() {
    sort = 'Name';
    reverse = false;
  }

  void clearFilters() {
    kinds = {};
    formats = {};
    levels = {};
    tagsHave = {};
    tagsNot = {};
    tagsAll = false;
    untagged = false;
    minMB = maxMB = minMP = maxMP = minLen = maxLen = null;
    minW = maxW = minH = maxH = null;
    shapes = {};
    withinDays = null;
    from = to = null;
    text = '';
  }

  bool get filtering => chips((_) => '').isNotEmpty;

  static const sorts = <(String, String)>[
    ('Name', 'Name'),
    ('Folder', 'Folder'),
    ('Size', 'File size'),
    ('Resolution', 'Resolution'),
    ('Width', 'Width'),
    ('Height', 'Height'),
    ('Shape', 'Shape (tall to wide)'),
    ('Length', 'Video length'),
    ('Modified', 'Date modified'),
    ('Created', 'Date created'),
    ('Taken', 'Date taken'),
    ('Added', 'Date added to Kestrel'),
    ('Type', 'Type'),
    ('Tags', 'Number of tags'),
    ('Level', 'General / NSFW / Very'),
    ('Random', 'Random'),
  ];

  static String sortLabel(String key) => sorts.firstWhere((s) => s.$1 == key, orElse: () => (key, key)).$2;
  static String levelName(int l) => switch (l) {
    0 => 'General',
    1 => 'NSFW',
    2 => 'Very',
    _ => 'No level',
  };

  /// The filters in use, each with its own clear.
  List<(String, void Function(Query))> chips(String Function(int tag) tagName) {
    final list = <(String, void Function(Query))>[];
    String range(num? lo, num? hi, String Function(num) s) => lo != null && hi != null
        ? '${s(lo)}–${s(hi)}'
        : lo != null
        ? 'at least ${s(lo)}'
        : 'up to ${s(hi!)}';
    if (kinds.isNotEmpty) {
      list.add(('Type: ${(kinds.toList()..sort()).map((k) => const ['Images', 'GIFs', 'Videos'][k]).join(', ')}', (q) => q.kinds = {}));
    }
    if (formats.isNotEmpty) list.add(('Format: ${formats.map((f) => f.toUpperCase()).join(', ')}', (q) => q.formats = {}));
    if (levels.isNotEmpty) list.add(('Level: ${(levels.toList()..sort()).map(levelName).join(', ')}', (q) => q.levels = {}));
    if (tagsHave.isNotEmpty) {
      list.add(('${tagsHave.length > 1 ? (tagsAll ? 'All of' : 'Any of') : 'Has'}: ${tagsHave.map(tagName).join(', ')}', (q) => q.tagsHave = {}));
    }
    if (tagsNot.isNotEmpty) list.add(('Hasn\'t: ${tagsNot.map(tagName).join(', ')}', (q) => q.tagsNot = {}));
    if (untagged) list.add(('No tags', (q) => q.untagged = false));
    if (minMB != null || maxMB != null) {
      list.add((
        'Size ${range(minMB, maxMB, (v) => '${_num(v)} MB')}',
        (q) {
          q.minMB = null;
          q.maxMB = null;
        },
      ));
    }
    if (minW != null || maxW != null) {
      list.add((
        'Width ${range(minW, maxW, (v) => '${v.toInt()}px')}',
        (q) {
          q.minW = null;
          q.maxW = null;
        },
      ));
    }
    if (minH != null || maxH != null) {
      list.add((
        'Height ${range(minH, maxH, (v) => '${v.toInt()}px')}',
        (q) {
          q.minH = null;
          q.maxH = null;
        },
      ));
    }
    if (minMP != null || maxMP != null) {
      list.add((
        'Resolution ${range(minMP, maxMP, (v) => '${_num(v)} MP')}',
        (q) {
          q.minMP = null;
          q.maxMP = null;
        },
      ));
    }
    if (shapes.isNotEmpty) list.add(('Shape: ${shapes.join(', ')}', (q) => q.shapes = {}));
    if (minLen != null || maxLen != null) {
      list.add((
        'Length ${range(minLen, maxLen, (v) => clock(v.toDouble()))}',
        (q) {
          q.minLen = null;
          q.maxLen = null;
        },
      ));
    }
    if ((withinDays ?? 0) > 0) {
      list.add((
        '$dateField: last ${switch (withinDays) {
          1 => '24 hours',
          7 => '7 days',
          30 => '30 days',
          365 => 'year',
          _ => '$withinDays days',
        }}',
        (q) => q.withinDays = null,
      ));
    } else if (from != null || to != null) {
      String f(DateTime d) => '${d.day} ${_months[d.month - 1]} ${d.year}';
      list.add((
        '$dateField ${from != null && to != null
            ? '${f(from!)} – ${f(to!)}'
            : from != null
            ? 'from ${f(from!)}'
            : 'up to ${f(to!)}'}',
        (q) {
          q.from = null;
          q.to = null;
        },
      ));
    }
    if (text.trim().isNotEmpty) list.add(('Name has "${text.trim()}"', (q) => q.text = ''));
    return list;
  }
}

const _months = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

String _num(num v) => v == v.roundToDouble() ? v.toInt().toString() : v.toStringAsFixed(1);

String clock(double s) {
  if (s.isNaN || s < 0) return '–';
  final t = s.round();
  final h = t ~/ 3600, m = (t % 3600) ~/ 60, sec = t % 60;
  return h > 0 ? '$h:${m.toString().padLeft(2, '0')}:${sec.toString().padLeft(2, '0')}' : '$m:${sec.toString().padLeft(2, '0')}';
}

String sizeText(num bytes) {
  if (bytes < 1024) return '$bytes B';
  const u = ['KB', 'MB', 'GB', 'TB'];
  double v = bytes / 1024;
  var i = 0;
  while (v >= 1024 && i < u.length - 1) {
    v /= 1024;
    i++;
  }
  return '${v >= 100 ? v.toStringAsFixed(0) : v.toStringAsFixed(1)} ${u[i]}';
}

String count(int n, String one, String many) => '${_thousands(n)} ${n == 1 ? one : many}';

String _thousands(int n) {
  final s = n.abs().toString();
  final b = StringBuffer(n < 0 ? '-' : '');
  for (var i = 0; i < s.length; i++) {
    if (i > 0 && (s.length - i) % 3 == 0) b.write(',');
    b.write(s[i]);
  }
  return b.toString();
}

String thousands(int n) => _thousands(n);

String dateText(int unixSeconds) {
  if (unixSeconds <= 0) return '–';
  final d = DateTime.fromMillisecondsSinceEpoch(unixSeconds * 1000);
  return '${d.day} ${_months[d.month - 1]} ${d.year}, ${d.hour.toString().padLeft(2, '0')}:${d.minute.toString().padLeft(2, '0')}';
}

String shortDate(DateTime d) => '${d.day} ${_months[d.month - 1]} ${d.year}';
