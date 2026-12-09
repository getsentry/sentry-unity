# Native Desktop And Console Support

## Architecture

- `src/Sentry.Unity.Native/` supports Windows, Linux, experimental macOS native backend, Xbox, PS5, and Switch variants.
- It initializes sentry-native, synchronizes scope/context/debug images, caches crashed-last-run by database path, and closes at quit.
- `sentry_get_crashed_last_run` clears native state; SDK caches its result for the process lifetime. Do not make it repeatable.
- Native backend reinstalls before first scene after Unity takes crash/signal handlers.
- Native logger forwarding to C# exists only under IL2CPP.
- Desktop library is named `sentry-native`; plain `sentry` resolves to the managed `Sentry.dll` under Mono. Renamed in `build/native-sdks.targets`, so the package already ships it that way.
- Android keeps `sentry` because sentry-java loads its AAR library by name, so it gets its own `Sentry.Unity.Native.Android.dll`.

## Backend Choices

| Platform | Default | Experimental native |
| --- | --- | --- |
| Windows | Crashpad | `sentry-crash.exe` |
| Linux | In-process Breakpad | `sentry-crash` |
| macOS | Cocoa | `sentry-crash` in `SentryCrash.bundle` |

Experimental native modes raise minimum shutdown timeout to 10 seconds.

## Post-Build Behavior

`Sentry.Unity.Editor/Native/BuildPostProcess.cs` selects legacy `Sentry~` or experimental `SentryNative~`, clears stale handler artifacts when switching backend, copies runtime libraries to player locations, and leaves symbols in package for upload. macOS doesn't copy anything after the build; see below.

- Windows: runtime files beside player `.exe`; the library lands as `sentry-native.dll`. Both
  architectures ship, under `x86/` and `x64/` inside each backend folder, because Unity still
  builds a 32-bit standalone player. `BuildTarget.StandaloneWindows` picks `x86/`.
- Linux: `libsentry-native.so` under `<Player>_Data/Plugins/<arch>` (`x86_64` or `ARM64`, from the Linux build settings' architecture); native daemon beside executable.
- macOS: the binaries are Unity plugins (`Plugins/macOS/Sentry.dylib`, `Plugins/macOS/libsentry-native.dylib`, `Plugins/macOS/SentryCrash.bundle`), so Unity places them in `.app/Contents/PlugIns` before it signs the app, and in an Xcode export too. Anything written into the app after the build breaks its signature. `Native/MacOSNativePlugins.cs` sets each importer's include-in-build delegate so only the selected backend ships, and none when native support is off; before the build it fails with `BuildFailedException` when a file of the selected backend is missing, warns when a plugin isn't found, removes the other backend's files from an existing app, fails an Xcode Append export whose `PlugIns` still hold a plugin this build doesn't ship (it never deletes from an export), and makes the package's `sentry-crash` executable. Cocoa's `Sentry.dylib` keeps its name, it is dlopened not P/Invoked. Every macOS dSYM stays in `Plugins/macOS/Symbols~` for upload.
- Post-build copies names through unchanged; stale cleanup wipes pre-rename names.
- Windows and Linux placement is what sentry-native probes by default. On macOS `SentryNativeBridge` points `handler_path` at `Contents/PlugIns/SentryCrash.bundle/Contents/MacOS/sentry-crash` (`MacosNativeHandlerPath`). `SentryUnityOptions.NativeHandlerPath` overrides it via `handler_path`, for handlers staged somewhere else; sidecars the handler resolves relative to itself, such as `crashpad_wer.dll`, move with it.

## Console Plugins

- PS5/Xbox libraries are user-supplied: `Assets/Plugins/Sentry/{PS5,XSX,XB1}/`.
- Switch needs user-supplied static `libsentry.a` and `libzstd.a` per target in `Assets/Plugins/Sentry/{Switch,Switch2}`. It is the only platform that binds `__Internal`, so a missing library is a link error, which is why it alone ships stubs.
- `SwitchNativeStub` copies `Plugins/Switch/SentryStub~/sentry_native_stubs.c` into the user's plugin directory while the libraries are missing and deletes it once they arrive. Copying is limited to the active build target; deletion is not, because a stale stub shadows the libraries beside it.
- The template lives behind a `~` so the AssetDatabase never imports it. Importer settings cannot be written to an immutable package, so it must not become a package asset.
- A copy whose content differs from the template, line endings normalized away, is rewritten from it. That is what refreshes already-copied stubs on upgrade, so editing the template is all a stub change takes. `SwitchNativeStubTests.Stub_ContainsEverySwitchNativeBinding` keeps the template covering every `__Internal` entry point.
- Console and Android assemblies compile separately with platform defines. Chained `Csc` targets in `Sentry.Unity.Native.csproj`.

## Tests

- `test/Sentry.Unity.Editor.Tests/Native/BuildPostProcessTests.cs`
- `test/Sentry.Unity.Editor.Tests/Native/MacOSNativePluginsTests.cs`
- `test/Sentry.Unity.Tests/MacosNativeHandlerPathTests.cs`
- Platform integration coverage: `test/Scripts.Integration.Test/`
