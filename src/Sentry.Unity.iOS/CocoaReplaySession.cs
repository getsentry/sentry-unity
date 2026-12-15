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
    /// The replay session for the events captured in C#, with the integration that starts the replay and drives it
    /// with Unity added to the options. Null when replay is off, when the SDK isn't initialized here at runtime, or
    /// when Unity can't capture (<see cref="CanRecord"/>).
    /// </summary>
    /// <remarks>
    /// The replay stops in the options' close callback, added here ahead of the one that closes sentry-cocoa.
    /// </remarks>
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

        if (!canRecord)
        {
            return null;
        }

        var session = new CocoaReplaySession(replay);
        var integration = new CocoaReplayIntegration(options, replay, session, random ?? new Random().NextDouble);
        options.AddIntegration(integration);
        options.NativeSupportCloseCallback += _ => integration.Close();
        return session;
    }

    /// <summary>
    /// Whether the replay runs with Unity capturing its frames. Until then, and once it stopped, C# errors link to no
    /// replay.
    /// </summary>
    internal bool IsRecording { get; set; }

    // The replay id on the native scope, not the recording's: a replay buffered for errors only gets one once an
    // error captured it.
    public SentryId? ActiveReplayId => IsRecording ? ToReplayId(_replay.GetReplayId()) : null;

    public SentryId? CaptureReplay(SentryEvent @event) =>
        IsRecording && _replay.Capture() ? ToReplayId(_replay.GetReplayId()) : null;

    private static SentryId? ToReplayId(string? replayId)
    {
        if (replayId is null || !Guid.TryParse(replayId, out var guid) || guid == Guid.Empty)
        {
            return null;
        }

        return new SentryId(guid);
    }
}
