namespace Sentry.Unity;

/// <summary>
/// Selects the native backend used on macOS.
/// </summary>
public enum MacosBackend
{
    /// <summary>
    /// Picks the backend from the scripting backend (default): <see cref="Cocoa"/> under IL2CPP and
    /// <see cref="Native"/> under Mono.
    /// </summary>
    Auto,
    /// <summary>
    /// Use the Sentry Cocoa SDK. Requires IL2CPP.
    /// </summary>
    Cocoa,
    /// <summary>
    /// Use the sentry-native SDK. Runs out-of-process and uploads crashes immediately. Supports both IL2CPP and Mono.
    /// </summary>
    Native,
}

internal static class MacosBackendExtensions
{
    /// <summary>
    /// The backend a macOS player uses: <see cref="MacosBackend.Auto"/> becomes <see cref="MacosBackend.Cocoa"/> under
    /// IL2CPP and <see cref="MacosBackend.Native"/> under Mono.
    /// </summary>
    internal static MacosBackend Resolve(this MacosBackend backend, bool il2cpp) => backend switch
    {
        MacosBackend.Auto => il2cpp ? MacosBackend.Cocoa : MacosBackend.Native,
        _ => backend,
    };
}
