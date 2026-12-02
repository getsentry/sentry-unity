using System;
using System.ComponentModel;
using Sentry.Extensibility;
using Sentry.Unity.NativeUtils;

namespace Sentry.Unity;

/// <summary>
/// Sentry Unity initialization class.
/// </summary>
public static partial class SentrySdk
{
    private static SentryUnitySdk? UnitySdk;

    /// <summary>
    /// Initializes Sentry Unity SDK while configuring the options.
    /// </summary>
    /// <param name="sentryUnityOptionsConfigure">Callback to configure the options.</param>
    public static void Init(Action<SentryUnityOptions> sentryUnityOptionsConfigure)
    {
        var options = new SentryUnityOptions();
        sentryUnityOptionsConfigure.Invoke(options);

        Init(options);
    }

    /// <summary>
    /// Initializes Sentry Unity SDK while providing an options object.
    /// </summary>
    /// <param name="options">The options object.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Init(SentryUnityOptions options)
    {
        // The SDK is still running only while its hub is enabled: closing it on quit leaves the field set, and with
        // domain reload off in the Editor the next play session must initialize again.
        if (UnitySdk is not null && Sentry.SentrySdk.IsEnabled)
        {
            // Options built in code have no logger yet: set it up so the warning shows with Debug on.
            options.SetupUnityLogging();
            options.LogWarning("The SDK has already been initialized. Skipping initialization.");
            return;
        }

        try
        {
            // Since this mutates the options (i.e. adding scope observer) we have to invoke before initializing the SDK
            options.PlatformConfiguration?.Invoke(options);
        }
        catch (DllNotFoundException e)
        {
            options.LogError(e,
                "Sentry native-error capture configuration failed to load a native library. This usually " +
                "means the library is missing from the application bundle or the installation directory.");
        }
        catch (Exception e)
        {
            options.LogError(e, "Sentry native error capture configuration failed.");
        }

        UnitySdk = SentryUnitySdk.Init(options);
    }

    /// <summary>
    /// Closes the Sentry Unity SDK
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Close()
    {
        UnitySdk?.Close();
        UnitySdk = null;
    }

    /// <summary>
    /// Represents the crash state of the game's previous run.
    /// Used to determine if the last execution terminated normally or crashed.
    /// </summary>
    public enum CrashedLastRun
    {
        /// <summary>
        /// The LastRunState is unknown. This might be due to the SDK not being initialized, native crash support
        /// missing, or being disabled.
        /// </summary>
        Unknown,

        /// <summary>
        /// The application did not crash during the last run.
        /// </summary>
        DidNotCrash,

        /// <summary>
        /// The application crashed during the last run.
        /// </summary>
        Crashed
    }

    /// <summary>
    /// Retrieves the crash state of the previous application run.
    /// This indicates whether the application terminated normally or crashed.
    /// </summary>
    /// <returns><see cref="CrashedLastRun"/> indicating the state of the previous run.</returns>
    public static CrashedLastRun GetLastRunState()
    {
        if (UnitySdk is null)
        {
            return CrashedLastRun.Unknown;
        }

        return UnitySdk.CrashedLastRun();
    }

    /// <summary>
    /// Captures a User Feedback
    /// </summary>
    public static SentryId CaptureFeedback(string message, string? email, string? name, bool addScreenshot) =>
        UnitySdk?.CaptureFeedback(message, email, name, addScreenshot) ?? SentryId.Empty;
}
