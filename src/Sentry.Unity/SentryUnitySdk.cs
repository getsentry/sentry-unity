using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Sentry.Extensibility;
using Sentry.Unity.Integrations;
using UnityEngine;

namespace Sentry.Unity;

internal class SentryUnitySdk
{
    private readonly SentryUnityOptions _options;
    private IDisposable _dotnetSdk = null!;
    private FileStream? LockFile;

    private SentryUnitySdk(SentryUnityOptions options)
    {
        _options = options;
    }

    internal static SentryUnitySdk? Init(SentryUnityOptions options)
    {
        var unitySdk = new SentryUnitySdk(options);

        options.SetupUnityLogging();
        if (!options.ShouldInitializeSdk())
        {
            return null;
        }

        // Some integrations are controlled through a flag and opt-in. Adding these integrations late so we have equal
        // behaviour whether the options got created through the ScriptableObject or the SDK gets manually initialized
        AddIntegrations(options);
        if (!options.FilterBadGatewayExceptions)
        {
            options.RemoveExceptionFilter<UnityBadGatewayExceptionFilter>();
        }

        SetUpWindowsPlayerCaching(unitySdk, options);

        ConfigureUnsupportedPlatformFallbacks(options);

        unitySdk._dotnetSdk = Sentry.SentrySdk.Init(options);

        // We can safely call this during initialization. If the SDK self-initialized we're right on time. If the SDK
        // was initialized manually, the RuntimeOnLoad attributes already triggered, making this call a no-op.
        StartupTracingIntegration.StartTracing();

        if (options.NativeContextWriter is { } contextWriter)
        {
            Sentry.SentrySdk.CurrentHub.ConfigureScope((scope) =>
            {
                var task = Task.Run(() => contextWriter.Write(scope)).ContinueWith(t =>
                {
                    if (t.Exception is not null)
                    {
                        options.LogWarning(
                            "Failed to synchronize scope to the native SDK: {0}", t.Exception);
                    }
                });
            });
        }

        ApplicationAdapter.Instance.Quitting += unitySdk.Close;

        return unitySdk;
    }

    internal bool IsClosed { get; private set; }

    public void Close() => Close(restarting: false);

    /// <param name="restarting">
    /// The SDK closes to initialize again: native SDKs that Unity didn't start keep running.
    /// </param>
    internal void Close(bool restarting)
    {
        if (IsClosed)
        {
            return;
        }

        IsClosed = true;

        _options.LogDebug("Closing the sentry-dotnet SDK");
        try
        {
            ApplicationAdapter.Instance.Quitting -= Close;
            _options.DisposeGameMetricAttributes();
            // Before the native SDK closes, as the heartbeat calls into it
            SentryMonoBehaviour.StopAppHangHeartbeatIfStarted();
            _options.NativeSupportCloseCallback?.Invoke(restarting);
            _options.NativeSupportCloseCallback = null;

            _dotnetSdk.Dispose();
        }
        catch (Exception ex)
        {
            _options.LogWarning(ex,
                "Exception while closing the .NET SDK.");
        }

        try
        {
            // We don't really need to close, Windows would release the lock anyway, but let's be nice.
            LockFile?.Close();
        }
        catch (Exception ex)
        {
            _options.LogWarning(ex,
                "Exception while releasing the lockfile on the config directory.");
        }
    }

    public SentrySdk.CrashedLastRun CrashedLastRun()
    {
        if (_options.CrashedLastRun is null)
        {
            if (ApplicationAdapter.Instance.Platform == RuntimePlatform.WebGLPlayer)
            {
                _options.LogDebug("Currently, the Sentry SDK for Unity provides no native support for WebGL." +
                                  "LastRunState is `Unknown`.");
            }
            else
            {
                _options.LogDebug("The SDK does not have a 'CrashedLastRun' set. " +
                                  "This might be due to a missing or disabled native integration.");
            }

            return SentrySdk.CrashedLastRun.Unknown;
        }

        return _options.CrashedLastRun.Invoke()
            ? SentrySdk.CrashedLastRun.Crashed
            : SentrySdk.CrashedLastRun.DidNotCrash;
    }

    // Takes the screenshot right away, so feedback sent after the end of a frame shows the whole frame
    public SentryHint? AddFeedbackScreenshot(SentryHint? hint)
    {
        Texture2D? screenshot = null;

        try
        {
            screenshot = SentryScreenshot.CreateNewScreenshotTexture2D(_options);
            var screenshotBytes = screenshot.EncodeToJPG(_options.ScreenshotCompression);

            if (screenshotBytes.Length > 0)
            {
                hint ??= new SentryHint();
                hint.Attachments.Add(
                    new SentryAttachment(
                        AttachmentType.Default,
                        new ByteAttachmentContent(screenshotBytes),
                        "screenshot.jpg",
                        "image/jpeg"));
            }
        }
        catch (Exception e)
        {
            _options.LogError(e, "Failed to capture the screenshot. Sending the feedback without it.");
        }
        finally
        {
            if (screenshot)
            {
                UnityEngine.Object.Destroy(screenshot);
            }
        }

        return hint;
    }

    internal static void SetUpWindowsPlayerCaching(SentryUnitySdk unitySdk, SentryUnityOptions options)
    {
        // On Windows-Standalone, we disable cache dir in case multiple app instances run over the same path.
        // Note: we cannot use a named Mutex, because Unity doesn't support it. Instead, we create a file with `FileShare.None`.
        // https://forum.unity.com/threads/unsupported-internal-call-for-il2cpp-mutex-createmutex_internal-named-mutexes-are-not-supported.387334/
        if (ApplicationAdapter.Instance.Platform is not RuntimePlatform.WindowsPlayer ||
            options.CacheDirectoryPath is null)
        {
            return;
        }

        try
        {
            unitySdk.LockFile = new FileStream(Path.Combine(options.CacheDirectoryPath, "sentry-unity.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception ex)
        {
            options.LogWarning(ex, "An exception was thrown while trying to " +
                               "acquire a lockfile on the config directory: .NET event cache will be disabled.");
            options.CacheDirectoryPath = null;
            options.AutoSessionTracking = false;
        }
    }

    internal static void AddIntegrations(SentryUnityOptions options)
    {
        // The same options can initialize the SDK again: each processor is added only when it isn't there yet.
        if (options.AttachViewHierarchy && !HasEventProcessor<ViewHierarchyEventProcessor>(options))
        {
            options.AddEventProcessor(new ViewHierarchyEventProcessor(options));
        }
        if (!ApplicationAdapter.Instance.IsEditor && options.AttachScreenshot &&
            !HasEventProcessor<ScreenshotEventProcessor>(options))
        {
            // Headless, the end of the frame never comes and every event would wait for a screenshot in vain
            if (Application.isBatchMode)
            {
                options.LogDebug("Running in batch mode. Not attaching screenshots.");
            }
            else
            {
                options.AddEventProcessor(new ScreenshotEventProcessor(options));
            }
        }

        if (!ApplicationAdapter.Instance.IsEditor &&
            options.UnityInfo.IL2CPP &&
            options.Il2CppLineNumberSupportEnabled &&
            !options.ExceptionProcessors.Any(p => p.Type == typeof(UnityIl2CppEventExceptionProcessor)))
        {
            if (options.UnityInfo.Il2CppMethods is not null)
            {
                options.AddExceptionProcessor(new UnityIl2CppEventExceptionProcessor(options));
            }
            else
            {
                options.LogWarning("Failed to find required IL2CPP methods - Skipping line number support");
            }
        }
    }

    private static bool HasEventProcessor<T>(SentryUnityOptions options) where T : ISentryEventProcessor =>
        options.EventProcessors.Any(p => p.Type == typeof(T));

    internal static void ConfigureUnsupportedPlatformFallbacks(SentryUnityOptions options, RuntimePlatform? platform = null)
    {
        platform ??= ApplicationAdapter.Instance.Platform;
        if (!SentryUnityOptions.IsKnownPlatform(platform))
        {
            options.DisableFileWrite = true;

            // Requires file access, see https://github.com/getsentry/sentry-unity/issues/290#issuecomment-1163608988
            if (options.AutoSessionTracking)
            {
                options.LogDebug("Platform support for automatic session tracking is unknown: disabling.");
                options.AutoSessionTracking = false;
            }

            // This is only provided on a best-effort basis for other than the explicitly supported platforms.
            if (options.BackgroundWorker is null)
            {
                options.LogDebug("Platform support for background thread execution is unknown: using WebBackgroundWorker.");
                options.BackgroundWorker = new WebBackgroundWorker(options, SentryMonoBehaviour.Instance);
            }
        }
    }
}
