using Sentry.Extensibility;
using Sentry.Unity.Integrations;
using UnityEngine;

namespace Sentry.Unity.iOS;

/// <summary>
/// Access to the Sentry native support on iOS/macOS.
/// </summary>
internal static class SentryNativeCocoa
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
        var startedByUnity = false;
        NativeScopeObserver scopeObserver;

        if (platform == RuntimePlatform.IPhonePlayer)
        {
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
            else if (!SentryCocoaBridgeProxy.Init(options, platform))
            {
                Logger?.LogWarning("Failed to initialize the native SDK");
                return;
            }
            else
            {
                startedByUnity = true;
            }

            scopeObserver = isExternal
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
            startedByUnity = true;
            scopeObserver = new NativeScopeObserver("macOS", options);
        }

        options.ScopeObserver = scopeObserver;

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

        options.NativeSupportCloseCallback += restarting =>
        {
            if (restarting && !startedByUnity)
            {
                // An SDK the build or the app started keeps running, and the next Init attaches to it again. Only the
                // app's breadcrumbs stay.
                scopeObserver.Reset(clearBreadcrumbs: !isExternal);
            }
            else if (!isExternal)
            {
                // The app owns the SDK's lifetime.
                Close(options);
            }
        };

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
