import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:isolate';

import 'package:flutter/painting.dart';

import 'models.dart';

/// A call to the PC that didn't work, with a sentence the owner can act on.
class ApiError implements Exception {
  ApiError(this.message, {this.status = 0, this.offline = false});
  final String message;
  final int status;
  final bool offline;
  bool get unpaired => status == 401;
  @override
  String toString() => message;
}

/// Everything the phone asks of Kestrel on the PC. [HttpApi] talks to the real one; [DemoApi] (demo.dart) answers with
/// sample data for the tests and screenshots.
abstract class Api {
  String get baseUrl;
  String get token;

  Future<Hello> hello({Duration timeout = const Duration(seconds: 3)});
  Future<PcState> state();
  Future<Listing> list(String section, String? folder, Query? query);
  Future<Result> rescan();

  String thumbUrl(int id) => '$baseUrl/api/thumb/$id?t=${Uri.encodeQueryComponent(token)}';
  String viewUrl(int id, int max) => '$baseUrl/api/view/$id?max=$max&t=${Uri.encodeQueryComponent(token)}';
  String rawUrl(int id) => '$baseUrl/api/raw/$id?t=${Uri.encodeQueryComponent(token)}';
  Map<String, String> get headers => {'Authorization': 'Bearer $token'};

  /// The pictures, as images Flutter can draw (the demo answers with pictures made on the phone).
  ImageProvider thumbImage(int id, {int retry = 0}) => NetworkImage(thumbUrl(id) + (retry > 0 ? '&r=$retry' : ''));
  ImageProvider viewImage(int id, int max) => NetworkImage(viewUrl(id, max));
  ImageProvider rawImage(int id) => NetworkImage(rawUrl(id));

  Future<Result> setLevel(List<int> ids, int? level);
  Future<Result> setTag(List<int> ids, int tag, bool on);

  Future<(List<Tag> tags, List<Tag> presets, List<String> colours)> tags(String scope);
  Future<Result> addTag(String scope, String name, String key, String colour);
  Future<Result> editTag(int id, {String? name, String? key, String? colour});
  Future<Result> deleteTag(int id);
  Future<Result> reorderTags(String scope, List<int> ids);
  Future<Result> tagsFromPresets(String scope, List<int>? ids);
  Future<Result> savePreset(int? id, String name, String key, String colour);
  Future<Result> deletePreset(int id);

  Future<Result> delete(List<int> ids);
  Future<Result> rename(int id, String name);
  Future<TransferCheck> transferCheck(List<int> ids, String dest);
  Future<Result> transfer(List<int> ids, String dest, bool move, String clash);
  Future<Result> openOnPc(int id);

  Future<Result> newFolder(String parent, String name);
  Future<Result> renameFolder(String path, String name);
  Future<Result> deleteFolder(String path);

  Future<BrowseResult> browse(String path);
  Future<List<String>> findFolders(String q);
  Future<Result> pin(String path, bool pinned);

  Future<List<String>> opLog({int max = 400});
  Future<List<String>> pcLog();
  Future<Result> settings(Map<String, Object?> patch);
  Future<List<PairedPhone>> devices();
  Future<Result> forgetMe();
}

class HttpApi extends Api {
  HttpApi(this.baseUrl, this.token);

  @override
  final String baseUrl;
  @override
  final String token;

  static final HttpClient _client = HttpClient()
    ..connectionTimeout = const Duration(seconds: 4)
    ..idleTimeout = const Duration(seconds: 15)
    ..autoUncompress = true;

  /// Pairs this phone with the PC at [baseUrl] using the code shown on the PC.
  static Future<Map> pair(String baseUrl, String code, String device) async =>
      (await HttpApi(baseUrl, '')._json('POST', '/api/pair', body: {'code': code, 'device': device}, auth: false)) as Map;

  static Future<Hello> helloAt(String baseUrl, {Duration timeout = const Duration(seconds: 3)}) => HttpApi(baseUrl, '').hello(timeout: timeout);

  Future<Object?> _json(String method, String path, {Object? body, bool auth = true, Duration timeout = const Duration(seconds: 20)}) async =>
      _call(method, path, body: body, auth: auth, timeout: timeout);

  /// Big answers (All can hold tens of thousands of files) are read away from the screen's thread, so scrolling stays smooth.
  Future<Object?> _call(String method, String path, {Object? body, bool auth = true, Duration timeout = const Duration(seconds: 20), bool big = false}) async {
    try {
      final req = await _client.openUrl(method, Uri.parse('$baseUrl$path')).timeout(timeout);
      if (auth) req.headers.set(HttpHeaders.authorizationHeader, 'Bearer $token');
      req.headers.set(HttpHeaders.acceptEncodingHeader, 'gzip');
      if (body != null) {
        req.headers.contentType = ContentType.json;
        req.add(utf8.encode(jsonEncode(body)));
      }
      final res = await req.close().timeout(timeout);
      final text = await res.transform(utf8.decoder).join().timeout(timeout);
      final data = text.isEmpty ? null : (big && text.length > 200000 ? await Isolate.run(() => jsonDecode(text)) : jsonDecode(text));
      if (res.statusCode >= 400) {
        // actions answer 400 with {ok: false, message}: let callers read those as results
        if (res.statusCode == 400 && data is Map && data.containsKey('ok')) return data;
        var msg = 'The PC said no (${res.statusCode}).';
        if (data is Map) msg = (data['error'] ?? data['message'] ?? msg).toString();
        throw ApiError(msg, status: res.statusCode);
      }
      return data;
    } on ApiError {
      rethrow;
    } on TimeoutException {
      throw ApiError('Kestrel on the PC didn\'t answer in time. Is the PC awake and Kestrel open?', offline: true);
    } on SocketException {
      throw ApiError('Can\'t reach Kestrel on the PC. Is Kestrel open, and the phone on the same Wi-Fi?', offline: true);
    } on HttpException catch (e) {
      throw ApiError('The connection to the PC broke: ${e.message}', offline: true);
    } on FormatException {
      throw ApiError('The PC sent something the phone app didn\'t understand. Are both on the same version?');
    }
  }

  Future<Result> _r(String method, String path, [Object? body]) async => Result.fromJson((await _json(method, path, body: body)) as Map? ?? {'ok': true});

  @override
  Future<Hello> hello({Duration timeout = const Duration(seconds: 3)}) async => Hello.fromJson((await _json('GET', '/api/hello', timeout: timeout)) as Map);

  @override
  Future<PcState> state() async => PcState.fromJson((await _json('GET', '/api/state', timeout: const Duration(seconds: 6))) as Map);

  @override
  Future<Listing> list(String section, String? folder, Query? query) async => Listing.fromJson(
    (await _json('POST', '/api/list', body: {'section': section, 'folder': folder, 'query': query?.toJson()}, timeout: const Duration(seconds: 40))) as Map,
  );

  @override
  Future<Result> rescan() => _r('POST', '/api/rescan', {});

  @override
  Future<Result> setLevel(List<int> ids, int? level) => _r('POST', '/api/level', {'ids': ids, 'level': level});
  @override
  Future<Result> setTag(List<int> ids, int tag, bool on) => _r('POST', '/api/tag', {'ids': ids, 'tag': tag, 'on': on});

  @override
  Future<(List<Tag>, List<Tag>, List<String>)> tags(String scope) async {
    final m = (await _json('GET', '/api/tags?scope=${Uri.encodeQueryComponent(scope)}')) as Map;
    return (
      ((m['tags'] as List?) ?? []).map((e) => Tag.fromJson(e as Map)).toList(),
      ((m['presets'] as List?) ?? []).map((e) => Tag.fromJson(e as Map)).toList(),
      ((m['colours'] as List?) ?? []).cast<String>(),
    );
  }

  @override
  Future<Result> addTag(String scope, String name, String key, String colour) =>
      _r('POST', '/api/tags', {'scope': scope, 'name': name, 'key': key, 'colour': colour});
  @override
  Future<Result> editTag(int id, {String? name, String? key, String? colour}) => _r('POST', '/api/tags/$id', {'name': name, 'key': key, 'colour': colour});
  @override
  Future<Result> deleteTag(int id) => _r('DELETE', '/api/tags/$id');
  @override
  Future<Result> reorderTags(String scope, List<int> ids) => _r('POST', '/api/tags-order', {'scope': scope, 'ids': ids});
  @override
  Future<Result> tagsFromPresets(String scope, List<int>? ids) => _r('POST', '/api/tags-from-presets', {'scope': scope, 'ids': ids});
  @override
  Future<Result> savePreset(int? id, String name, String key, String colour) =>
      _r('POST', id == null ? '/api/presets' : '/api/presets/$id', {'name': name, 'key': key, 'colour': colour});
  @override
  Future<Result> deletePreset(int id) => _r('DELETE', '/api/presets/$id');

  @override
  Future<Result> delete(List<int> ids) => _r('POST', '/api/delete', {'ids': ids});
  @override
  Future<Result> rename(int id, String name) => _r('POST', '/api/rename', {'id': id, 'name': name});
  @override
  Future<TransferCheck> transferCheck(List<int> ids, String dest) async =>
      TransferCheck.fromJson((await _json('POST', '/api/transfer/check', body: {'ids': ids, 'dest': dest, 'move': false})) as Map);
  @override
  Future<Result> transfer(List<int> ids, String dest, bool move, String clash) =>
      _r('POST', '/api/transfer', {'ids': ids, 'dest': dest, 'move': move, 'clash': clash});
  @override
  Future<Result> openOnPc(int id) => _r('POST', '/api/open-on-pc', {
    'ids': [id],
  });

  @override
  Future<Result> newFolder(String parent, String name) => _r('POST', '/api/folders/new', {'path': parent, 'name': name});
  @override
  Future<Result> renameFolder(String path, String name) => _r('POST', '/api/folders/rename', {'path': path, 'name': name});
  @override
  Future<Result> deleteFolder(String path) => _r('POST', '/api/folders/delete', {'path': path});

  @override
  Future<BrowseResult> browse(String path) async => BrowseResult.fromJson((await _json('GET', '/api/browse?path=${Uri.encodeQueryComponent(path)}')) as Map);
  @override
  Future<List<String>> findFolders(String q) async =>
      ((await _json('GET', '/api/find-folders?q=${Uri.encodeQueryComponent(q)}')) as List? ?? []).cast<String>();
  @override
  Future<Result> pin(String path, bool pinned) => _r('POST', '/api/destinations/pin', {'path': path, 'pinned': pinned});

  @override
  Future<List<String>> opLog({int max = 400}) async => ((await _json('GET', '/api/oplog?max=$max')) as List? ?? []).cast<String>();
  @override
  Future<List<String>> pcLog() async => ((await _json('GET', '/api/log')) as List? ?? []).cast<String>();
  @override
  Future<Result> settings(Map<String, Object?> patch) => _r('POST', '/api/settings', patch);
  @override
  Future<List<PairedPhone>> devices() async => ((await _json('GET', '/api/devices')) as List? ?? []).map((e) => PairedPhone.fromJson(e as Map)).toList();
  @override
  Future<Result> forgetMe() => _r('DELETE', '/api/devices/me');
}
