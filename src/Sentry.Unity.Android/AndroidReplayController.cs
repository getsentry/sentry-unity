using UnityEngine;

namespace Sentry.Unity.Android;

internal interface IAndroidReplayController
{
    public string? GetReplayId();
    public string? CaptureReplay();
    public void PauseReplay();
    public void ResumeReplay(bool startNewSession);
}

/// <summary>
/// JNI access to the Android SDK's session replay, through <see cref="SentryJava"/>'s JNI calls.
/// </summary>
internal sealed class AndroidReplayController : IAndroidReplayController
{
    private readonly SentryJava _sentryJava;

    public AndroidReplayController(SentryJava sentryJava) => _sentryJava = sentryJava;

    // The replay id on the native SDK's scope: set while a session is recorded, or once an error captured its replay.
    public string? GetReplayId() => _sentryJava.RunJniSafeAndWait(() =>
    {
        using var sentry = new AndroidJavaClass("io.sentry.android.core.InternalSentrySdk");
        using var scope = sentry.CallStatic<AndroidJavaObject>("getCurrentScope");
        using var replayId = scope?.Call<AndroidJavaObject>("getReplayId");
        return replayId?.Call<string>("toString");
    });

    // Captures the replay for an error, like the native SDK does for its own errors. Returns the replay's id, empty
    // when the error has no replay (none recorded, or not sampled for errors).
    public string? CaptureReplay() => _sentryJava.RunJniSafeAndWait(() =>
    {
        using var replayController = GetReplayController();
        // `captureReplay(Boolean isTerminating)` takes a boxed Boolean.
        using var isTerminating = new AndroidJavaObject("java.lang.Boolean", false);
        using var replayId = replayController?.Call<AndroidJavaObject>("captureReplay", isTerminating);
        return replayId?.Call<string>("toString");
    });

    // Pauses the replay, ending its current segment. It's the replay's manual pause, so nothing but `ResumeReplay`
    // resumes it: the replay resumes itself when the device reconnects, which happens in the background too.
    public void PauseReplay() => _sentryJava.RunJniSafe(() =>
    {
        using var replayController = GetReplayController();
        replayController?.Call("pause");
    });

    // Resumes the replay. Its next segment starts now, so none covers the time away. With `startNewSession`, the
    // replay then ends and a new one starts, sampled as the replay samples sessions. Ending a replay sends a segment
    // from its last one to now; with the timeline moved to now and no frames since the pause, it sends none. Both
    // calls are queued in order on Android's UI thread.
    public void ResumeReplay(bool startNewSession) => _sentryJava.RunJniSafe(() =>
    {
        using var replayController = GetReplayController();
        replayController?.Call("resume");
        if (startNewSession)
        {
            replayController?.Call("onAppForegrounded", true);
        }
    });

    private static AndroidJavaObject? GetReplayController()
    {
        using var sentry = new AndroidJavaClass("io.sentry.Sentry");
        using var scopes = sentry.CallStatic<AndroidJavaObject>("getCurrentScopes");
        using var options = scopes?.Call<AndroidJavaObject>("getOptions");
        return options?.Call<AndroidJavaObject>("getReplayController");
    }
}
