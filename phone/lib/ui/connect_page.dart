import 'dart:async';
import 'dart:io';

import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../core/api.dart';
import '../core/conn.dart';
import '../core/net.dart';
import 'look.dart';
import 'widgets.dart';

/// Pairing with Kestrel on the PC, the same way as Shiori and Tether: the phone finds the PC on the home Wi-Fi, and a 6-digit
/// code from Kestrel's Settings › Phone proves it's yours.
class ConnectPage extends StatefulWidget {
  const ConnectPage({super.key});

  /// The screenshots test draws this page without a network.
  static bool quiet = false;

  @override
  State<ConnectPage> createState() => _ConnectPageState();
}

class _ConnectPageState extends State<ConnectPage> {
  List<Found> _found = [];
  bool _looking = false;
  Timer? _again;
  String? _chosenUrl, _chosenName;
  final _code = TextEditingController();
  final _address = TextEditingController();
  final _device = TextEditingController(text: _defaultName());
  String? _error;
  bool _pairing = false, _manual = false;

  static String _defaultName() {
    try {
      final h = Platform.localHostname;
      if (h.isNotEmpty && h != 'localhost') return h;
    } catch (_) {}
    return 'Phone';
  }

  @override
  void initState() {
    super.initState();
    if (ConnectPage.quiet) return;
    _look();
    _again = Timer.periodic(const Duration(seconds: 4), (_) {
      if (_chosenUrl == null) _look();
    });
  }

  @override
  void dispose() {
    _again?.cancel();
    _code.dispose();
    _address.dispose();
    _device.dispose();
    super.dispose();
  }

  Future<void> _look() async {
    if (_looking) return;
    setState(() => _looking = true);
    final f = await Net.discover(wait: const Duration(milliseconds: 1800));
    if (!mounted) return;
    setState(() {
      _found = f;
      _looking = false;
    });
  }

  Future<void> _useAddress() async {
    var a = _address.text.trim();
    if (a.isEmpty) return;
    if (!a.contains(':')) a = '$a:47831';
    final url = 'http://$a';
    setState(() {
      _error = null;
      _pairing = true;
    });
    try {
      final h = await HttpApi.helloAt(url, timeout: const Duration(seconds: 4));
      if (h.app != 'kestrel') throw ApiError('Something answered there, but it isn\'t Kestrel.');
      setState(() {
        _chosenUrl = url;
        _chosenName = h.name;
      });
    } on ApiError catch (e) {
      setState(() => _error = e.message);
    } catch (e) {
      setState(() => _error = 'Nothing answered at $a. Check the address in Kestrel\'s Settings › Phone on the PC.');
    } finally {
      if (mounted) setState(() => _pairing = false);
    }
  }

  Future<void> _pair() async {
    final code = _code.text.replaceAll(RegExp(r'\D'), '');
    if (code.length != 6 || _chosenUrl == null) {
      setState(() => _error = 'Type the 6 digits shown on the PC.');
      return;
    }
    setState(() {
      _pairing = true;
      _error = null;
    });
    final err = await Conn.I.pair(_chosenUrl!, code, _device.text.trim().isEmpty ? 'Phone' : _device.text.trim());
    if (!mounted) return;
    setState(() {
      _pairing = false;
      _error = err;
    });
  }

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    final pad = MediaQuery.paddingOf(context);
    return Scaffold(
      backgroundColor: S.ground,
      body: Center(
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: 520),
          child: ListView(
            padding: EdgeInsets.fromLTRB(22, pad.top + 36, 22, pad.bottom + 24),
            children: [
              Row(
                children: [
                  ClipRRect(borderRadius: BorderRadius.circular(14), child: Image.asset('assets/logo.png', width: 56, height: 56)),
                  const SizedBox(width: 16),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          'Kestrel',
                          style: TextStyle(fontSize: 28, fontWeight: FontWeight.w800, color: S.text),
                        ),
                        Text('Sort your pictures from the sofa', style: TextStyle(color: S.sec, fontSize: 14)),
                      ],
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 30),
              if (_chosenUrl == null) ..._find() else ..._codeStep(),
            ],
          ),
        ),
      ),
    );
  }

  List<Widget> _find() => [
    Text(
      'Connect to your PC',
      style: TextStyle(fontSize: 20, fontWeight: FontWeight.w800, color: S.text),
    ),
    const SizedBox(height: 6),
    Text('Open Kestrel on the PC, with the phone on the same Wi-Fi. It shows up here by itself.', style: TextStyle(color: S.sec, height: 1.4)),
    const SizedBox(height: 18),
    Container(
      decoration: BoxDecoration(
        color: S.panel,
        borderRadius: BorderRadius.circular(L.corner.clamp(8, 22)),
        border: Border.all(color: S.line),
      ),
      child: Column(
        children: [
          for (final f in _found)
            ListTile(
              contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 4),
              leading: Container(
                width: 42,
                height: 42,
                decoration: BoxDecoration(gradient: L.grad, borderRadius: BorderRadius.circular(12)),
                child: Icon(Icons.computer_rounded, color: L.onAccent),
              ),
              title: Text(f.hello.name, style: const TextStyle(fontWeight: FontWeight.w800)),
              subtitle: Text(
                '${f.ip} · Kestrel ${f.hello.version}${f.hello.pairing ? ' · waiting for a phone' : ''}',
                style: TextStyle(color: S.faint, fontSize: 12.5),
              ),
              trailing: Icon(Icons.chevron_right_rounded, color: S.sec),
              onTap: () => setState(() {
                _chosenUrl = f.baseUrl;
                _chosenName = f.hello.name;
                _error = null;
              }),
            ),
          ListTile(
            leading: SizedBox(
              width: 42,
              height: 42,
              child: Center(
                child: _looking
                    ? SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2.4, color: L.accent))
                    : Icon(Icons.wifi_find_rounded, color: S.sec),
              ),
            ),
            title: Text(_found.isEmpty ? 'Looking for Kestrel on your Wi-Fi…' : 'Still looking for others…', style: TextStyle(color: S.sec)),
            subtitle: _found.isEmpty
                ? Text(
                    'Not showing? Check Kestrel is open, and in its Settings › Phone that "Let the phone connect" is on. Its firewall button helps too.',
                    style: TextStyle(color: S.faint, fontSize: 12.5, height: 1.35),
                  )
                : null,
          ),
        ],
      ),
    ),
    const SizedBox(height: 14),
    if (!_manual)
      Align(
        alignment: Alignment.centerLeft,
        child: TextButton.icon(
          onPressed: () => setState(() => _manual = true),
          icon: Icon(Icons.edit_outlined, color: L.accent, size: 18),
          label: Text(
            'Type the PC\'s address instead',
            style: TextStyle(color: L.accent, fontWeight: FontWeight.w700),
          ),
        ),
      )
    else ...[
      const SizedBox(height: 6),
      Text('The PC\'s address (Kestrel shows it in Settings › Phone)', style: TextStyle(color: S.sec, fontSize: 13)),
      const SizedBox(height: 8),
      Row(
        children: [
          Expanded(
            child: TextField(
              controller: _address,
              keyboardType: const TextInputType.numberWithOptions(decimal: true),
              decoration: const InputDecoration(hintText: '192.168.0.20'),
              onSubmitted: (_) => _useAddress(),
            ),
          ),
          const SizedBox(width: 10),
          GradButton(label: 'Next', onTap: _useAddress, busy: _pairing),
        ],
      ),
    ],
    if (_error != null)
      Padding(
        padding: const EdgeInsets.only(top: 12),
        child: Text(_error!, style: const TextStyle(color: Look.danger)),
      ),
  ];

  List<Widget> _codeStep() => [
    Row(
      children: [
        IconButton(
          onPressed: () => setState(() {
            _chosenUrl = null;
            _error = null;
          }),
          icon: const Icon(Icons.arrow_back_rounded),
        ),
        Expanded(
          child: Text(
            'Pair with ${_chosenName ?? 'the PC'}',
            style: TextStyle(fontSize: 20, fontWeight: FontWeight.w800, color: S.text),
          ),
        ),
      ],
    ),
    const SizedBox(height: 8),
    _Step(n: 1, text: 'On the PC, open Kestrel\'s Settings (S) › Phone.'),
    _Step(n: 2, text: 'Choose "Make a pairing code".'),
    _Step(n: 3, text: 'Type the 6 digits here.'),
    const SizedBox(height: 18),
    TextField(
      controller: _code,
      autofocus: true,
      keyboardType: TextInputType.number,
      inputFormatters: [FilteringTextInputFormatter.digitsOnly, LengthLimitingTextInputFormatter(6)],
      textAlign: TextAlign.center,
      style: TextStyle(fontSize: 34, letterSpacing: 14, fontWeight: FontWeight.w800, color: S.text, fontFamily: 'JetBrains Mono'),
      decoration: InputDecoration(
        hintText: '000000',
        hintStyle: TextStyle(color: S.line2, letterSpacing: 14),
      ),
      onChanged: (v) {
        if (v.length == 6) _pair();
      },
      onSubmitted: (_) => _pair(),
    ),
    const SizedBox(height: 14),
    TextField(
      controller: _device,
      decoration: const InputDecoration(labelText: 'This phone\'s name (shown on the PC)'),
    ),
    const SizedBox(height: 18),
    GradButton(label: 'Pair', icon: Icons.link_rounded, onTap: _pair, busy: _pairing, expand: true),
    if (_error != null)
      Padding(
        padding: const EdgeInsets.only(top: 14),
        child: Text(_error!, style: const TextStyle(color: Look.danger, height: 1.35)),
      ),
  ];
}

class _Step extends StatelessWidget {
  const _Step({required this.n, required this.text});
  final int n;
  final String text;

  @override
  Widget build(BuildContext context) {
    Theme.of(context);
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 5),
      child: Row(
        children: [
          Container(
            width: 26,
            height: 26,
            alignment: Alignment.center,
            decoration: BoxDecoration(color: L.tint(0.2, S.ground), shape: BoxShape.circle),
            child: Text(
              '$n',
              style: TextStyle(color: L.accent, fontWeight: FontWeight.w800),
            ),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Text(text, style: TextStyle(color: S.text, fontSize: 14.5)),
          ),
        ],
      ),
    );
  }
}
