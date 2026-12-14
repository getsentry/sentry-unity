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

    /// <summary>
    /// The Native backends hand crash uploads to an out-of-process handler that uploads in the background once the
    /// crashed player exits, for as long as <c>ShutdownTimeout</c> allows. When the player on
    /// <paramref name="platform"/> uses one, raise the untouched default <c>ShutdownTimeout</c> of 2 seconds to
    /// 10 seconds so the handler has time to upload, and keep a value the user chose, with a warning when it is below
    /// 10 seconds. <c>ShutdownTimeout</c> is a plain property and the options asset always sets it, so a value set to
    /// exactly 2 seconds can't be told apart from the default and is raised too.
    /// </summary>
    internal static void ApplyNativeBackendShutdownTimeout(this SentryUnityOptions options, RuntimePlatform platform)
    {
        if (!options.UsesNativeDesktopBackend(platform))
        {
            return;
        }

        var recommended = TimeSpan.FromSeconds(10);
        var defaultTimeout = TimeSpan.FromSeconds(2);
        if (options.ShutdownTimeout == defaultTimeout)
        {
            options.LogInfo(
                "Native backend: raising the default ShutdownTimeout from {0}ms to {1}ms.",
                (int)defaultTimeout.TotalMilliseconds,
                (int)recommended.TotalMilliseconds);
            options.ShutdownTimeout = recommended;
        }
        else if (options.ShutdownTimeout < recommended)
        {
            options.LogWarning(
                "Native backend: ShutdownTimeout of {0}ms is below the recommended {1}ms. Crash reports may not finish uploading in time.",
                (int)options.ShutdownTimeout.TotalMilliseconds,
                (int)recommended.TotalMilliseconds);
        }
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
