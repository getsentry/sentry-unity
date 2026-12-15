using System;
using Sentry.Extensibility;

namespace Sentry.Unity.iOS;

/// <summary>
/// The session replay sentry-cocoa records.
/// </summary>
internal interface ICocoaReplay
{
    void Start();
    void StartBuffering();
    void Pause();
    void Resume();
    void Stop();

    /// <summary>
    /// Captures the replay for an error. Returns whether the error belongs to a replay.
    /// </summary>
    bool Capture();

    /// <summary>
    /// The replay id on the native scope, or null when no replay is sent.
    /// </summary>
    string? GetReplayId();

    /// <summary>
    /// Installs Unity's frame provider in sentry-cocoa, which takes every replay frame from Unity until the SDK closes.
    /// Returns whether sentry-cocoa took it: when it didn't, replay stays off.
    /// </summary>
    bool InstallFrameProvider();

    /// <summary>
    /// Takes the frame request sentry-cocoa made, with the frame's size in points. Returns the request's id, or 0 when
    /// there's none.
    /// </summary>
    int TakeFrameRequest(out int width, out int height);

    /// <summary>
    /// Completes a request with a frame of top-down RGBA pixels. A request that was cancelled in the meantime isn't
    /// completed again.
    /// </summary>
    void DeliverFrame(int request, IntPtr rgba, int width, int height);

    /// <summary>
    /// Completes a pending request with the last frame.
    /// </summary>
    void CancelFrameRequest();
}

internal sealed class CocoaReplayBridge : ICocoaReplay
{
    public void Start() => SentryCocoaBridgeProxy.ReplayStart();
    public void StartBuffering() => SentryCocoaBridgeProxy.ReplayStartBuffering();
    public void Pause() => SentryCocoaBridgeProxy.ReplayPause();
    public void Resume() => SentryCocoaBridgeProxy.ReplayResume();
    public void Stop() => SentryCocoaBridgeProxy.ReplayStop();
    public bool Capture() => SentryCocoaBridgeProxy.ReplayCapture() == 1;
    public string? GetReplayId() => SentryCocoaBridgeProxy.GetReplayId();
    public bool InstallFrameProvider() => SentryCocoaBridgeProxy.ReplayInstallFrameProvider() == 1;

    public int TakeFrameRequest(out int width, out int height) =>
        SentryCocoaBridgeProxy.ReplayTakeFrameRequest(out width, out height);

    public void DeliverFrame(int request, IntPtr rgba, int width, int height) =>
        SentryCocoaBridgeProxy.ReplayDeliverFrame(request, rgba, width, height);

    public void CancelFrameRequest() => SentryCocoaBridgeProxy.ReplayCancelFrameRequest();
}

/// <summary>
/// Samples, starts and stops sentry-cocoa's session replay with the Unity application's lifecycle.
/// </summary>
/// <remarks>
/// Unity captures the replay's frames, and sentry-cocoa encodes and sends them. When Unity can't capture, no replay
/// starts: sentry-cocoa's own capture costs a Unity game tens of milliseconds of main thread per frame.
/// The game's sentry-cocoa doesn't track sessions, so its replay doesn't start by itself: the replay is sampled here
/// when the SDK starts, and again after a background longer than the session interval, which starts a new session.
/// </remarks>
internal sealed class CocoaReplayLifecycle
{
    private readonly SentryUnityOptions _options;
    private readonly ICocoaReplay _replay;
    private readonly Func<double> _random;
    private readonly SentryMonoBehaviour _monoBehaviour;
    private readonly UnityReplayRecorder _recorder;
    private readonly CocoaReplaySession _session;
    private DateTime? _pausedAt;

    private CocoaReplayLifecycle(SentryUnityOptions options, ICocoaReplay replay, Func<double> random,
        SentryMonoBehaviour monoBehaviour, UnityReplayRecorder recorder)
    {
        _options = options;
        _replay = replay;
        _random = random;
        _monoBehaviour = monoBehaviour;
        _recorder = recorder;
        _session = new CocoaReplaySession(replay);
    }

    /// <summary>
    /// Installs Unity's frame capture, starts the replay and drives it with the Unity application's lifecycle. Returns
    /// the replay session for the events captured in C#, or null when the capture doesn't install.
    /// </summary>
    /// <remarks>
    /// Closing the SDK, also to initialize it again, stops the replay and Unity's capture, and unhooks them from the
    /// application's lifecycle: the next initialization sets the replay up again with its own options.
    /// </remarks>
    public static CocoaReplaySession? Use(SentryUnityOptions options, ICocoaReplay replay,
        Func<double>? random = null)
    {
        if (!InstallFrameProvider(options, replay))
        {
            return null;
        }

        var recorder = new UnityReplayRecorder(replay, options.DiagnosticLogger);
        var randomGenerator = new Random();
        var lifecycle = new CocoaReplayLifecycle(options, replay, random ?? randomGenerator.NextDouble,
            SentryMonoBehaviour.Instance, recorder);
        recorder.Start(lifecycle._monoBehaviour);
        lifecycle.Start();

        lifecycle._monoBehaviour.ApplicationPausing += lifecycle.OnPausing;
        lifecycle._monoBehaviour.ApplicationResuming += lifecycle.OnResuming;
        options.NativeSupportCloseCallback += _ => lifecycle.Close();
        return lifecycle._session;
    }

    private static bool InstallFrameProvider(SentryUnityOptions options, ICocoaReplay replay)
    {
        const string replayOff = "Failed to install Unity's frame capture in the iOS SDK. Session replay is off.";
        try
        {
            if (replay.InstallFrameProvider())
            {
                options.DiagnosticLogger?.LogDebug("Session replay records the frames Unity captures.");
                return true;
            }

            options.DiagnosticLogger?.LogError(replayOff);
        }
        catch (Exception e)
        {
            options.DiagnosticLogger?.LogError(e, replayOff);
        }

        return false;
    }

    private void Start()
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
        _pausedAt = DateTime.UtcNow;
        _recorder.Pause();
        _replay.Pause();
    }

    private void OnResuming()
    {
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
        Start();
    }

    private void Close()
    {
        _monoBehaviour.ApplicationPausing -= OnPausing;
        _monoBehaviour.ApplicationResuming -= OnResuming;
        _recorder.Stop();
        _replay.Stop();
        // The same options can initialize the SDK again, with replay off: errors then link to no replay.
        if (ReferenceEquals(_options.ReplaySession, _session))
        {
            _options.ReplaySession = null;
        }
    }
}
