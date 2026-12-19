# Kestrel for the phone

The Android app for Kestrel (see the main README and PRODUCT.md, "The phone app"). It connects to Kestrel on the PC over the home
Wi-Fi, the same way as Shiori and Tether, and does everything the PC app does.

- `lib/core`: the connection (`conn.dart`, `api.dart`, `net.dart`), the models that mirror the PC's (`models.dart`), a place's files
  and the actions on them (`place.dart`), the phone's own choices (`prefs.dart`, `store.dart`), and sample data (`demo.dart`).
- `lib/ui`: the frame (`shell.dart`), a folder or All (`place_page.dart`, `grid.dart`), the viewer, Move to / Copy to
  (`move_sheet.dart`), sort and filters, tags, settings and the phone's own look (`look.dart`, `look_page.dart`).
- `flutter test` runs the tests and draws every screen with sample data into `build/shots`, folded (412 wide) and open (840 wide).
- `python tool/make_icons.py` draws the Android icons from `src/Kestrel.App/Assets/kestrel.svg`.
- The build sets the version with `--dart-define=KESTREL_VERSION=x.y.z` (from the PC app's `<Version>`), and signs with the key in
  `KESTREL_KEYSTORE` / `KESTREL_KEYSTORE_PASSWORD` when they're set.
