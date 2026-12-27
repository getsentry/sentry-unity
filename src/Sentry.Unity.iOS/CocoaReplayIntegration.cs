using System;
using Sentry.Extensibility;
using Sentry.Integrations;

namespace Sentry.Unity.iOS;

/// <summary>
/// Installs Unity's frame capture in sentry-cocoa, samples and starts its session replay, and pauses and resumes the
/// replay with the Unity application's lifecycle.
/// </summary>
/// <remarks>
/// Unity captures the replay's frames, and sentry-cocoa encodes and sends them. When Unity can't capture, no replay
/// starts: sentry-cocoa's own capture costs a Unity game tens of milliseconds of main thread per frame.
/// The game's sentry-cocoa doesn't track sessions, so its replay doesn't start by itself: the replay is sampled here
/// when the SDK starts, and again after a background longer than the session interval, which starts a new session.
/// The SDK's close callback calls <see cref="Close"/>, which stops the replay and Unity's capture before sentry-cocoa
/// closes: the SDK disposes its integrations only after the native SDK closed.
/// </remarks>
internal sealed class CocoaReplayIntegration : ISdkIntegration, IDisposable
{
    private const string ReplayOff = "Failed to install Unity's frame capture in the iOS SDK. Session replay is off.";

    private readonly SentryUnityOptions _options;
    private readonly ICocoaReplay _replay;
    private readonly CocoaReplaySession _session;
    private readonly Func<double> _random;
    private SentryMonoBehaviour? _monoBehaviour;
    private UnityReplayRecorder? _recorder;
    private bool _replayStarted;
    private DateTime? _pausedAt;

    public CocoaReplayIntegration(SentryUnityOptions options, ICocoaReplay replay, CocoaReplaySession session,
        Func<double> random)
    {
        _options = options;
        _replay = replay;
        _session = session;
        _random = random;
    }

    public void Register(IHub hub, SentryOptions options)
    {
        // The SDK registers integrations without catching: a failure here leaves replay off, not the SDK.
        try
        {
            if (!_replay.InstallFrameProvider())
            {
                _options.DiagnosticLogger?.LogError(ReplayOff);
                return;
            }

            _options.DiagnosticLogger?.LogDebug("Session replay records the frames Unity captures.");
            _monoBehaviour = SentryMonoBehaviour.Instance;
            _recorder = new UnityReplayRecorder(_replay, _options.DiagnosticLogger);
            _recorder.Start(_monoBehaviour);
            _monoBehaviour.ApplicationPausing += OnPausing;
            _monoBehaviour.ApplicationResuming += OnResuming;
            _replayStarted = true;
            StartReplay();
            _session.IsRecording = true;
        }
        catch (Exception e)
        {
            _options.DiagnosticLogger?.LogError(e, ReplayOff);
            StopReplay();
            Dispose();
        }
    }

    /// <summary>
    /// Stops the replay and Unity's capture, while sentry-cocoa still runs. The next initialization sets the replay up
    /// again with its own options.
    /// </summary>
    public void Close()
    {
        StopReplay();
        // The same options can initialize the SDK again, with replay off: errors then link to no replay.
        if (ReferenceEquals(_options.ReplaySession, _session))
        {
            _options.ReplaySession = null;
        }
    }

    public void Dispose()
    {
        // The hooked instance, not Instance, which would create a new one on quit
        if (_monoBehaviour is not null)
        {
            _monoBehaviour.ApplicationPausing -= OnPausing;
            _monoBehaviour.ApplicationResuming -= OnResuming;
        }

        _monoBehaviour = null;
    }

    private void StopReplay()
    {
        _session.IsRecording = false;
        if (_recorder is not null)
        {
            try
            {
                _recorder.Stop();
            }
            catch (Exception e)
            {
                _options.DiagnosticLogger?.LogError(e, "Failed to stop Unity's frame capture.");
            }

            _recorder = null;
        }

        if (_replayStarted)
        {
            _replayStarted = false;
            try
            {
                _replay.Stop();
            }
            catch (Exception e)
            {
                _options.DiagnosticLogger?.LogError(e, "Failed to stop the session replay.");
            }
        }
    }

    private void StartReplay()
    {
        var replayOptions = _options.Experimental.SessionReplay;
        if (_random() < replayOptions.SessionSampleRate)
        {
            _options.DiagnosticLogger?.LogDebug("Recording the session replay.");
            _replay.Start();
        }
        else if (replayOptions.OnErrorSampleRate > 0)
        {
            _options.DiagnosticLogger?.LogDebug("Buffering the session replay for errors.");
            _replay.StartBuffering();
        }
        else
        {
            _options.DiagnosticLogger?.LogDebug("The session replay is not sampled.");
        }
    }

    private void OnPausing()
    {
        if (_recorder is null)
        {
            return;
        }

        _pausedAt = DateTime.UtcNow;
        _recorder.Pause();
        _replay.Pause();
    }

    private void OnResuming()
    {
        if (_recorder is null)
        {
            return;
        }

        var newSession = _pausedAt is { } pausedAt
            && DateTime.UtcNow - pausedAt >= _options.AutoSessionTrackingInterval;
        _pausedAt = null;
        _recorder.Resume();
        if (!newSession)
        {
            _replay.Resume();
            return;
        }

        // Like a new session, a long background ends the replay at the pause and samples a new one.
        _options.DiagnosticLogger?.LogDebug("Ending the session replay after a long background.");
        _replay.Stop();
        StartReplay();
    }
}
