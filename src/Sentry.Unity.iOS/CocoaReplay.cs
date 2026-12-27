using System;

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
