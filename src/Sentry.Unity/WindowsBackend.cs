namespace Sentry.Unity;

/// <summary>
/// Selects the native backend used on Windows.
/// </summary>
public enum WindowsBackend
{
    /// <summary>
    /// Use the sentry-native SDK's out-of-process crash daemon (<c>sentry-crash.exe</c>) (default).
    /// Uploads crashes immediately.
    /// </summary>
    Native,
    /// <summary>
    /// Use the Crashpad backend. Ships <c>crashpad_handler.exe</c> as the out-of-process handler.
    /// </summary>
    Crashpad,
}
