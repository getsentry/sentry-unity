using System;
using System.Runtime.InteropServices;

namespace Sentry.Unity.Android;

/// <summary>
/// P/Invoke to `sentry-native` functions.
/// </summary>
/// <remarks>
/// The `sentry-native` SDK on Android is brought in through the `sentry-android-ndk`
/// maven package.
/// </remarks>
/// <see href="https://github.com/getsentry/sentry-java"/>
/// <see href="https://github.com/getsentry/sentry-native"/>
internal static class SentryNative
{
    /// <summary>
    /// Re-installs the sentry-native backend essentially retaking the signal handlers.
    /// </summary>
    /// <summary>
    /// Sentry's Android SDK initializes before Unity. But once Unity initializes, it takes the signal handler
    /// and does not forward the call to the original handler (sentry) before shutting down.
    /// This results in a crash captured by the Sentry Android SDK (Java/ART) layer captured crash report
    /// containing a tombstone, without any of the scope data such as tags set through
    /// Sentry SDKs C# -> Java -> C
    /// </summary>
    public static void ReinstallBackend() => ReinstallSentryNativeBackendStrategy();

    internal static void AppHangHeartbeat() => AppHangHeartbeatStrategy();

    internal static void AppHangPause() => AppHangPauseStrategy();

    // libsentry.io
    [DllImport("sentry")]
    private static extern void sentry_reinstall_backend();

    [DllImport("sentry")]
    private static extern void sentry_app_hang_heartbeat();

    [DllImport("sentry")]
    private static extern void sentry_app_hang_pause();

    // Testing
    internal static Action ReinstallSentryNativeBackendStrategy = sentry_reinstall_backend;
    internal static Action AppHangHeartbeatStrategy = sentry_app_hang_heartbeat;
    internal static Action AppHangPauseStrategy = sentry_app_hang_pause;
}
