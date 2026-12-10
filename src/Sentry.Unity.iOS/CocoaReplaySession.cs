using System;
using Sentry.Extensibility;
using Sentry.Internal;

namespace Sentry.Unity.iOS;

/// <summary>
/// The replay that sentry-cocoa records, for the events captured in C#.
/// </summary>
internal sealed class CocoaReplaySession : IReplaySession
{
    private readonly ICocoaReplay _replay;

    public CocoaReplaySession(ICocoaReplay replay) => _replay = replay;

    /// <summary>
    /// Whether sentry-cocoa gets the replay options when the SDK initializes it: replay is on and Unity can capture
    /// the frames on this device. Logs why Unity can't.
    /// </summary>
    /// <remarks>
    /// Without them, sentry-cocoa sets up no replay, so it never falls back to its own capture, which costs a Unity
    /// game tens of milliseconds of main thread per frame.
    /// </remarks>
    public static bool CanRecord(SentryUnityOptions options, bool supportsAsyncGPUReadback)
    {
        if (!options.Experimental.SessionReplay.IsEnabled)
        {
            return false;
        }

        if (!supportsAsyncGPUReadback)
        {
            options.DiagnosticLogger?.LogError(
                "Session replay needs async GPU readback, which this device's graphics API doesn't support. " +
                "Session replay is off.");
            return false;
        }

        return true;
    }

    /// <summary>
    /// The replay session for the events captured in C#, with Unity capturing the frames and the replay paused and
    /// resumed with Unity, once sentry-cocoa is set up. Null when replay is off, when the SDK isn't initialized here at
    /// runtime, when Unity can't capture (<see cref="CanRecord"/>), or when Unity's capture doesn't install.
    /// </summary>
    public static CocoaReplaySession? Setup(SentryUnityOptions options, bool initializedAtRuntime, bool canRecord,
        ICocoaReplay replay, Func<double>? random = null)
    {
        if (!options.Experimental.SessionReplay.IsEnabled)
        {
            return null;
        }

        if (!initializedAtRuntime)
        {
            options.DiagnosticLogger?.LogWarning(
                "Session replay requires the iOS SDK to be initialized at runtime. " +
                "Ignoring it with initialization type '{0}'.",
                options.IosNativeInitializationType);
            return null;
        }

        return canRecord ? CocoaReplayLifecycle.Use(options, replay, random) : null;
    }

    // The replay id on the native scope, not the recording's: a replay buffered for errors only gets one once an
    // error captured it.
    public SentryId? ActiveReplayId => ToReplayId(_replay.GetReplayId());

    public SentryId? CaptureReplay(SentryEvent @event) => _replay.Capture() ? ToReplayId(_replay.GetReplayId()) : null;

    private static SentryId? ToReplayId(string? replayId)
    {
        if (replayId is null || !Guid.TryParse(replayId, out var guid) || guid == Guid.Empty)
        {
            return null;
        }

        return new SentryId(guid);
    }
}
