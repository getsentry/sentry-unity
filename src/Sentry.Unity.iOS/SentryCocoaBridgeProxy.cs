using System;
using System.Runtime.InteropServices;
using Sentry.Extensibility;
using UnityEngine;

namespace Sentry.Unity.iOS;

/// <summary>
/// P/Invoke to SentryNativeBridge.m which communicates with the `sentry-cocoa` SDK.
/// </summary>
/// <remarks>
/// Functions are declared in `SentryNativeBridge.m`
/// </remarks>
/// <see href="https://github.com/getsentry/sentry-cocoa"/>
internal static class SentryCocoaBridgeProxy
{
    private static IDiagnosticLogger? Logger;
    public static bool IsEnabled() => SentryNativeBridgeIsEnabled() == 1;

    // Session replay's options are set only when sessionReplay is true, on iOS.
    public static bool Init(SentryUnityOptions options, RuntimePlatform platform, bool sessionReplay = false)
    {
        if (LoadLibrary() != 1)
        {
            return false;
        }

        Logger = options.DiagnosticLogger;

        var cOptions = OptionsNew();

        // Note: DSN is not null because options.IsValid() must have returned true for this to be called.
        OptionsSetString(cOptions, "dsn", options.Dsn!);

        if (options.Release is not null)
        {
            Logger?.LogDebug("Setting Release: {0}", options.Release);
            OptionsSetString(cOptions, "release", options.Release);
        }

        if (options.Environment is not null)
        {
            Logger?.LogDebug("Setting Environment: {0}", options.Environment);
            OptionsSetString(cOptions, "environment", options.Environment);
        }

        Logger?.LogDebug("Setting Debug: {0}", options.Debug);
        OptionsSetInt(cOptions, "debug", options.Debug ? 1 : 0);

        var diagnosticLevel = options.DiagnosticLevel.ToString().ToLowerInvariant();
        Logger?.LogDebug("Setting DiagnosticLevel: {0}", diagnosticLevel);
        OptionsSetString(cOptions, "diagnosticLevel", diagnosticLevel);

        if (options.SampleRate.HasValue)
        {
            Logger?.LogDebug("Setting SampleRate: {0}", options.SampleRate.Value);
            OptionsSetDouble(cOptions, "sampleRate", options.SampleRate.Value);
        }

        Logger?.LogDebug("Setting SendDefaultPii: {0}", options.CollectsUserInfo);
        OptionsSetInt(cOptions, "sendDefaultPii", options.CollectsUserInfo ? 1 : 0);

        var attachScreenshot = ShouldAttachScreenshot(options, platform);
        if (options.AttachScreenshot && platform == RuntimePlatform.IPhonePlayer && !attachScreenshot)
        {
            Logger?.LogDebug("Not attaching screenshots to native crashes: a screenshot callback is set, and it can't run during a crash.");
        }
        Logger?.LogDebug("Setting AttachScreenshot: {0}", attachScreenshot);
        OptionsSetInt(cOptions, "attachScreenshot", attachScreenshot ? 1 : 0);

        Logger?.LogDebug("Setting MaxBreadcrumbs: {0}", options.MaxBreadcrumbs);
        OptionsSetInt(cOptions, "maxBreadcrumbs", options.MaxBreadcrumbs);

        Logger?.LogDebug("Setting MaxCacheItems: {0}", options.MaxCacheItems);
        OptionsSetInt(cOptions, "maxCacheItems", options.MaxCacheItems);

        // See https://github.com/getsentry/sentry-unity/issues/1658
        OptionsSetInt(cOptions, "enableNetworkBreadcrumbs", 0);

        Logger?.LogDebug("Setting EnableAppHangTracking: {0}", options.EnableAppHangTracking);
        OptionsSetInt(cOptions, "enableAppHangTracking", options.EnableAppHangTracking ? 1 : 0);

        Logger?.LogDebug("Setting AppHangTimeoutInterval: {0}s", options.AppHangTimeout.TotalSeconds);
        OptionsSetDouble(cOptions, "appHangTimeoutInterval", options.AppHangTimeout.TotalSeconds);

        Logger?.LogDebug("Setting EnableWatchdogTerminationTracking: {0}", options.IosWatchdogTerminationIntegrationEnabled);
        OptionsSetInt(cOptions, "enableWatchdogTerminationTracking", options.IosWatchdogTerminationIntegrationEnabled ? 1 : 0);

        Logger?.LogDebug("Setting CaptureFailedRequests: {0}", options.CaptureFailedRequests);
        OptionsSetInt(cOptions, "enableCaptureFailedRequests", options.CaptureFailedRequests ? 1 : 0);

        // Logs are always on, so logs that native code sends go out. This starts no automatic log capture.
        OptionsSetInt(cOptions, "enableLogs", 1);

        var replay = options.Experimental.SessionReplay;
        if (sessionReplay && platform == RuntimePlatform.IPhonePlayer && replay.IsEnabled)
        {
            Logger?.LogDebug("Setting SessionReplay: session sample rate {0}, on-error sample rate {1}, quality {2}",
                replay.SessionSampleRate, replay.OnErrorSampleRate, replay.Quality);
            OptionsSetReplay(cOptions, replay.SessionSampleRate, replay.OnErrorSampleRate, (int)replay.Quality);
        }

        foreach (var range in options.FailedRequestStatusCodes)
        {
            Logger?.LogDebug("Adding FailedRequestStatusCodeRange: {0}-{1}", range.Start, range.End);
            OptionsAddFailedRequestStatusCodeRange(cOptions, range.Start, range.End);
        }

        var result = StartWithOptions(cOptions);
        return result is 1;
    }

    // sentry-cocoa takes screenshots through UIKit, which macOS doesn't have.
    internal static bool ShouldAttachScreenshot(SentryUnityOptions options, RuntimePlatform platform) =>
        platform == RuntimePlatform.IPhonePlayer && options.AttachNativeCrashScreenshot;

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeLoadLibrary")]
    private static extern int LoadLibrary();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeIsEnabled")]
    private static extern int SentryNativeBridgeIsEnabled();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeOptionsNew")]
    private static extern IntPtr OptionsNew();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeOptionsSetString")]
    private static extern void OptionsSetString(IntPtr options, string name, string value);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeOptionsSetInt")]
    private static extern void OptionsSetInt(IntPtr options, string name, int value);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeOptionsSetDouble")]
    private static extern void OptionsSetDouble(IntPtr options, string name, double value);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeOptionsSetReplay")]
    private static extern void OptionsSetReplay(
        IntPtr options, double sessionSampleRate, double errorSampleRate, int quality);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeOptionsAddFailedRequestStatusCodeRange")]
    private static extern void OptionsAddFailedRequestStatusCodeRange(IntPtr options, int min, int max);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeStartWithOptions")]
    private static extern int StartWithOptions(IntPtr options);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeSetSdkName")]
    public static extern int SetSdkName();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeCrashedLastRun")]
    public static extern int CrashedLastRun();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeClose")]
    public static extern void Close();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeAddBreadcrumb")]
    public static extern void AddBreadcrumb(string timestamp, string? message, string? type, string? category, int level,
        string[]? dataKeys, string[]? dataValues, int dataCount);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeSetExtra")]
    public static extern void SetExtra(string key, string? value);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeSetTag")]
    public static extern void SetTag(string key, string value);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeUnsetTag")]
    public static extern void UnsetTag(string key);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeSetUser")]
    public static extern void SetUser(string? email, string? userId, string? ipAddress, string? username);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeUnsetUser")]
    public static extern void UnsetUser();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeGetInstallationId")]
    public static extern string GetInstallationId();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeGetConnection")]
    private static extern void GetConnection(out string? type, out string? effectiveType);

    public static (string? Type, string? EffectiveType) GetConnection()
    {
        GetConnection(out var type, out var effectiveType);
        return (type, effectiveType);
    }

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeGetOption")]
    public static extern string? GetOption(string name);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeGetTraceHeader")]
    public static extern string? GetTraceHeader();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeGetBaggageHeader")]
    public static extern string? GetBaggageHeader();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeGetUser")]
    public static extern string? GetUser();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeSetTrace")]
    public static extern void SetTrace(string traceId, string spanId);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeSetEnvironment")]
    public static extern void SetEnvironment(string? environment);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeReplayStart")]
    public static extern void ReplayStart();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeReplayStartBuffering")]
    public static extern void ReplayStartBuffering();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeReplayPause")]
    public static extern void ReplayPause();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeReplayResume")]
    public static extern void ReplayResume();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeReplayStop")]
    public static extern void ReplayStop();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeReplayCapture")]
    public static extern int ReplayCapture();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeGetReplayId")]
    public static extern string? GetReplayId();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeReplayInstallFrameProvider")]
    public static extern int ReplayInstallFrameProvider();

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeReplayTakeFrameRequest")]
    public static extern int ReplayTakeFrameRequest(out int width, out int height);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeReplayDeliverFrame")]
    public static extern void ReplayDeliverFrame(int request, IntPtr rgba, int width, int height);

    [DllImport("__Internal", EntryPoint = "SentryNativeBridgeReplayCancelFrameRequest")]
    public static extern void ReplayCancelFrameRequest();
}
