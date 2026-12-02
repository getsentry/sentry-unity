# Android Native Support

## Architecture

- Android native support is IL2CPP-only.
- `SentryNativeAndroid` configures Java SDK initialization, context/scope synchronization, installation ID, and crashed-last-run state.
- `SentryJava` owns JNI calls. Initialization status, init, installation ID, and crash state must run on Unity main thread.
- After Unity installs signal handlers, the Android NDK backend is reinstalled to retain native scope and tag data.

## Initialization Modes

- Runtime initialization writes `io.sentry.auto-init=false`; C# initializes the Java SDK later.
- Build-time initialization writes options to the Android manifest and lets Java auto-initialize.
- Runtime option changes cannot alter build-time initialization behavior.
- External initialization (Unity as a Library, experimental): the export ships no SDK, writes no manifest entries (they would merge into the app's), and keeps the ProGuard consumer rules. At runtime the game attaches if sentry-android is enabled in its process (no user, environment, or trace sync, no close, the NDK app-hang heartbeat only if the app enabled `enableNdkAppHangTracking`). In a secondary process (e.g. `:Unity`), where the app didn't initialize it, the game initializes it from the Unity options with its own cache directory (`cache/sentry-<process>`), so it doesn't take over the main process's session and persisted scope, and with ANR and tombstone reporting off, since the main process's SDK reports the exits of all the app's processes. There it continues the main process's trace, read from that SDK's persisted scope (`cache/sentry/<dsn hash>/.scope-cache/trace.json`) at start and on resume, and turns off its own trace generation. The symbol upload task goes into `unityLibrary/build.gradle` and runs after `merge<Variant>JniLibFolders`, since the app never builds `launcher`. In the main process without an SDK, native support is skipped. The process name comes from `Application.getProcessName` (API 28+) or `/proc/self/cmdline` below. C# sessions are off and the app's release and environment are used unless set.

## Export Processing

`AndroidManifestConfiguration` copies four Android artifacts into the exported Gradle project, configures `unityLibrary/build.gradle`, ProGuard rules, manifest values, and optional symbol upload.

The Java layer disables duplicate screenshots, auto-session tracking, activity lifecycle breadcrumbs, and user-interaction breadcrumbs/tracing because Unity/.NET owns them.

## Session Replay (Experimental)

- `options.Experimental.SessionReplay` is set in the Advanced tab's Experimental section
  (`ScriptableSentryUnityOptions.ToSentryUnityOptions` copies it) and can be overridden in code.
  Replay is enabled when `SessionSampleRate` or `OnErrorSampleRate` is above 0.
- Packaging:
  - `sentry-android-replay-release.aar` ships in `Sentry~` next to the other artifacts.
  - `GradleSetup` adds it to `unityLibrary/build.gradle` only when replay is enabled in the build-time options,
    together with `org.jetbrains.kotlin:kotlin-stdlib` from Maven, at the version sentry-android-replay builds with.
  - That version isn't in the SDK's source: `BuildAndroidSDK` reads it from sentry-android-replay's generated POM
    and writes `kotlin-stdlib.version` into `Sentry~`. It's copied into `unityLibrary/libs` with the AARs,
    and the Gradle line reads it from there.
  - `download-native-sdks.ps1` treats Android artifacts without `kotlin-stdlib.version` as missing.
  - Without replay, the Sentry dependency block is unchanged.
  - Adding and clearing recognize both variants of the block,
    so a persisted Gradle project follows replay and native support being toggled.
- Replay is runtime-init only:
  - `SentryJava.Init` installs Unity's recorder, then sets the replay's quality and sample rates.
  - Build-time and external initialization log that replay is ignored.
  - A missing replay library logs an error asking to enable replay in the build-time options.
- Frame capture:
  - Unity captures the frames, and sentry-java encodes and sends them. sentry-java never captures them itself.
  - Without `SystemInfo.supportsAsyncGPUReadback`, or when installing the recorder fails,
    `SentryJava.Init` logs an error and leaves the replay's sample rates unset, so sentry-java never starts a replay.
    Errors and sessions are reported as usual.
  - `UnityReplayRecorder` uses sentry-android-replay's internal hooks for Hybrid SDKs.
    In the options callback, it passes a `ReplayRecorderFactory` proxy to `ReplayIntegration.setRecorderFactory`.
    When the replay registers, the factory gets the `ReplayFrameReceiver` and returns Unity's `Recorder` proxy.
  - The proxies' methods carry the Java method names and `[Preserve]`, for Unity's reflection dispatch
    and against code stripping. Unity hands their exceptions back to Java, so each recorder method logs its own.
  - sentry-java calls the recorder on Android's UI thread, which only updates flags and the frame config.
  - sentry-java works out the frame config from the app's root view and hands it to `onConfigurationChanged`:
    once the window has a size, again on each window size change (rotation included), and after each restart.
    The recorder captures nothing until it has a config.
  - Unity never reports a size: each config starts a new segment, so an extra call would split segments.
  - The config follows the window, not `Screen.width/height`, which can be a lower render resolution
    (`Screen.SetResolution`): sentry-java scales recorded touches, which are in window pixels, by it.
    The capture texture follows `Screen.width/height`, and the blit scales it to the config's size.
  - At the config's frame rate, Unity's main thread captures the screen at end of frame,
    blits it top-down into an RGBA render texture at the recording size (`SentryScreenshot.BlitScreen`)
    and reads it back with `AsyncGPUReadback.RequestIntoNativeArray` into one persistent `NativeArray`.
    The readback callback only checks the frame and queues it.
  - `SentryJava`'s scope sync thread, attached to the JVM, copies the frame out of the `NativeArray`
    and hands its RGBA bytes to `onFrame`. That's one JNI call through a method ID looked up once on the
    receiver's class, since `FindClass` doesn't see the app's classes on that thread.
    Unity copies the bytes into a new Java array, which sentry-java keeps; the recorder deletes its local ref.
    sentry-java copies them into its bitmap on its own executor.
  - At most one frame waits: no capture starts while a readback is pending or a frame is queued,
    so the readback never writes the pixels being copied.
  - Unity's main thread allocates and frees the `NativeArray`, under a lock the copy also takes,
    so stopping or closing frees it even with a frame queued. It's never freed during a readback.
    In the Editor, the safety checks block any access, from any thread, until the readback completes.
  - A started recorder captures until it's paused: sentry-java only resumes a paused one.
- `proguard-sentry-unity.pro` keeps the replay classes Unity reaches through JNI and proxies:
  a proxy's interface and the methods Unity calls by name must keep their names in minified builds.
- Replays for C# errors:
  - sentry-java samples and starts the replay itself.
  - `AndroidReplaySession` is the .NET SDK's replay session: the replay id of the dynamic sampling context
    comes from the Java scope.
  - The .NET client calls `captureReplay` for each error event
    and puts the returned replay id on that event's dynamic sampling context.
    Other events get the Java scope's current replay id.
- Background and foreground:
  - Unity's pause and resume drive the replay.
    sentry-java only pauses and resumes it from its app lifecycle watcher, which it installs only with
    auto session tracking or app lifecycle breadcrumbs on. `SentryJava.Init` turns both off.
  - A pause is the replay's manual pause. sentry-java resumes a replay paused for the background
    when the device reconnects, which happens in the background too, but not a manually paused one.
  - Resuming moves the replay's timeline to the return, so no segment covers the time away.
  - After a background longer than `AutoSessionTrackingInterval`, the replay is resumed and then ended right away
    (`onAppForegrounded(true)`), so it ends at the pause without a segment for the time away, and a new one starts.
  - Frames read back or handed over after the pause are dropped, so none lands after the pause segment.

## Constraints

- Android native ANR and C# ANR monitor different threads; both can report one full hang.
- Historical Android ANRs are runtime-only; no manifest metadata exists for this setting.
- Local Android build steps and Maven-local version constraint: see `build.md`.

## Tests

- `test/Sentry.Unity.Android.Tests/SentryNativeAndroidTests.cs`
- `test/Sentry.Unity.Android.Tests/SentryJavaTests.cs`
- `test/Sentry.Unity.Editor.Tests/Android/`
