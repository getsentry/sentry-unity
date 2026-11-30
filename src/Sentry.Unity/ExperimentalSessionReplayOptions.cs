namespace Sentry.Unity;

/// <summary>
/// Session replay on Android and iOS: Unity captures the game's frames, and the native SDK (sentry-java on Android,
/// sentry-cocoa on iOS) encodes and sends the replay. Off unless one of the sample rates is above 0.
/// Experimental: set these from code, in the options configuration used both at build time and at runtime. On
/// Android, the build adds the replay library to the project only when replay is enabled there. Replay needs the
/// native SDK initialized at runtime (<see cref="NativeInitializationType.Runtime"/>). On iOS, a device whose
/// graphics API doesn't support async GPU readback records no replay.
/// </summary>
public class ExperimentalSessionReplayOptions
{
    /// <summary>
    /// The share of sessions that are recorded in full, from 0 to 1. Defaults to 0.
    /// </summary>
    public double SessionSampleRate { get; set; }

    /// <summary>
    /// The share of errors that send the replay of the moments before them, from 0 to 1. Defaults to 0.
    /// </summary>
    public double OnErrorSampleRate { get; set; }

    /// <summary>
    /// The replay's video quality. Defaults to <see cref="SessionReplayQuality.Medium"/>.
    /// </summary>
    public SessionReplayQuality Quality { get; set; } = SessionReplayQuality.Medium;

    internal bool IsEnabled => SessionSampleRate > 0 || OnErrorSampleRate > 0;
}

/// <summary>
/// The video quality of a session replay. Higher quality sends larger replays.
/// </summary>
public enum SessionReplayQuality
{
    /// <summary>
    /// Scaled down video at a low bit rate.
    /// </summary>
    Low,

    /// <summary>
    /// Full size video at a medium bit rate.
    /// </summary>
    Medium,

    /// <summary>
    /// Full size video at a high bit rate.
    /// </summary>
    High,
}
