# Android Native Support

## Architecture

- Android native support is IL2CPP-only.
- `SentryNativeAndroid` configures Java SDK initialization, context/scope synchronization, installation ID, and crashed-last-run state.
- `SentryJava` owns JNI calls. Initialization status, init, installation ID, and crash state must run on Unity main thread.
- After Unity installs signal handlers, the Android NDK backend is reinstalled to retain native scope and tag data.
- Session replay keeps its JNI calls out of `SentryJava`: `UnityReplayRecorder` sets up the replay and hands it
  frames, and `AndroidReplayController` reads its id, captures it and pauses it. Both run them through
  `SentryJava`'s `RunJniSafe` and `RunJniSafeAndWait`. `AndroidReplaySession` sets up the replay for the .NET SDK,
  and `AndroidReplayIntegration` pauses and resumes it with Unity.

## Initialization Modes

- Runtime initialization writes `io.sentry.auto-init=false`; C# initializes the Java SDK later.
- Build-time initialization writes options to the Android manifest and lets Java auto-initialize.
- Runtime option changes cannot alter build-time initialization behavior.
- External initialization (Unity as a Library, experimental): the export ships no SDK, writes no manifest entries (they would merge into the app's), and keeps the ProGuard consumer rules. At runtime the game attaches if sentry-android is enabled in its process (no user, environment, or trace sync, no close, the NDK app-hang heartbeat only if the app enabled `enableNdkAppHangTracking`). In a secondary process (e.g. `:Unity`), where the app didn't initialize it, the game initializes it from the Unity options with its own cache directory (`cache/sentry-<process>`), so it doesn't take over the main process's session and persisted scope, and with ANR and tombstone reporting off, since the main process's SDK reports the exits of all the app's processes. There it continues the main process's trace, read from that SDK's persisted scope (`cache/sentry/<dsn hash>/.scope-cache/trace.json`) at start and on resume, and turns off its own trace generation. The symbol upload task goes into `unityLibrary/build.gradle` and runs after `merge<Variant>JniLibFolders`, since the app never builds `launcher`. In the main process without an SDK, native support is skipped. The process name comes from `Application.getProcessName` (API 28+) or `/proc/self/cmdline` below. C# sessions are off and the app's release and environment are used unless set.

## Export Processing

`AndroidManifestConfiguration` copies four Android artifacts into the exported Gradle project, configures `unityLibrary/build.gradle`, ProGuard rules, manifest values, and optional symbol upload.

The Java layer disables duplicate screenshots, auto-session tracking, activity lifecycle breadcrumbs, and user-interaction breadcrumbs/tracing because Unity/.NET owns them.

## Session Replay (Experimental)

- Replay is runtime-init only: build-time and external initialization log that it's ignored.
  The build-time options decide whether `GradleSetup` adds sentry-android-replay to `unityLibrary/build.gradle`,
  so replay turned on only in runtime code logs that the library is missing.
- The Kotlin standard library's version isn't in the SDK's source. `BuildAndroidSDK` reads it from
  sentry-android-replay's generated POM into `Sentry~/kotlin-stdlib.version`, which is copied into
  `unityLibrary/libs` with the AARs, and the Gradle line reads it from there.
  `download-native-sdks.ps1` treats Android artifacts without the file as missing.
- The Kotlin standard library comes from Maven, so Gradle merges it with the Kotlin of other Maven dependencies
  and takes the highest version. kotlin-stdlib 1.9.24's Gradle metadata constrains `kotlin-stdlib-jdk7` and `-jdk8`
  to 1.8.0 or later, so old split artifacts don't duplicate classes. A plugin that ships Kotlin as a local jar or aar
  in the project (e.g. External Dependency Manager copying jars into `Assets/Plugins/Android`) gives
  duplicate-class errors when replay is on.
- Replay stays off without async GPU readback, or when Unity's recorder fails to install: the replay's sample rates
  stay unset, so sentry-java never starts one. Errors and sessions still report.
- Unity captures the frames, and sentry-java encodes and sends them, through sentry-android-replay's internal hooks
  for hybrid SDKs: `ReplayIntegration.setRecorder` in the options callback, and each frame's RGBA pixels to the
  integration's `onScreenshotRecorded(byte[], int, int)` in one JNI call.
- sentry-java works out the recording's size from the window and hands it to the recorder's
  `onConfigurationChanged`, again on each rotation. Unity never reports a size: each config starts a new segment.
  sentry-java sizes a recorder set with `setRecorder` only while `SentryReplayOptions.isTrackConfiguration`
  is on (the default): Unity must leave it on.
- Unity's pause and resume drive the replay through its manual pause, so no segment covers the time away.
  sentry-java's own lifecycle watcher is off: `SentryJava.Init` turns off auto session tracking and app lifecycle
  breadcrumbs, which it needs. After a background longer than `AutoSessionTrackingInterval`, a new replay starts.
- `AndroidReplayIntegration` hooks Unity's pause and resume when `SentrySdk.Init` registers integrations, and
  unhooks them when the SDK closes. `SentryNativeAndroid.Configure` drops an earlier one first and adds it back only
  when replay runs, so options used for a second `Init` never hook twice.
- `proguard-sentry-unity.pro` keeps the replay classes and methods Unity reaches by name through JNI and its proxies,
  so minified builds keep their names.

## Constraints

- Historical Android ANRs are runtime-only; no manifest metadata exists for this setting.
- Local Android build steps and Maven-local version constraint: see `build.md`.

## Tests

- `test/Sentry.Unity.Android.Tests/SentryNativeAndroidTests.cs`
- `test/Sentry.Unity.Android.Tests/AndroidReplaySessionTests.cs`
- `test/Sentry.Unity.Android.Tests/SentryJavaTests.cs`
- `test/Sentry.Unity.Editor.Tests/Android/`
