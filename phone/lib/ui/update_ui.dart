import 'dart:async';

import 'package:material_ui/material_ui.dart';
import 'package:url_launcher/url_launcher.dart';

import '../core/app_updater.dart';
import '../core/models.dart';
import '../core/store.dart';
import 'look.dart';
import 'widgets.dart';

/// Updating the phone app from inside it (the shared update kit, app_updater.dart): a check a few seconds after start-up and
/// twice a day, asking first (version, size, what's new), the download with the full progress display and Stop, then
/// Android's installer.

AppUpdater get _u => AppUpdater.I;
Timer? _twiceADay;

void openReleasePage() => launchUrl(
  Uri.parse(_u.latest?.page.isNotEmpty == true ? _u.latest!.page : 'https://github.com/${_u.cfg.repo}/releases/latest'),
  mode: LaunchMode.externalApplication,
);

/// A few seconds after start-up, then twice a day. [say] shows a message with an Update button.
void startUpdateChecks(void Function(String text, VoidCallback onUpdate) say) {
  Future<void> check() async {
    final before = _u.latest?.version;
    await _u.check();
    if (_u.available && _u.latest!.version != before) say('Kestrel ${_u.latest!.version} is out (you have ${_u.cfg.current})', startUpdate);
  }

  Timer(const Duration(seconds: 4), check);
  _twiceADay?.cancel();
  _twiceADay = Timer.periodic(const Duration(hours: 12), (_) => check());
}

/// "Updated to X", once after an update.
String? updatedMessage() {
  final now = _u.cfg.current;
  final last = Store.I.get<String>('lastVersion', '');
  if (last != now) Store.I.set('lastVersion', now);
  if (last.isNotEmpty && now != 'dev' && AppUpdater.newer(now, last)) return 'Updated to Kestrel $now';
  return null;
}

String _mb(int b) => '${(b / 1048576).toStringAsFixed(1)} MB';

BuildContext? updateContext;

/// The Update button: asks, downloads with progress, then opens Android's installer.
Future<void> startUpdate() async {
  final ctx = updateContext;
  final r = _u.latest;
  if (ctx == null || !ctx.mounted || r == null) return;
  if (_u.ready) {
    await _u.install();
    return;
  }
  if (_u.busy) return;
  final why = _u.cantUpdate;
  if (why != null) {
    if (await confirm(ctx, 'Update Kestrel by hand', why, 'Open the download page', danger: false)) openReleasePage();
    return;
  }
  final notes = r.notes.split('\n').where((l) => l.trim().isNotEmpty).take(10).join('\n');
  if (!ctx.mounted) return;
  final ok = await confirm(
    ctx,
    'Update to Kestrel ${r.version}?',
    'It downloads from GitHub (${r.size > 0 ? _mb(r.size) : 'size not known'}) and is checked, then Android\'s installer opens: press Install. '
        'Your pairing and look stay as they are. Update Kestrel on the PC too.${notes.isEmpty ? '' : '\n\nWhat\'s new:\n$notes'}',
    'Download${r.size > 0 ? ' ${_mb(r.size)}' : ''}',
    danger: false,
  );
  if (!ok) return;
  final done = await _u.download();
  if (done) await _u.install();
}

/// The version, the update's progress and its buttons (Settings › About).
class UpdateBox extends StatelessWidget {
  const UpdateBox({super.key});

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    updateContext = context;
    return ListenableBuilder(
      listenable: _u,
      builder: (context, _) {
        final r = _u.latest;
        final downloading = _u.phase == UpdatePhase.downloading || _u.phase == UpdatePhase.checking;
        final status = downloading
            ? 'Downloading Kestrel ${r?.version ?? ''}…'
            : _u.checking
            ? 'Checking for updates…'
            : _u.ready
            ? 'Kestrel ${r!.version} is downloaded and checked: press Install.'
            : _u.available
            ? 'Kestrel ${r!.version} is out.'
            : _u.checkError != null
            ? 'Couldn\'t check for updates: ${_u.checkError}'
            : _u.checkedAt != null
            ? 'This is the newest version.'
            : 'The phone app for Kestrel';
        final f = _u.fraction;
        final left = _u.timeLeft;
        final s = _u.speed;
        return Padding(
          padding: const EdgeInsets.fromLTRB(16, 14, 16, 14),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  ClipRRect(borderRadius: BorderRadius.circular(9), child: Image.asset('assets/logo.png', width: 36, height: 36)),
                  const SizedBox(width: 14),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          'Kestrel ${_u.cfg.current}',
                          style: TextStyle(color: S.text, fontWeight: FontWeight.w700, fontSize: 15),
                        ),
                        Text(status, style: TextStyle(color: _u.available ? L.accent : (_u.checkError != null ? Look.warn : S.faint), fontSize: 12.5)),
                      ],
                    ),
                  ),
                ],
              ),
              if (downloading) ...[
                const SizedBox(height: 12),
                Row(
                  children: [
                    Expanded(
                      child: ClipRRect(
                        borderRadius: BorderRadius.circular(3),
                        child: LinearProgressIndicator(
                          value: _u.phase == UpdatePhase.checking ? null : f,
                          minHeight: 6,
                          color: L.accent,
                          backgroundColor: S.raised2,
                        ),
                      ),
                    ),
                    const SizedBox(width: 10),
                    Text(
                      f == null ? '' : '${(f * 100).floor()}%',
                      style: TextStyle(color: S.text, fontWeight: FontWeight.w700),
                    ),
                  ],
                ),
                const SizedBox(height: 5),
                Text(
                  _u.phase == UpdatePhase.checking
                      ? _u.step
                      : '${_mb(_u.received)} of ${_u.total > 0 ? _mb(_u.total) : '?'}${s > 0 ? ' · ${(s / 1048576).toStringAsFixed(1)} MB/s' : ''}',
                  style: TextStyle(color: S.sec, fontSize: 12.5),
                ),
                Text(
                  '${clock(_u.elapsed.inMilliseconds / 1000)} elapsed · ${_u.phase == UpdatePhase.checking
                      ? 'almost done'
                      : left == null
                      ? 'working out time left…'
                      : '${clock(left.inSeconds.toDouble())} left'}',
                  style: TextStyle(color: S.faint, fontSize: 12.5),
                ),
              ],
              if (_u.error != null && !downloading) ...[
                const SizedBox(height: 8),
                Text(_u.error!, style: TextStyle(color: _u.phase == UpdatePhase.failed ? Look.danger : Look.warn, fontSize: 12.5)),
              ],
              const SizedBox(height: 12),
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  if (downloading)
                    SoftButton(label: 'Stop', icon: Icons.stop_circle_outlined, onTap: _u.cancel)
                  else if (_u.ready)
                    GradButton(label: 'Install ${r!.version}', icon: Icons.install_mobile_rounded, onTap: () => _u.install())
                  else if (_u.available)
                    GradButton(label: 'Update to ${r!.version}', icon: Icons.system_update_alt_rounded, onTap: startUpdate),
                  if (!downloading) SoftButton(label: 'Check for updates', icon: Icons.refresh_rounded, onTap: _u.checking ? null : () => _u.check()),
                  if (_u.available || _u.error != null) SoftButton(label: 'Download page', icon: Icons.open_in_new_rounded, onTap: openReleasePage),
                ],
              ),
              if (_u.available && !_u.ready && !downloading)
                Padding(
                  padding: const EdgeInsets.only(top: 8),
                  child: Text(
                    'Downloads here, then Android\'s installer opens. The first time, Android asks to allow installing from Kestrel.',
                    style: TextStyle(color: S.faint, fontSize: 12.5),
                  ),
                ),
            ],
          ),
        );
      },
    );
  }
}
