namespace Sentry.Unity;

/// <summary>
/// Selects the native backend used on Linux.
/// </summary>
public enum LinuxBackend
{
    /// <summary>
    /// Use the sentry-native SDK's out-of-process crash daemon (<c>sentry-crash</c>) (default).
    /// Uploads crashes immediately.
    /// </summary>
    Native,
    /// <summary>
    /// Use the Breakpad backend. In-process crash handler; crashes are uploaded on the next launch.
    /// </summary>
    Breakpad,
}
