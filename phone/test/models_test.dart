import 'package:flutter_test/flutter_test.dart';
import 'package:kestrel_phone/core/models.dart';
import 'package:kestrel_phone/core/app_updater.dart';

void main() {
  test('a sort and filters go to the PC and back unchanged', () {
    final q = Query()
      ..sort = 'Size'
      ..reverse = true
      ..kinds = {0, 2}
      ..levels = {-1, 1}
      ..tagsHave = {5}
      ..minMB = 1.5
      ..maxW = 4000
      ..withinDays = 30
      ..text = 'cat';
    final back = Query.fromJson(q.toJson());
    expect(back.sort, 'Size');
    expect(back.reverse, true);
    expect(back.kinds, {0, 2});
    expect(back.levels, {-1, 1});
    expect(back.tagsHave, {5});
    expect(back.minMB, 1.5);
    expect(back.maxW, 4000);
    expect(back.withinDays, 30);
    expect(back.chips((_) => 'Keep').length, 7);
    expect(back.asDefault().tagsHave, isEmpty);
    expect(back.asDefault().text, '');
    back.clearFilters();
    expect(back.filtering, false);
    expect(Query().sortIsDefault, true);
  });

  test('files read from the PC', () {
    final f = FileItem.fromJson({
      'id': 3,
      'name': 'a.mkv',
      'folder': r'E:\Sort',
      'ext': 'mkv',
      'kind': 2,
      'w': 1920,
      'h': 1080,
      'level': 1,
      'tags': [4, 9],
    });
    expect(f.isVideo, true);
    expect(f.playsOnPhone, true);
    expect(f.path, r'E:\Sort\a.mkv');
    expect(f.tags, {4, 9});
    expect(f.aspect, closeTo(1.777, 0.01));
    expect(FileItem.fromJson({'kind': 2, 'ext': 'wmv'}).playsOnPhone, false);
  });

  test('words for numbers', () {
    expect(clock(75), '1:15');
    expect(clock(3725), '1:02:05');
    expect(sizeText(1536), '1.5 KB');
    expect(count(1, 'file', 'files'), '1 file');
    expect(count(12345, 'file', 'files'), '12,345 files');
  });

  test('newer versions', () {
    expect(AppUpdater.newer('0.3.1', '0.3.0'), true);
    expect(AppUpdater.newer('0.3.0', '0.3.0'), false);
    expect(AppUpdater.newer('1.0.0', 'dev'), false);
  });
}
