# Native Desktop And Console Support

## Architecture

- `src/Sentry.Unity.Native/` supports Windows, Linux, the macOS Native backend, Xbox, PS5, and Switch variants.
- It initializes sentry-native, synchronizes scope/context/debug images, caches crashed-last-run by database path, and closes at quit.
- `sentry_get_crashed_last_run` clears native state; SDK caches its result for the process lifetime. Do not make it repeatable.
- Native backend reinstalls before first scene after Unity takes crash/signal handlers.
- Native logger forwarding to C# exists only under IL2CPP.
- Desktop library is named `sentry-native`; plain `sentry` resolves to the managed `Sentry.dll` under Mono. Renamed in `build/native-sdks.targets`, so the package already ships it that way.
- Android keeps `sentry` because sentry-java loads its AAR library by name, so it gets its own `Sentry.Unity.Native.Android.dll`.

## Backend Choices

`WindowsBackend`, `MacosBackend` and `LinuxBackend` on the options choose the backend; the Advanced tab shows them under Native Support.

| Platform | Default | Alternative |
| --- | --- | --- |
| Windows | Native (`sentry-crash.exe`) | Crashpad |
| Linux | Native (`sentry-crash`) | In-process Breakpad |
| macOS | Auto | Cocoa, or Native (`sentry-crash`) |

macOS Auto resolves to Cocoa under IL2CPP and Native under Mono, at build time from the Standalone scripting backend (`BuildPostProcess.GetMacosBackendDir`) and at runtime from `UnityInfo.IL2CPP` (`MacosBackendExtensions.Resolve`).

When the player uses a Native backend, the untouched default 2 s shutdown timeout is raised to 10 seconds; a user-set value is kept, with a warning when it is below 10 seconds.

## Post-Build Behavior

`Sentry.Unity.Editor/Native/BuildPostProcess.cs` selects `SentryNative~` (Native) or `Sentry~` (Crashpad, Breakpad, Cocoa), clears stale handler artifacts when switching backend, copies runtime libraries to player locations, and leaves symbols in package for upload.

- Windows: runtime files beside player `.exe`; the library lands as `sentry-native.dll`. Both
  architectures ship, under `x86/` and `x64/` inside each backend folder, because Unity still
  builds a 32-bit standalone player. `BuildTarget.StandaloneWindows` picks `x86/`.
- Linux: `libsentry-native.so` under `<Player>_Data/Plugins/<arch>` (`x86_64` or `ARM64`, from the Linux build settings' architecture); native daemon beside executable.
- macOS: `libsentry-native.dylib` in `.app/Contents/PlugIns`; handler in `.app/Contents/MacOS`. Cocoa's `Sentry.dylib` keeps its name, it is dlopened not P/Invoked.
- Post-build copies names through unchanged; stale cleanup wipes pre-rename names.
- Placement is what sentry-native probes by default. `SentryUnityOptions.NativeHandlerPath` overrides it via `handler_path`, for handlers staged somewhere else; sidecars the handler resolves relative to itself, such as `crashpad_wer.dll`, move with it.

## Console Plugins

- PS5/Xbox libraries are user-supplied: `Assets/Plugins/Sentry/{PS5,XSX,XB1}/`.
- Switch needs user-supplied static `libsentry.a` and `libzstd.a` per target in `Assets/Plugins/Sentry/{Switch,Switch2}`. It is the only platform that binds `__Internal`, so a missing library is a link error, which is why it alone ships stubs.
- `SwitchNativeStub` copies `Plugins/Switch/SentryStub~/sentry_native_stubs.c` into the user's plugin directory while the libraries are missing and deletes it once they arrive. Copying is limited to the active build target; deletion is not, because a stale stub shadows the libraries beside it.
- The template lives behind a `~` so the AssetDatabase never imports it. Importer settings cannot be written to an immutable package, so it must not become a package asset.
- A copy whose content differs from the template, line endings normalized away, is rewritten from it. That is what refreshes already-copied stubs on upgrade, so editing the template is all a stub change takes. `SwitchNativeStubTests.Stub_ContainsEverySwitchNativeBinding` keeps the template covering every `__Internal` entry point.
- Console and Android assemblies compile separately with platform defines. Chained `Csc` targets in `Sentry.Unity.Native.csproj`.

## Tests

- `test/Sentry.Unity.Editor.Tests/Native/BuildPostProcessTests.cs`
- Platform integration coverage: `test/Scripts.Integration.Test/`
