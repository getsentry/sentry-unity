using System;
using Sentry.Extensibility;
using Sentry.Internal;

namespace Sentry.Unity.Android;

/// <summary>
/// The replay that the Android SDK records, for the events captured in C#.
/// </summary>
internal sealed class AndroidReplaySession : IReplaySession
{
    private readonly IAndroidReplayController _controller;

    public AndroidReplaySession(IAndroidReplayController controller) => _controller = controller;

    /// <summary>
    /// The replay session for the events captured in C#, with the replay paused and resumed with Unity, once the
    /// Android SDK is set up. Null when replay is off, or when the Android SDK isn't initialized at runtime.
    /// </summary>
    public static AndroidReplaySession? Setup(SentryUnityOptions options, Func<IAndroidReplayController> getController)
    {
        if (!options.Experimental.SessionReplay.IsEnabled)
        {
            return null;
        }

        var logger = options.DiagnosticLogger;
        if (options.AndroidNativeInitializationType is not NativeInitializationType.Runtime)
        {
            logger?.LogWarning(
                "Session replay requires the Android SDK to be initialized at runtime. " +
                "Ignoring it with initialization type '{0}'.",
                options.AndroidNativeInitializationType);
            return null;
        }

        logger?.LogDebug("Capturing the session replay for C# errors.");
        var controller = getController();
        HookReplayToUnityPauseAndResume(options, controller);
        return new AndroidReplaySession(controller);
    }

    // The replay id on the native scope, not the recording's: a replay buffered for errors only gets one once an
    // error captured it.
    public SentryId? ActiveReplayId => ToReplayId(_controller.GetReplayId());

    public SentryId? CaptureReplay(SentryEvent @event) => ToReplayId(_controller.CaptureReplay());

    // The native SDK's empty id (all zeros) means no replay.
    private static SentryId? ToReplayId(string? replayId)
    {
        if (replayId is null || !Guid.TryParse(replayId, out var guid) || guid == Guid.Empty)
        {
            return null;
        }

        return new SentryId(guid);
    }

    // The native SDK doesn't watch the app go to the background: Unity tells it, so the replay pauses there and no
    // segment covers the time away. Like the native SDK, a background longer than
    // the session interval ends the replay at the pause and starts a new one.
    private static void HookReplayToUnityPauseAndResume(SentryUnityOptions options, IAndroidReplayController controller)
    {
        options.DiagnosticLogger?.LogDebug(
            "Pausing and resuming session replay with the Unity application's lifecycle.");

        DateTime? pausedAt = null;
        void Pause()
        {
            pausedAt = DateTime.UtcNow;
            controller.PauseReplay();
        }

        void Resume()
        {
            var startNewSession = pausedAt is { } paused
                && DateTime.UtcNow - paused >= options.AutoSessionTrackingInterval;
            pausedAt = null;
            controller.ResumeReplay(startNewSession);
        }

        var monoBehaviour = SentryMonoBehaviour.Instance;
        monoBehaviour.ApplicationPausing += Pause;
        monoBehaviour.ApplicationResuming += Resume;
        options.NativeSupportCloseCallback += () =>
        {
            monoBehaviour.ApplicationPausing -= Pause;
            monoBehaviour.ApplicationResuming -= Resume;
        };
    }
}
