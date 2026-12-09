using System;
using UnityEngine;

namespace Sentry.Unity;

/// <summary>
/// Experimental options. APIs in this group may change without notice and their default values
/// may change between releases. Set the values you depend on explicitly.
/// </summary>
[Serializable]
public class ExperimentalSentryUnityOptions
{
    /// <summary>
    /// Selects the native backend to use on macOS. Defaults to <see cref="Sentry.Unity.MacosBackend.Cocoa"/>,
    /// which requires IL2CPP. Use <see cref="Sentry.Unity.MacosBackend.Native"/> for the out-of-process
    /// sentry-native backend, which uploads crashes immediately and supports both IL2CPP and Mono.
    /// When set to <see cref="Sentry.Unity.MacosBackend.Native"/>, <c>ShutdownTimeout</c> is raised to
    /// a minimum of 10 seconds so the out-of-process handler has time to flush before the player exits.
    /// </summary>
    [field: SerializeField] public MacosBackend MacosBackend { get; set; } = MacosBackend.Cocoa;

    /// <summary>
    /// Selects the native backend to use on Windows. Defaults to <see cref="Sentry.Unity.WindowsBackend.Crashpad"/>,
    /// which ships <c>crashpad_handler.exe</c> as the out-of-process handler. Use
    /// <see cref="Sentry.Unity.WindowsBackend.Native"/> for sentry-native's new out-of-process <c>sentry-crash.exe</c>
    /// daemon, which uploads crashes immediately.
    /// When set to <see cref="Sentry.Unity.WindowsBackend.Native"/>, <c>ShutdownTimeout</c> is raised to
    /// a minimum of 10 seconds so the out-of-process handler has time to flush before the player exits.
    /// </summary>
    [field: SerializeField] public WindowsBackend WindowsBackend { get; set; } = WindowsBackend.Crashpad;

    /// <summary>
    /// Selects the native backend to use on Linux. Defaults to <see cref="Sentry.Unity.LinuxBackend.Breakpad"/>,
    /// the in-process handler that uploads crashes on the next launch. Use
    /// <see cref="Sentry.Unity.LinuxBackend.Native"/> for sentry-native's new out-of-process <c>sentry-crash</c>
    /// daemon, which uploads crashes immediately.
    /// When set to <see cref="Sentry.Unity.LinuxBackend.Native"/>, <c>ShutdownTimeout</c> is raised to
    /// a minimum of 10 seconds so the out-of-process handler has time to flush before the player exits.
    /// </summary>
    [field: SerializeField] public LinuxBackend LinuxBackend { get; set; } = LinuxBackend.Breakpad;

    /// <summary>
    /// Session replay on Android and iOS. Off by default.
    /// Set in the Advanced tab's Experimental section of the Sentry configuration window; code can override the values
    /// in the options configuration. The build adds the replay library to the Android project only when replay is
    /// enabled in the options used at build time. Replay needs the native SDK initialized at runtime:
    /// <see cref="SentryUnityOptions.AndroidNativeInitializationType"/> or
    /// <see cref="SentryUnityOptions.IosNativeInitializationType"/> set to
    /// <see cref="NativeInitializationType.Runtime"/>.
    /// </summary>
    [field: SerializeField] public SessionReplayOptions SessionReplay { get; private set; } = new();

    /// <summary>
    /// Legacy opt-in for native app hang detection. Use <see cref="SentryUnityOptions.EnableAppHangTracking"/>
    /// instead. This property will be removed in a future version.
    /// </summary>
    [Obsolete("Use EnableAppHangTracking instead. This property will be removed in a future version.")]
    [field: SerializeField] public bool EnableNativeAppHangTracking { get; set; } = false;
}
