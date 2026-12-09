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
        options.SetupUnityLogging();

        // The latest initialization wins: the running SDK closes first, so the native SDK it started is closed
        // before the platform configuration below decides whether to start it again.
        if (UnitySdk is not null)
        {
            if (!UnitySdk.IsClosed)
            {
                options.LogInfo("The SDK is already initialized. Closing it to initialize again with the new options.");
            }

            UnitySdk.Close(restarting: true);
            UnitySdk = null;
        }

        // Disabled options leave the native SDK closed too: it would otherwise run with no Unity SDK to close it.
        if (!options.ShouldInitializeSdk())
        {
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

        WarnIfSendDefaultPiiSet(options);

        UnitySdk = SentryUnitySdk.Init(options);
    }

    // Shown whether or not debug logging is on: setting SendDefaultPii now does nothing.
    internal static void WarnIfSendDefaultPiiSet(SentryUnityOptions options)
    {
#pragma warning disable CS0618 // Read only to point to its replacement
        if (options.SendDefaultPii)
#pragma warning restore CS0618
        {
            UnityEngine.Debug.LogWarning("Sentry: SendDefaultPii has no effect in the Unity SDK. To collect user info, call " +
                                         "options.ConfigureDataCollection(dataCollection => dataCollection.UserInfo = true).");
        }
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
    /// Captures feedback from the user.
    /// </summary>
    /// <param name="message">The feedback message.</param>
    /// <param name="contactEmail">The contact email of the user submitting the feedback.</param>
    /// <param name="name">The name of the user submitting the feedback.</param>
    /// <param name="replayId">The ID of the replay associated with the feedback.</param>
    /// <param name="url">The URL of the page or screen the feedback relates to.</param>
    /// <param name="associatedEventId">The ID of the event the feedback is associated with.</param>
    /// <param name="scope">The scope to apply to the feedback.</param>
    /// <param name="hint">An optional hint providing high-level context for the source of the event.</param>
    /// <param name="addScreenshot">
    /// Whether to attach a screenshot of the screen to the feedback, next to the hint's attachments. The screenshot is
    /// taken when this is called: call it after <c>yield return new WaitForEndOfFrame()</c> so it shows the whole frame,
    /// and hide your feedback form before then to keep it out of the screenshot.
    /// </param>
    /// <returns>The Id of the captured feedback. Returns <see cref="SentryId.Empty"/> when capture failed.</returns>
    public static SentryId CaptureFeedback(string message, string? contactEmail = null, string? name = null,
        string? replayId = null, string? url = null, SentryId? associatedEventId = null, Scope? scope = null,
        SentryHint? hint = null, bool addScreenshot = false)
    {
        // Feedback without a message gets dropped, so it needs no screenshot
        if (addScreenshot && !string.IsNullOrEmpty(message) && UnitySdk is not null)
        {
            hint = UnitySdk.AddFeedbackScreenshot(hint);
        }

        return Sentry.SentrySdk.CaptureFeedback(
            new SentryFeedback(message, contactEmail, name, replayId, url, associatedEventId), scope, hint);
    }
}
