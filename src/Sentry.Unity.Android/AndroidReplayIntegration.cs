using System;
using Sentry.Extensibility;
using Sentry.Integrations;

namespace Sentry.Unity.Android;

/// <summary>
/// Pauses and resumes the replay that the Android SDK records with the Unity application's lifecycle.
/// </summary>
/// <remarks>
/// The native SDK doesn't watch the app go to the background: Unity tells it, so the replay pauses there and no
/// segment covers the time away. Like the native SDK, a background longer than the session interval ends the replay at
/// the pause and starts a new one.
/// </remarks>
internal sealed class AndroidReplayIntegration : ISdkIntegration, IDisposable
{
    private readonly SentryUnityOptions _options;
    private readonly IAndroidReplayController _controller;
    private SentryMonoBehaviour? _monoBehaviour;
    private DateTime? _pausedAt;

    public AndroidReplayIntegration(SentryUnityOptions options, IAndroidReplayController controller)
    {
        _options = options;
        _controller = controller;
    }

    public void Register(IHub hub, SentryOptions options)
    {
        options.DiagnosticLogger?.LogDebug(
            "Pausing and resuming session replay with the Unity application's lifecycle.");

        _monoBehaviour = SentryMonoBehaviour.Instance;
        _monoBehaviour.ApplicationPausing += Pause;
        _monoBehaviour.ApplicationResuming += Resume;
    }

    public void Dispose()
    {
        // The subscribed instance, not Instance, which would create a new one on quit
        if (_monoBehaviour is not null)
        {
            _monoBehaviour.ApplicationPausing -= Pause;
            _monoBehaviour.ApplicationResuming -= Resume;
        }

        _monoBehaviour = null;
    }

    private void Pause()
    {
        _pausedAt = DateTime.UtcNow;
        _controller.PauseReplay();
    }

    private void Resume()
    {
        var startNewSession = _pausedAt is { } pausedAt
            && DateTime.UtcNow - pausedAt >= _options.AutoSessionTrackingInterval;
        _pausedAt = null;
        _controller.ResumeReplay(startNewSession);
    }
}
