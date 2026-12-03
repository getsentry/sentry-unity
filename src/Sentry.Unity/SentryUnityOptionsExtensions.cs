using System;
using Sentry.Extensibility;
using Sentry.Unity.Integrations;
using UnityEngine;

namespace Sentry.Unity;

public static class SentryUnityOptionsExtensions
{
    public static bool ShouldInitializeSdk(this SentryUnityOptions? options) => ShouldInitializeSdk(options, null);

    internal static bool ShouldInitializeSdk(this SentryUnityOptions? options, IApplication? application = null)
    {
        if (options is null)
        {
            return false;
        }

        if (!IsValid(options))
        {
            return false;
        }

        application ??= ApplicationAdapter.Instance;
        if (!options!.CaptureInEditor && application.IsEditor)
        {
            options.LogInfo("Disabled while in the Editor.");
            return false;
        }

        return true;
    }

    internal static bool IsValid(this SentryUnityOptions options)
    {
        if (!options.Enabled)
        {
            options.LogDebug("Sentry SDK has been disabled." +
                            "\nYou can disable this log by raising the debug verbosity level above 'Debug'.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(options.Dsn))
        {
            options.LogWarning("No Sentry DSN configured. Sentry will be disabled.");
            return false;
        }

        return true;
    }

    /// <summary>
    /// <c>RuntimePlatform.Switch2</c> was only added in Unity 6000.3.
    /// </summary>
    internal static bool IsSwitch2(this RuntimePlatform platform) =>
        string.Equals(platform.ToString(), "Switch2", StringComparison.Ordinal);

    internal static bool IsNativeSupportEnabled(this SentryUnityOptions options, RuntimePlatform? platform = null)
    {
        platform ??= ApplicationAdapter.Instance.Platform;
        return platform switch
        {
            RuntimePlatform.Android => options.AndroidNativeSupportEnabled,
            RuntimePlatform.IPhonePlayer => options.IosNativeSupportEnabled,
            RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsServer => options.WindowsNativeSupportEnabled,
            RuntimePlatform.OSXPlayer or RuntimePlatform.OSXServer => options.MacosNativeSupportEnabled,
            RuntimePlatform.LinuxPlayer or RuntimePlatform.LinuxServer => options.LinuxNativeSupportEnabled,
            RuntimePlatform.GameCoreXboxSeries or RuntimePlatform.GameCoreXboxOne => options.XboxNativeSupportEnabled,
            RuntimePlatform.PS5 => options.PlayStationNativeSupportEnabled,
            RuntimePlatform.Switch => options.SwitchNativeSupportEnabled,
            // Switch 2 reuses the Switch native support.
            _ when platform.Value.IsSwitch2() => options.SwitchNativeSupportEnabled,
            _ => false
        };
    }

    /// <summary>
    /// Whether the player on <paramref name="platform"/> reports crashes through the out-of-process sentry-native
    /// backend: native support is on there and its backend is, or on macOS resolves to, Native.
    /// </summary>
    internal static bool UsesNativeDesktopBackend(this SentryUnityOptions options, RuntimePlatform platform)
    {
        if (!options.IsNativeSupportEnabled(platform))
        {
            return false;
        }

        return platform switch
        {
            RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsServer => options.WindowsBackend == WindowsBackend.Native,
            RuntimePlatform.LinuxPlayer or RuntimePlatform.LinuxServer => options.LinuxBackend == LinuxBackend.Native,
            RuntimePlatform.OSXPlayer or RuntimePlatform.OSXServer =>
                options.MacosBackend.Resolve(options.UnityInfo.IL2CPP) == MacosBackend.Native,
            _ => false
        };
    }

    internal static void SetupUnityLogging(this SentryUnityOptions options)
    {
        if (options.Debug)
        {
            if (options.DiagnosticLogger is null)
            {
                options.DiagnosticLogger = new UnityLogger(options);
                options.DiagnosticLogger.LogDebug("Logging enabled with 'UnityLogger' min level: {0}", options.DiagnosticLevel);
            }
        }
        else
        {
            options.DiagnosticLogger = null;
        }
    }

    /// <summary>
    /// Disables the capture of logs, warnings, errors, breadcrumbs, and structured logs through
    /// <see cref="UnityApplicationLoggingIntegration"/>.
    /// </summary>
    /// <param name="options">The SentryUnityOptions to remove the integration from.</param>
    public static void DisableUnityLoggingIntegration(this SentryUnityOptions options) =>
        options.RemoveIntegration<UnityApplicationLoggingIntegration>();

    /// <summary>
    /// Disables the capture of unhandled exceptions. This removes both <see cref="UnityLogHandlerIntegration"/>
    /// (non-WebGL platforms) and <see cref="UnityWebGLExceptionHandler"/> (WebGL platform).
    /// </summary>
    /// <param name="options">The SentryUnityOptions to remove the integration from.</param>
    public static void DisableUnhandledExceptionCapture(this SentryUnityOptions options)
    {
        options.RemoveIntegration<UnityLogHandlerIntegration>();
        options.RemoveIntegration<UnityWebGLExceptionHandler>();
    }

    /// <summary>
    /// Disables the automatic filtering of Bad Gateway exception of type Exception.
    /// </summary>
    public static void DisableBadGatewayExceptionFilter(this SentryUnityOptions options) =>
        options.RemoveExceptionFilter<UnityBadGatewayExceptionFilter>();

    /// <summary>
    /// Disables the automatic filtering of System.Net.WebException.
    /// </summary>
    public static void DisableWebExceptionFilter(this SentryUnityOptions options) =>
        options.RemoveExceptionFilter<UnityWebExceptionFilter>();

    /// <summary>
    /// Disables the automatic filtering of System.Net.Sockets.SocketException with error code 10049.
    /// </summary>
    public static void DisableSocketExceptionFilter(this SentryUnityOptions options) =>
        options.RemoveExceptionFilter<UnitySocketExceptionFilter>();
}
