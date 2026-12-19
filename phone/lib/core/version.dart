/// Set by the build (--dart-define=KESTREL_VERSION=x.y.z), the same number as the PC app.
const appVersion = String.fromEnvironment('KESTREL_VERSION', defaultValue: 'dev');
