using Sentry.Extensibility;
using Sentry.Unity.Integrations;
using UnityEngine;

namespace Sentry.Unity.iOS;

/// <summary>
/// Access to the Sentry native support on iOS/macOS.
/// </summary>
public static class SentryNativeCocoa
{
    private static IDiagnosticLogger? Logger;

    /// <summary>
    /// Configures the native support.
    /// </summary>
    /// <param name="options">The Sentry Unity options to use.</param>
    public static void Configure(SentryUnityOptions options) =>
        Configure(options, ApplicationAdapter.Instance.Platform);

    // For testing
    internal static void Configure(SentryUnityOptions options, RuntimePlatform platform)
    {
        Logger = options.DiagnosticLogger;
        Logger?.LogInfo("Attempting to configure native support via the Cocoa SDK");

        if (!options.IsNativeSupportEnabled(platform))
        {
            Logger?.LogDebug("Native support is disabled for: '{0}'", platform);
            return;
        }

        var isExternal = platform == RuntimePlatform.IPhonePlayer &&
                         options.IosNativeInitializationType is NativeInitializationType.External;

        if (platform == RuntimePlatform.IPhonePlayer)
        {
            var initialized = false;
            var recordReplay = false;
            if (SentryCocoaBridgeProxy.IsEnabled())
            {
                Logger?.LogDebug("The native SDK is already initialized");
            }
            else if (isExternal)
            {
                Logger?.LogWarning("The native SDK is expected to be initialized by the app but it is not. " +
                                   "Make sure the app initializes Sentry before the game starts. Skipping native support.");
                return;
            }
            else
            {
                // When Unity can't capture the frames, sentry-cocoa gets no replay options and sets up no replay.
                recordReplay = options.Experimental.SessionReplay.IsEnabled &&
                               CocoaReplayLifecycle.CanUnityCapture(options, SystemInfo.supportsAsyncGPUReadback);
                if (!SentryCocoaBridgeProxy.Init(options, platform, recordReplay))
                {
                    Logger?.LogWarning("Failed to initialize the native SDK");
                    return;
                }

                initialized = true;
            }

            if (options.Experimental.SessionReplay.IsEnabled)
            {
                if (recordReplay)
                {
                    CocoaReplayLifecycle.Use(options, new CocoaReplayBridge());
                }
                else if (!initialized)
                {
                    Logger?.LogWarning(
                        "Session replay requires the iOS SDK to be initialized at runtime. " +
                        "Ignoring it with initialization type '{0}'.",
                        options.IosNativeInitializationType);
                }
            }

            options.ScopeObserver = isExternal
                ? new ExternalNativeScopeObserver("iOS", options)
                : new NativeScopeObserver("iOS", options);

            if (isExternal)
            {
                options.UseAppReleaseAndEnvironment(() => SentryCocoaBridgeProxy.GetOption("releaseName"),
                    () => SentryCocoaBridgeProxy.GetOption("dist"), () => SentryCocoaBridgeProxy.GetOption("environment"));
                NativePropagationContext.Use(options, SentryCocoaBridgeProxy.GetTraceHeader,
                    SentryCocoaBridgeProxy.GetBaggageHeader);
                NativeAppUser.Use(options, () => NativeAppUser.FromJson(SentryCocoaBridgeProxy.GetUser()));

                if (options.AutoSessionTracking)
                {
                    Logger?.LogDebug("Disabling session tracking - the app tracks sessions.");
                    options.AutoSessionTracking = false;
                }
            }
        }
        else
        {
            if (!SentryCocoaBridgeProxy.Init(options, platform))
            {
                Logger?.LogWarning("Failed to initialize the native SDK");
                return;
            }
            options.ScopeObserver = new NativeScopeObserver("macOS", options);
        }

        // With external initialization, the app's sentry-cocoa handles app hangs.
        if (isExternal || options.EnableAppHangTracking)
        {
            Logger?.LogDebug("Disabling the C# ANR watchdog - sentry-cocoa handles app hang detection.");
#pragma warning disable CS0618 // Type or member is obsolete
            options.DisableAnrIntegration();
#pragma warning restore CS0618 // Type or member is obsolete
        }

        if (!isExternal)
        {
            SentryCocoaBridgeProxy.SetSdkName(); // Since we're not building the SDK we have to overwrite the name here
        }

        options.NativeContextWriter = new NativeContextWriter();
        options.NativeConnection = SentryCocoaBridgeProxy.GetConnection;
        options.EnableScopeSync = true;
        options.CrashedLastRun = () =>
        {
            Logger?.LogDebug("Checking for 'CrashedLastRun'");

            var crashedLastRun = SentryCocoaBridgeProxy.CrashedLastRun() == 1;
            Logger?.LogDebug("Native SDK reported: 'crashedLastRun': '{0}'", crashedLastRun);

            return crashedLastRun;
        };

        // The app owns the SDK's lifetime.
        if (!isExternal)
        {
            options.NativeSupportCloseCallback += () => Close(options);
        }

        if (options.UnityInfo.IL2CPP)
        {
            var installationId = SentryCocoaBridgeProxy.GetInstallationId();
            if (!string.IsNullOrEmpty(installationId))
            {
                options.DefaultUserId = installationId;
            }
            else
            {
                Logger?.LogDebug("Failed to fetch 'Installation ID' from the native SDK.");
            }
        }

        Logger?.LogInfo("Successfully configured the native SDK");
    }

    /// <summary>
    /// Closes the native Cocoa support.
    /// </summary>
    public static void Close(SentryUnityOptions? options) =>
        Close(options, ApplicationAdapter.Instance.Platform);

    // For testing
    internal static void Close(SentryUnityOptions? options, RuntimePlatform platform)
    {
        Logger?.LogInfo("Attempting to close the Cocoa SDK");

        if (options is null)
        {
            Logger?.LogDebug("No options available. Skipping closing the Cocoa SDK");
            return;
        }

        if (!options.IsNativeSupportEnabled(platform))
        {
            Logger?.LogDebug("Cocoa Native Support is not enable. Skipping closing the Cocoa SDK");
            return;
        }

        Logger?.LogDebug("Closing the Cocoa SDK");
        SentryCocoaBridgeProxy.Close();
    }
}
