# Apple Native Support

## Architecture

- `src/Sentry.Unity.iOS/` supplies iOS and Cocoa-backed macOS runtime support.
- C# calls exported Objective-C bridge functions through `__Internal`.
- iOS statically links Sentry Cocoa. macOS Cocoa bridge dynamically loads `Sentry.dylib` from app bundle.

## macOS Backends

- `MacosBackend` defaults to Auto: Cocoa under IL2CPP, Native under Mono.
- Cocoa: sentry-cocoa, IL2CPP-only.
- Native: sentry-native out-of-process backend, supports Mono and IL2CPP.
- On macOS IL2CPP, both code paths compile; `MacosBackend`, resolved by `MacosBackendExtensions.Resolve`, chooses runtime configuration.

## Cocoa Behavior

- Cocoa configuration initializes bridge, scope/context sync, SDK name, crashed-last-run, and IL2CPP installation ID.
- `EnableAppHangTracking` configures Cocoa app-hang tracking on iOS and macOS when the Cocoa backend is active.
- macOS Cocoa screenshots are disabled because UIKit is unavailable.
- Cocoa attachment synchronization is not implemented.
- iOS external initialization (experimental): C# never initializes or closes Cocoa, attaches only if the host app already initialized it, and keeps the host's SDK name. It doesn't sync user, environment, or trace to the host's scope, turns off C# session tracking, uses the host's release and environment unless set, puts the host's user on C# events (per event) and logs (at start and on resume) unless the game sets its own (`NativeAppUser`), continues the host's trace (`NativePropagationContext`, read through the bridge on every use) unless a sampled C# span is active. Transactions started through `Sentry.Unity.SentrySdk.StartTransaction(name, operation)` join the host's trace: as a child of the host's active span, inheriting its sampling decision and DSC, otherwise as a root with sampling deferred to the game.

## Session Replay (Experimental, iOS)

- Options: the Session Replay controls in the Advanced tab's Experimental section, or
  `options.Experimental.SessionReplay` in code. Replay is on when either sample rate is above 0.
- Replay is runtime-init only: `CocoaReplaySession.Setup` logs that build-time and external initialization ignore it.
  `SentryCocoaBridgeProxy.Init` passes the sample rates and quality to sentry-cocoa's `sessionReplay` options.
- `SentryNativeCocoa.Configure` decides before sentry-cocoa starts: `CanRecord`, then `Setup`, which sets the
  `CocoaReplaySession` for C# errors on the options (the Hub reads it before integrations register) and adds
  `CocoaReplayIntegration` with a close callback ahead of the one that closes sentry-cocoa.
- Unity always captures the frames, and sentry-cocoa encodes and sends them, through sentry-cocoa's
  `SentryObjCReplayScreenshotProvider` hook for hybrid SDKs
  ([getsentry/sentry-cocoa#9739](https://github.com/getsentry/sentry-cocoa/pull/9739), released in 9.36.1).
  sentry-cocoa's own capture costs a Unity game tens of milliseconds of main thread per frame, so it's never used.
- Without async GPU readback, `CocoaReplaySession.CanRecord` logs an error before init and sentry-cocoa gets no replay
  options. When the frame provider fails to install, or starting the replay throws, `CocoaReplayIntegration` logs an
  error, starts or keeps no replay, and leaves the session inert, so C# errors link to no replay. Errors and sessions
  still report.
- sentry-cocoa keeps the provider only until the SDK closes, so it's installed again on every SDK start, before the
  replay starts.
- sentry-cocoa takes no further frame until a request completes, so `UnityReplayRecorder` and the bridge complete
  every request exactly once: with a frame, or with the last frame on a failed capture, a pause, a stop or a
  disabled or destroyed recorder host. The last frame is black before the first, or after the window's size changed.
  After five failures in a row, Unity capture stays off until the SDK initializes again.
- The game's sentry-cocoa doesn't track sessions, so its replay doesn't start by itself: `CocoaReplayIntegration`
  installs the frame provider, samples and starts the replay, and hooks Unity's pause and resume when `SentrySdk.Init`
  registers integrations. Its `Dispose` unhooks them.
- Unity's pause and resume drive the replay through its manual pause, so no segment covers the time away. After a
  background longer than `AutoSessionTrackingInterval`, a new replay starts.
- `CocoaReplaySession` links C# errors to the replay. Its capture runs on the main thread: from another thread, the
  bridge waits up to 500 ms and treats a timeout as no replay.
- Closing the SDK, also for a second `SentrySdk.Init`, stops the replay and Unity's capture in the close callback,
  while sentry-cocoa still runs (the SDK disposes integrations after the native SDK closed), and clears the replay
  session it set on the options. `Configure` drops an earlier `CocoaReplayIntegration` first and adds one back only
  when replay runs, so a second `Init` runs one replay with its own options: Unity restarts the sentry-cocoa it
  started, while one the build started keeps running without replay.
- Keep the provider's entry points in the no-op, external and macOS bridges in sync.

## iOS Export

- iOS editor code is in `src/Sentry.Unity.Editor.iOS/`.
- It copies `Sentry.xcframework~` and bridge source, mutates the PBX project through reflection, embeds/links the framework, adds `-ObjC`, and can write build-time options into `main.mm`.
- Reflection avoids requiring iOS editor modules on Windows or Linux.
- External exports copy `SentryNativeBridgeExternal.m` as the bridge instead: it looks up the core classes of the app's own SDK (`SentrySDKInternal`, `SentryScope`, `SentryBreadcrumb`) at runtime and checks every selector with `respondsToSelector:`, as Unity builds without Objective-C exceptions. Keep its entry points in sync with the other bridges.
- External exports copy no framework and add the symbol upload build phase to `UnityFramework`, which an embedding app builds.
- Disabled/unconfigured iOS still installs a no-op bridge so P/Invoke symbols resolve.
- Changing an append build from build-time to runtime/disabled requires a Replace export; postprocessing fails rather than preserve stale `main.mm` initialization.

## Tests

- `test/Sentry.Unity.iOS.Tests/SentryNativeIosTests.cs`
- `test/Sentry.Unity.iOS.Tests/CocoaReplayTests.cs`
- `test/Sentry.Unity.Editor.iOS.Tests/BuildPostProcessorTests.cs`
- `test/Sentry.Unity.Editor.iOS.Tests/SentryXcodeProjectTests.cs`
