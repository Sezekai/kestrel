import 'dart:async';

import 'package:flutter/foundation.dart';

import 'api.dart';
import 'conn.dart';
import 'log.dart';
import 'models.dart';

/// Each place's sort and filters, kept while the app is open. A place starts from the defaults set on the PC.
class Queries {
  static final Map<String, Query> _byPlace = {};
  static String key(String section, String folder) => '$section|${folder.toLowerCase()}';

  static Query of(String section, String folder) =>
      _byPlace[key(section, folder)] ??= (section == 'All' ? Conn.I.state?.defaultAll : Conn.I.state?.defaultFolders)?.copy() ?? Query();

  static void set(String section, String folder, Query q) => _byPlace[key(section, folder)] = q;
}

/// One place on screen (a folder, or All): what's in it, what's selected, and everything that can be done to its files.
/// Changes show at once on the phone and are then made by Kestrel on the PC; anything that fails puts things back.
class PlaceModel extends ChangeNotifier {
  PlaceModel(this.section, this.folder);

  final String section;
  String folder;
  Listing? listing;
  bool loading = false;
  String? error;
  final Set<int> selected = {};
  bool _disposed = false;

  Api get api => Conn.I.api!;
  bool get isAll => section == 'All';
  String get scope => isAll ? '*' : (listing?.folder ?? folder);
  Query get query => Queries.of(section, listing?.folder ?? folder);
  List<FileItem> get files => listing?.files ?? const [];
  List<Tag> get tags => listing?.tags ?? const [];
  bool get selecting => selected.isNotEmpty;

  List<FileItem> get selectedFiles => files.where((f) => selected.contains(f.id)).toList();

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }

  void _tell() {
    if (!_disposed) notifyListeners();
  }

  Future<void> load({bool quiet = false}) async {
    if (Conn.I.api == null) return;
    if (!quiet) {
      loading = true;
      _tell();
    }
    try {
      final l = await api.list(section, folder.isEmpty ? null : folder, query);
      if (folder.isEmpty && !isAll) folder = l.folder;
      listing = l;
      error = null;
      final ids = l.files.map((f) => f.id).toSet();
      selected.removeWhere((id) => !ids.contains(id));
    } on ApiError catch (e) {
      error = e.message;
    } catch (e) {
      error = 'Something went wrong: $e';
      AppLog.I.error('Loading $section $folder', e);
    } finally {
      loading = false;
      _tell();
    }
  }

  void setQuery(Query q) {
    Queries.set(section, listing?.folder ?? folder, q);
    unawaited(load());
  }

  // ---- selecting ----

  void toggle(int id) {
    if (!selected.remove(id)) selected.add(id);
    _tell();
  }

  void selectRange(int fromIndex, int toIndex, {bool on = true}) {
    final a = fromIndex < toIndex ? fromIndex : toIndex, b = fromIndex < toIndex ? toIndex : fromIndex;
    for (var i = a; i <= b && i < files.length; i++) {
      if (on) {
        selected.add(files[i].id);
      } else {
        selected.remove(files[i].id);
      }
    }
    _tell();
  }

  void selectAll() {
    selected.addAll(files.map((f) => f.id));
    _tell();
  }

  void clearSelection() {
    if (selected.isEmpty) return;
    selected.clear();
    _tell();
  }

  void invertSelection() {
    final all = files.map((f) => f.id).toSet();
    final next = all.difference(selected);
    selected
      ..clear()
      ..addAll(next);
    _tell();
  }

  // ---- levels and tags ----

  /// Puts the level on the files, or takes it off when they all have it already (like G, N, V on the PC).
  Future<String?> toggleLevel(int level, List<FileItem> on) async {
    if (on.isEmpty) return 'Select files first (long-press one).';
    final to = on.every((f) => f.level == level) ? null : level;
    final before = {for (final f in on) f.id: f.level};
    void count(int? Function(FileItem) lv, int sign) {
      final lc = listing?.levelCounts;
      if (lc == null || lc.length < 3) return;
      for (final f in on) {
        final l = lv(f);
        if (l != null && l >= 0 && l < 3) lc[l] += sign;
      }
    }

    count((f) => f.level, -1);
    for (final f in on) {
      f.level = to;
    }
    count((f) => f.level, 1);
    _tell();
    try {
      final r = await api.setLevel(on.map((f) => f.id).toList(), to);
      if (!r.ok) throw ApiError(r.message);
      return null;
    } on ApiError catch (e) {
      count((f) => f.level, -1);
      for (final f in on) {
        f.level = before[f.id];
      }
      count((f) => f.level, 1);
      _tell();
      return e.message;
    }
  }

  /// Puts a tag on the files, or takes it off when they all have it.
  Future<String?> toggleTag(Tag tag, List<FileItem> on) async {
    if (on.isEmpty) return 'Select files first (long-press one).';
    final add = !on.every((f) => f.tags.contains(tag.id));
    final before = {for (final f in on) f.id: Set<int>.of(f.tags)};
    for (final f in on) {
      if (add) {
        f.tags.add(tag.id);
      } else {
        f.tags.remove(tag.id);
      }
    }
    final changed = on.where((f) => before[f.id]!.contains(tag.id) != add).length;
    tag.count += add ? changed : -changed;
    _tell();
    try {
      final r = await api.setTag(on.map((f) => f.id).toList(), tag.id, add);
      if (!r.ok) throw ApiError(r.message);
      return null;
    } on ApiError catch (e) {
      for (final f in on) {
        f.tags = before[f.id]!;
      }
      tag.count -= add ? changed : -changed;
      _tell();
      return e.message;
    }
  }

  /// How many files of the whole place (not just those the filters show) have the level.
  int levelCount(int l) {
    final lc = listing?.levelCounts;
    return lc != null && lc.length == 3 ? lc[l] : files.where((f) => f.level == l).length;
  }

  // ---- file operations ----

  /// Sends files to the Recycle Bin on the PC. They leave the grid at once.
  Future<Result> delete(List<FileItem> which) async {
    if (which.isEmpty) return Result(false, 'Select files first.');
    final ids = which.map((f) => f.id).toSet();
    final old = List<FileItem>.of(files);
    listing?.files.removeWhere((f) => ids.contains(f.id));
    selected.removeAll(ids);
    _tell();
    try {
      final r = await api.delete(ids.toList());
      if (!r.ok) throw ApiError(r.message);
      return r;
    } on ApiError catch (e) {
      final l = listing;
      if (l != null) {
        l.files
          ..clear()
          ..addAll(old);
      }
      _tell();
      return Result(false, e.message);
    }
  }

  Future<Result> rename(FileItem f, String name) async {
    try {
      final r = await api.rename(f.id, name);
      if (r.ok) {
        f.name = name;
        f.ext = name.contains('.') ? name.split('.').last.toLowerCase() : '';
        _tell();
      }
      return r;
    } on ApiError catch (e) {
      return Result(false, e.message);
    }
  }

  /// Moves or copies files to any folder on the PC. Moved files leave this place at once.
  Future<Result> transfer(List<FileItem> which, String dest, bool move, String clash) async {
    try {
      final r = await api.transfer(which.map((f) => f.id).toList(), dest, move, clash);
      if (r.ok && move && !_samePath(dest, scope)) {
        final ids = which.map((f) => f.id).toSet();
        if (isAll && _under(dest, Conn.I.state?.root ?? '')) {
          // still under Kestrel's folder: they stay in All (the next reload shows their new folder)
        } else {
          listing?.files.removeWhere((f) => ids.contains(f.id));
        }
        selected.removeAll(ids);
        _tell();
      } else if (r.ok) {
        selected.clear();
        _tell();
      }
      return r;
    } on ApiError catch (e) {
      return Result(false, e.message);
    }
  }

  static bool _samePath(String a, String b) => a.replaceAll(RegExp(r'\\+$'), '').toLowerCase() == b.replaceAll(RegExp(r'\\+$'), '').toLowerCase();
  static bool _under(String path, String root) =>
      root.isNotEmpty && ('${path.toLowerCase()}\\').startsWith('${root.toLowerCase().replaceAll(RegExp(r'\\+$'), '')}\\');
}
