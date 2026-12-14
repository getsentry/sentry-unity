using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Sentry.Unity.Integrations;
using Sentry.Extensibility;
using Sentry.Unity.Metrics;
using Sentry.Unity.NativeUtils;
using UnityEngine;
using CompressionLevel = System.IO.Compression.CompressionLevel;

namespace Sentry.Unity;

/// <summary>
/// Sentry Unity Options.
/// </summary>
/// <remarks>
/// Options to configure Unity while extending the Sentry .NET SDK functionality.
/// </remarks>
public sealed class SentryUnityOptions : SentryOptions, IDesktopBackendOptions
{
    /// <summary>
    /// UPM name of Sentry Unity SDK (package.json)
    /// </summary>
    public const string PackageName = "io.sentry.unity";

    /// <summary>
    /// Whether the SDK should automatically enable or not.
    /// </summary>
    /// <remarks>
    /// At a minimum, the <see cref="Dsn"/> need to be provided.
    /// </remarks>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// "Whether the SDK should automatically create traces during startup."
    /// </summary>
    public bool AutoStartupTraces { get; set; } = true;

    /// <summary>
    /// "Whether the SDK should automatically create traces when loading scenes."
    /// </summary>
    public bool AutoSceneLoadTraces { get; set; } = true;

    /// <summary>
    /// Whether Sentry events should be captured while in the Unity Editor.
    /// </summary>
    // Lower entry barrier, likely set to false after initial setup.
    public bool CaptureInEditor { get; set; } = true;

    /// <summary>
    /// Throttler for events, breadcrumbs, logs, and exceptions to prevent quota exhaustion.
    /// </summary>
    /// <remarks>
    /// When enabled via the configuration window, a <see cref="ErrorEventThrottler"/> is used by default.
    /// The default implementation only throttles error/exception events - breadcrumbs and structured logs are not affected.
    /// Implement a custom <see cref="IThrottler"/> to also throttle breadcrumbs and logs.
    /// </remarks>
    public IThrottler? Throttler { get; set; }

    private CompressionLevelWithAuto _requestBodyCompressionLevel = CompressionLevelWithAuto.Auto;

    /// <summary>
    /// The level which to compress the request body sent to Sentry.
    /// </summary>
    public new CompressionLevelWithAuto RequestBodyCompressionLevel
    {
        get => _requestBodyCompressionLevel;
        set
        {
            _requestBodyCompressionLevel = value;
            if (value == CompressionLevelWithAuto.Auto)
            {
                // TODO: If WebGL, then NoCompression, else .. optimize (e.g: adapt to platform)
                // The target platform is known when building the player, so 'auto' should resolve there(here).
                // Since some platforms don't support GZipping fallback: no compression.
                base.RequestBodyCompressionLevel = CompressionLevel.NoCompression;
            }
            else
            {
                // Auto would result in -1 set if not treated before providing the options to the Sentry .NET SDK
                // DeflateStream would throw System.ArgumentOutOfRangeException
                base.RequestBodyCompressionLevel = (CompressionLevel)value;
            }
        }
    }

    /// <summary>
    /// Try to attach a current screen capture on error events.
    /// </summary>
    public bool AttachScreenshot { get; set; } = false;

    /// <summary>
    /// Try to attach the current scene's hierarchy.
    /// </summary>
    public bool AttachViewHierarchy { get; set; } = false;

    /// <summary>
    /// Maximum number of captured GameObjects in a scene root.
    /// </summary>
    public int MaxViewHierarchyRootObjects { get; set; } = 100;

    /// <summary>
    /// Maximum number of child objects captured for each GameObject.
    /// </summary>
    public int MaxViewHierarchyObjectChildCount { get; set; } = 20;

    /// <summary>
    /// Maximum depth of the hierarchy to capture. For example, setting 1 will only capture root GameObjects.
    /// </summary>
    public int MaxViewHierarchyDepth { get; set; } = 10;

    /// <summary>
    /// EXPERIMENTAL: Automatically collect per-frame performance metrics, including frame time, FPS,
    /// and CPU thread timings, and send them to Sentry as metrics.
    /// </summary>
    public bool AutoFrameMetrics { get; set; } = false;

    /// <summary>
    /// How often frame metrics are sampled. Minimum one second.
    /// </summary>
    public TimeSpan FrameMetricsInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// EXPERIMENTAL: Periodically collect memory usage and send it to Sentry as
    /// metrics.
    /// </summary>
    public bool AutoMemoryMetrics { get; set; } = false;

    /// <summary>
    /// How often memory metrics are sampled. Minimum one second.
    /// </summary>
    public TimeSpan MemoryMetricsInterval { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// EXPERIMENTAL: Periodically collect garbage-collection counts (per generation) and send them
    /// to Sentry as metrics.
    /// </summary>
    public bool AutoGcMetrics { get; set; } = false;

    /// <summary>
    /// How often GC metrics are sampled. Minimum one second.
    /// </summary>
    public TimeSpan GcMetricsInterval { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// EXPERIMENTAL: Periodically collect basic multiplayer network metrics - round-trip time (on
    /// clients) and connected-client count (on the server) - and send them to Sentry as metrics.
    /// Requires the Netcode for GameObjects package.
    /// </summary>
    public bool AutoNetworkMetrics { get; set; } = false;

    /// <summary>
    /// How often network metrics are sampled. Minimum one second.
    /// </summary>
    public TimeSpan NetworkMetricsInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The quality of the attached screenshot
    /// </summary>
    public ScreenshotQuality ScreenshotQuality { get; set; } = ScreenshotQuality.High;

    /// <summary>
    /// The JPG compression quality of the attached screenshot
    /// </summary>
    public int ScreenshotCompression { get; set; } = 75;

    /// <summary>
    /// Has no effect. Choose which of Unity's <c>Debug.Log</c> calls are sent as structured logs with
    /// <see cref="CaptureStructuredLogsForLogType"/>.
    /// </summary>
    [Obsolete("Has no effect: choose which Debug.Log types are sent as structured logs with CaptureStructuredLogsForLogType. This property will be removed in a future version.")]
    public bool EnableLogs { get; set; }

    /// <summary>
    /// Which Unity log types the SDK captures as structured logs. Every log type is off by default.
    /// </summary>
    /// <remarks>
    /// Whether a log type also adds breadcrumbs is up to <see cref="AddBreadcrumbsForLogType"/>, whether or not it is
    /// sent as a structured log.
    /// </remarks>
    /// <seealso href="https://develop.sentry.dev/sdk/telemetry/logs/"/>
    public Dictionary<LogType, bool> CaptureStructuredLogsForLogType { get; set; }

    /// <summary>
    /// Has no effect. <see cref="AddBreadcrumbsForLogType"/> decides on its own which log types add breadcrumbs,
    /// whether or not they are sent as structured logs.
    /// </summary>
    [Obsolete("Has no effect: AddBreadcrumbsForLogType decides on its own which log types add breadcrumbs, whether or not they are sent as structured logs. This property will be removed in a future version.")]
    public bool AddBreadcrumbsWithStructuredLogs { get; set; }

    /// <summary>
    /// Whether the SDK automatically captures events for 'Debug.LogError'.
    /// </summary>
    public bool CaptureLogErrorEvents { get; set; } = true;

    /// <summary>
    /// Whether the SDK should automatically add breadcrumbs per LogType, whether or not that log type is also sent as a
    /// structured log. Breadcrumbs for <c>LogType.Exception</c> are added by the .NET SDK when it captures the exception.
    /// </summary>
    public Dictionary<LogType, bool> AddBreadcrumbsForLogType { get; set; }

    /// <summary>
    /// Whether the SDK should automatically filter `Bad Gateway Exceptions` caused by Unity.
    /// </summary>
    public bool FilterBadGatewayExceptions { get; set; } = true;

    /// <summary>
    /// Whether the SDK should add native support for iOS
    /// </summary>
    public bool IosNativeSupportEnabled { get; set; } = true;

    /// <summary>
    /// Whether the SDK should report watchdog terminations on iOS: the app getting killed by the operating system,
    /// for example for using too much memory. This is disabled by default.
    /// </summary>
    public bool IosWatchdogTerminationIntegrationEnabled { get; set; } = false;

    /// <summary>
    /// Enables experimental native app hang detection. This is disabled by default.
    /// On iOS and macOS with the Cocoa backend, this uses <c>sentry-cocoa</c>. On Android and native desktop
    /// backends, this uses <c>sentry-native</c>. Android requires <see cref="NdkIntegrationEnabled"/> and macOS
    /// uses sentry-native when <see cref="MacosBackend"/> resolves to <see cref="Sentry.Unity.MacosBackend.Native"/>.
    /// </summary>
    public bool EnableAppHangTracking { get; set; } = false;

    /// <summary>
    /// The minimum duration for which the main thread must be blocked before <see cref="EnableAppHangTracking"/>
    /// reports an app hang.
    /// </summary>
    public TimeSpan AppHangTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Whether the SDK should initialize the native SDK before the game starts. This bakes the options at build-time into
    /// the generated Xcode project. Modifying the options at runtime will not affect the options used to initialize
    /// the native SDK.
    /// </summary>
    /// <remarks>
    /// When set to <see cref="NativeInitializationType.BuildTime"/>, the options are written and hardcoded into the
    /// Xcode project during the build process. This means that the options cannot be changed at runtime, as they are
    /// embedded into the project itself.
    /// When set to <see cref="NativeInitializationType.External"/>, the app that embeds the game initializes the native
    /// SDK, e.g. when using Unity as a Library. This is experimental.
    /// </remarks>
    public NativeInitializationType IosNativeInitializationType { get; set; } = NativeInitializationType.Runtime;

    /// <summary>
    /// Whether the SDK should add native support for Android
    /// </summary>
    public bool AndroidNativeSupportEnabled { get; set; } = true;

    /// <summary>
    /// Whether the SDK should initialize the native SDK before the game starts. This bakes the options at build-time into
    /// the generated Gradle project. Modifying the options at runtime will not affect the options used to initialize
    /// the native SDK.
    /// </summary>
    /// <remarks>
    /// When set to <see cref="NativeInitializationType.BuildTime"/>, the options are written and hardcoded into the
    /// Gradle project during the build process. This means that the options cannot be changed at runtime, as they are
    /// embedded into the project itself.
    /// When set to <see cref="NativeInitializationType.External"/>, the app that embeds the game provides the native
    /// SDK, e.g. when using Unity as a Library. This is experimental.
    /// </remarks>
    public NativeInitializationType AndroidNativeInitializationType { get; set; } = NativeInitializationType.Runtime;

    /// <summary>
    /// Enables ANR detection on Android through the native (sentry-java) SDK.
    /// On API ≥ 30 this uses Android's <c>ApplicationExitInfo</c> to report ANRs detected by the OS
    /// in prior runs (ANR v2). On API &lt; 30, sentry-java falls back to its in-process watchdog.
    /// </summary>
    /// <remarks>
    /// sentry-java monitors the Android UI (Looper) main thread. Hangs of the Unity engine main thread (the player
    /// loop) are reported by <see cref="EnableAppHangTracking"/>.
    /// </remarks>
    public bool AndroidNativeAnrEnabled { get; set; } = true;

    /// <summary>
    /// When <see cref="AndroidNativeAnrEnabled"/> is enabled, controls whether sentry-java reports historical ANRs
    /// recorded by the OS (<c>ApplicationExitInfo</c>) from prior runs. Has no effect when
    /// <see cref="AndroidNativeAnrEnabled"/> is <c>false</c>.
    /// </summary>
    /// <remarks>
    /// Runtime-only. There is no <c>AndroidManifest</c> meta-data tag for this option, so it is only
    /// applied when <see cref="AndroidNativeInitializationType"/> is <see cref="NativeInitializationType.Runtime"/>.
    /// </remarks>
    public bool AndroidReportHistoricalAnrs { get; set; } = false;

    /// <summary>
    /// When <see cref="AndroidNativeAnrEnabled"/> is enabled, controls whether sentry-java attaches a thread dump
    /// to ANR events. Has no effect when <see cref="AndroidNativeAnrEnabled"/> is <c>false</c>.
    /// </summary>
    public bool AndroidAttachAnrThreadDump { get; set; } = false;

    /// <summary>
    /// Enables reporting of native crashes captured by Android's <c>ApplicationExitInfo</c> API as Tombstones
    /// (<c>REASON_CRASH_NATIVE</c>) through the sentry-java SDK.
    /// </summary>
    public bool AndroidTombstoneEnabled { get; set; } = false;

    /// <summary>
    /// When <see cref="AndroidTombstoneEnabled"/> is enabled, controls whether sentry-java reports historical
    /// Tombstones recorded by the OS (<c>ApplicationExitInfo</c>) from prior runs. Has no effect when
    /// <see cref="AndroidTombstoneEnabled"/> is <c>false</c>.
    /// </summary>
    public bool AndroidReportHistoricalTombstones { get; set; } = false;

    /// <summary>
    /// Whether the SDK should add the NDK integration for Android
    /// </summary>
    public bool NdkIntegrationEnabled { get; set; } = true;

    /// <summary>
    /// Whether the SDK should sync the scope to the NDK layer for Android
    /// </summary>
    public bool NdkScopeSyncEnabled { get; set; } = true;

    public int PostGenerateGradleProjectCallbackOrder { get; set; } = 1;

    /// <summary>
    /// Path to the native crash handler executable. Defaults to next to the player executable.
    /// Applies to the Native backend on Windows, Linux and macOS.
    /// </summary>
    public string? NativeHandlerPath { get; set; }

    /// <summary>
    /// Whether the SDK should add native support for Windows
    /// </summary>
    public bool WindowsNativeSupportEnabled { get; set; } = true;

    /// <summary>
    /// Selects the native backend to use on Windows. Defaults to <see cref="Sentry.Unity.WindowsBackend.Native"/>,
    /// sentry-native's out-of-process <c>sentry-crash.exe</c> daemon, which uploads crashes immediately. Use
    /// <see cref="Sentry.Unity.WindowsBackend.Crashpad"/> to ship <c>crashpad_handler.exe</c> as the handler instead.
    /// With the Native backend, the default <c>ShutdownTimeout</c> of 2 seconds is raised to 10 seconds so the
    /// out-of-process handler has time to upload a crash in the background after the player exits. Any other
    /// <c>ShutdownTimeout</c> is kept; a value of exactly 2 seconds counts as the default and is raised too.
    /// </summary>
    public WindowsBackend WindowsBackend { get; set; } = WindowsBackend.Native;

    /// <summary>
    /// Whether the SDK should add native support for MacOS
    /// </summary>
    public bool MacosNativeSupportEnabled { get; set; } = true;

    /// <summary>
    /// Selects the native backend to use on macOS. Defaults to <see cref="Sentry.Unity.MacosBackend.Auto"/>, which uses
    /// <see cref="Sentry.Unity.MacosBackend.Cocoa"/> under IL2CPP and <see cref="Sentry.Unity.MacosBackend.Native"/>
    /// under Mono. Cocoa requires IL2CPP. Native is the out-of-process sentry-native backend, which uploads crashes
    /// immediately and supports both IL2CPP and Mono.
    /// With the Native backend, the default <c>ShutdownTimeout</c> of 2 seconds is raised to 10 seconds so the
    /// out-of-process handler has time to upload a crash in the background after the player exits. Any other
    /// <c>ShutdownTimeout</c> is kept; a value of exactly 2 seconds counts as the default and is raised too.
    /// </summary>
    public MacosBackend MacosBackend { get; set; } = MacosBackend.Auto;

    /// <summary>
    /// Experimental options. APIs and defaults here may change between releases.
    /// </summary>
    public ExperimentalSentryUnityOptions Experimental { get; }

    /// <summary>
    /// Whether the SDK should add native support for Linux
    /// </summary>
    public bool LinuxNativeSupportEnabled { get; set; } = true;

    /// <summary>
    /// Selects the native backend to use on Linux. Defaults to <see cref="Sentry.Unity.LinuxBackend.Native"/>,
    /// sentry-native's out-of-process <c>sentry-crash</c> daemon, which uploads crashes immediately. Use
    /// <see cref="Sentry.Unity.LinuxBackend.Breakpad"/> for the in-process handler that uploads crashes on the next
    /// launch.
    /// With the Native backend, the default <c>ShutdownTimeout</c> of 2 seconds is raised to 10 seconds so the
    /// out-of-process handler has time to upload a crash in the background after the player exits. Any other
    /// <c>ShutdownTimeout</c> is kept; a value of exactly 2 seconds counts as the default and is raised too.
    /// </summary>
    public LinuxBackend LinuxBackend { get; set; } = LinuxBackend.Native;

    /// <summary>
    /// Whether the SDK should add native support for Xbox
    /// </summary>
    public bool XboxNativeSupportEnabled { get; set; } = true;

    /// <summary>
    /// Whether the SDK should add native support for PlayStation
    /// </summary>
    public bool PlayStationNativeSupportEnabled { get; set; } = true;

    /// <summary>
    /// Whether the SDK should add native scope sync support for Nintendo Switch
    /// </summary>
    public bool SwitchNativeSupportEnabled { get; set; } = true;

    /// <summary>
    /// Whether the SDK should add IL2CPP line number support
    /// </summary>
    /// <remarks>
    /// To give line numbers, Sentry requires the debug symbols Unity generates during build
    /// For that reason, uploading debug information files must be enabled.
    /// For that, Org Slut, Project Slug and Auth token are required.
    /// </remarks>
    public bool Il2CppLineNumberSupportEnabled { get; set; } = true;

    /// <summary>
    /// Enable automatic performance transaction tracking.
    /// </summary>
    public bool PerformanceAutoInstrumentationEnabled { get; set; } = false;

    /// <summary>
    /// This option is restricted due to incompatibility between IL2CPP and Enhanced mode.
    /// </summary>
    public new StackTraceMode StackTraceMode { get; private set; }

    internal Func<SentryEvent, bool>? BeforeCaptureScreenshotInternal { get; private set; }

    // The native SDKs take native-crash screenshots in their crash handler, where these C# callbacks can't run.
    internal bool AttachNativeCrashScreenshot =>
        AttachScreenshot && BeforeCaptureScreenshotInternal is null && BeforeSendScreenshotInternal is null;

    // Whether the SDK collects information that identifies the player: the device's name and ID, the environment user
    // name, and the native SDKs' user data. Set with `ConfigureDataCollection(dataCollection => dataCollection.UserInfo = true)`.
    internal bool CollectsUserInfo => DataCollectionResolver.UserInfo;

    /// <summary>
    /// Configures a callback function to be invoked before capturing and attaching a screenshot to an event.
    /// </summary>
    /// <remarks>
    /// This callback will get invoked when the event gets captured, possibly off the main thread, so don't use the Unity
    /// API in it. If the screenshot should not be taken return `false`.
    /// Setting it turns off screenshots for native crashes on iOS, as the callback can't run during a crash.
    /// </remarks>
    public void SetBeforeCaptureScreenshot(Func<SentryEvent, bool> beforeAttachScreenshot)
    {
        BeforeCaptureScreenshotInternal = beforeAttachScreenshot;
    }

    internal Func<Texture2D, SentryEvent, Texture2D?>? BeforeSendScreenshotInternal { get; private set; }

    /// <summary>
    /// Configures a callback to modify or discard screenshots before they are sent.
    /// </summary>
    /// <remarks>
    /// This callback receives the captured screenshot as a Texture2D before JPEG compression.
    /// You can modify the texture (blur areas, redact PII, etc.) and return it, or return null to discard.
    /// It runs once per screenshot. Events captured together share one, and the callback receives the first of them
    /// that didn't get dropped.
    /// Setting it turns off screenshots for native crashes on iOS, as the callback can't run during a crash.
    /// </remarks>
    /// <param name="beforeSendScreenshot">The callback function to invoke before sending screenshots.</param>
    public void SetBeforeSendScreenshot(Func<Texture2D, SentryEvent, Texture2D?> beforeSendScreenshot)
    {
        BeforeSendScreenshotInternal = beforeSendScreenshot;
    }

    internal Func<SentryEvent, bool>? BeforeCaptureViewHierarchyInternal { get; private set; }

    internal Func<ViewHierarchy, SentryEvent, ViewHierarchy?>? BeforeSendViewHierarchyInternal { get; private set; }

    /// <summary>
    /// Configures a callback to modify or discard view hierarchy before it is sent.
    /// </summary>
    /// <remarks>
    /// This callback receives the captured view hierarchy before JSON serialization.
    /// You can modify the hierarchy structure (remove nodes, filter sensitive info, etc.)
    /// and return it, or return null to discard.
    /// </remarks>
    /// <param name="beforeSendViewHierarchy">The callback function to invoke before sending view hierarchy.</param>
    public void SetBeforeSendViewHierarchy(Func<ViewHierarchy, SentryEvent, ViewHierarchy?> beforeSendViewHierarchy)
    {
        BeforeSendViewHierarchyInternal = beforeSendViewHierarchy;
    }

    /// <summary>
    /// Configures a callback function to be invoked before capturing and attaching the view hierarchy to an event.
    /// </summary>
    /// <remarks>
    /// This callback will get invoked right before the view hierarchy gets taken. If the view hierarchy should not
    /// be taken return `false`.
    /// </remarks>
    public void SetBeforeCaptureViewHierarchy(Func<SentryEvent, bool> beforeAttachViewHierarchy)
    {
        BeforeCaptureViewHierarchyInternal = beforeAttachViewHierarchy;
    }

    // Initialized by native SDK binding code to set the User.ID in .NET (UnityEventProcessor).
    internal string? _defaultUserId;
    internal string? DefaultUserId
    {
        get => _defaultUserId;
        set
        {
            _defaultUserId = value;
            if (_defaultUserId is null)
            {
                this.LogWarning("Couldn't set the default user ID - the value is NULL.");
            }
            else
            {
                this.LogDebug("Setting '{0}' as the default user ID.", _defaultUserId);
            }
        }
    }

    /// <summary>
    /// Used to synchronize context from .NET to the native SDK
    /// </summary>
    internal ContextWriter? NativeContextWriter { get; set; } = null;

    // Lets the native SDK of an app that embeds the game provide release and environment, unless they were set.
    internal string? DefaultRelease { get; }
    internal string DefaultEnvironment { get; }
    // Set through the Editor's overrides, which may match the defaults.
    internal bool ReleaseOverridden { get; set; }
    internal bool EnvironmentOverridden { get; set; }

    // Events from the game belong to the app's release and environment, unless they were set in the options.
    internal void UseAppReleaseAndEnvironment(Func<string?> getRelease, Func<string?> getDistribution,
        Func<string?> getEnvironment)
    {
        if (!ReleaseOverridden && Release == DefaultRelease && getRelease() is { } release)
        {
            DiagnosticLogger?.LogDebug("Using the app's release: {0}", release);
            Release = release;
            Distribution ??= getDistribution();
        }

        if (!EnvironmentOverridden && Environment == DefaultEnvironment && getEnvironment() is { } environment)
        {
            DiagnosticLogger?.LogDebug("Using the app's environment: {0}", environment);
            Environment = environment;
        }
    }

    /// <summary>
    /// Provides debug images from the native SDK for IL2CPP line number support.
    /// </summary>
    internal INativeDebugImageProvider? NativeDebugImageProvider { get; set; } = null;

    /// <summary>
    /// Reads the connection type and the cellular network generation from the native SDK. Called on the main thread.
    /// </summary>
    internal Func<(string? Type, string? EffectiveType)>? NativeConnection { get; set; } = null;

    /// <summary>
    /// Used to close down the native SDK. The argument is <c>true</c> when the SDK closes to initialize again.
    /// </summary>
    internal Action<bool>? NativeSupportCloseCallback { get; set; } = null;

    internal Func<bool>? NetworkAvailabilityProbe { get; set; } = null;

    internal List<string> SdkIntegrationNames { get; set; } = new();

    internal ISentryUnityInfo UnityInfo { get; private set; }
    internal Action<SentryUnityOptions>? PlatformConfiguration { get; private set; }

    private GameMetricAttributes? _gameMetricAttributes;
    internal GameMetricAttributes GameMetricAttributes => _gameMetricAttributes ??= new GameMetricAttributes();

    internal void DisposeGameMetricAttributes()
    {
        _gameMetricAttributes?.Dispose();
        _gameMetricAttributes = null;
    }

    public SentryUnityOptions() : this(isBuilding: false) { }

    // For testing
    internal SentryUnityOptions(IApplication? application = null,
        SentryMonoBehaviour? behaviour = null,
        ISentryUnityInfo? unityInfo = null,
        bool isBuilding = false,
        bool isDevelopmentBuild = false)
    {
        Experimental = new ExperimentalSentryUnityOptions(this);

        // NOTE: 'SentryPlatformServices.UnityInfo' throws when the UnityInfo has not been set. This should not happen.
        // The PlatformServices are set through the RuntimeLoad attribute in 'SentryInitialization.cs' and are required
        // to be present.
        UnityInfo = unityInfo ?? SentryPlatformServices.UnityInfo;
        PlatformConfiguration = SentryPlatformServices.PlatformConfiguration;

        application ??= ApplicationAdapter.Instance;
        behaviour ??= SentryMonoBehaviour.Instance;

        DetectStartupTime = application.Platform is RuntimePlatform.PS5
            // PlayStation doesn't support startup time
            ? StartupTimeDetectionMode.None
            // IL2CPP doesn't support Process.GetCurrentProcess().StartupTime
            : StartupTimeDetectionMode.Fast;

        AddInAppExclude("UnityEngine");
        AddInAppExclude("UnityEditor");
        AddInAppExclude("Cysharp");
        AddInAppExclude("DG.Tweening");

        var processor = new UnityEventProcessor(this, UnityInfo);
        AddEventProcessor(processor);
        AddTransactionProcessor(processor);

        // Exception handling differs by platform due to WebGL limitations
        if (application.Platform == RuntimePlatform.WebGLPlayer)
        {
            // WebGL: UnityLogHandler doesn't work, use LogMessageReceived for exceptions
            AddIntegration(new UnityWebGLExceptionHandler());
        }
        else
        {
            // Standard platforms: Use UnityLogHandler for exceptions
            AddIntegration(new UnityLogHandlerIntegration());
        }

        // All platforms use ApplicationLogging for logs/warnings/errors/breadcrumbs
        AddIntegration(new UnityApplicationLoggingIntegration());

        AddIntegration(new StartupTracingIntegration());
        AddIntegration(new UnityScopeIntegration(application));
        AddIntegration(new UnityBeforeSceneLoadIntegration());
        AddIntegration(new SceneManagerIntegration());
        AddIntegration(new SceneManagerTracingIntegration());
        AddIntegration(new LifeCycleIntegration(behaviour));
        AddIntegration(new TraceGenerationIntegration(behaviour));
        AddIntegration(new LowMemoryIntegration());
        AddIntegration(new FrameTimeMetricsIntegration(behaviour));
        AddIntegration(new GameStatsMetricsIntegration(behaviour));
        AddIntegration(new GcMetricsIntegration(behaviour));
        AddIntegration(new NetworkMetricsIntegration(behaviour));

        AddExceptionFilter(new UnityBadGatewayExceptionFilter());
        AddExceptionFilter(new UnityWebExceptionFilter());
        AddExceptionFilter(new UnitySocketExceptionFilter());

        IsGlobalModeEnabled = true;

        // On a player's device the machine name is the device's name: send it only when asked to.
        AttachServerName = false;

        // Nothing that identifies the player by default. Query strings keep the .NET SDK's default: collected, with
        // sensitive keys filtered out.
        ConfigureDataCollection(dataCollection =>
        {
            dataCollection.UserInfo = false;
            dataCollection.Cookies = KeyValueCollectionBehavior.Off;
            dataCollection.HttpHeaders.Request = KeyValueCollectionBehavior.Off;
            dataCollection.HttpHeaders.Response = KeyValueCollectionBehavior.Off;
            dataCollection.HttpBodies = HttpBodyTypes.None;
            dataCollection.GraphQL.Document = false;
            dataCollection.GraphQL.Variables = false;
        });

        AutoSessionTracking = true;
        RequestBodyCompressionLevel = CompressionLevelWithAuto.NoCompression;
        InitCacheFlushTimeout = System.TimeSpan.Zero;

        // Ben.Demystifer not compatible with IL2CPP. We could allow Enhanced in the future for Mono.
        // See https://github.com/getsentry/sentry-unity/issues/675
        base.StackTraceMode = StackTraceMode.Original;

        IsEnvironmentUser = application.Platform switch
        {
            // Desktop: true (capture logged-in user)
            RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsServer
                or RuntimePlatform.OSXPlayer or RuntimePlatform.OSXServer
                or RuntimePlatform.LinuxPlayer or RuntimePlatform.LinuxServer => true,

            // Mobile: false
            RuntimePlatform.Android or RuntimePlatform.IPhonePlayer => false,

            // Consoles: false
            RuntimePlatform.GameCoreXboxSeries or RuntimePlatform.GameCoreXboxOne
                or RuntimePlatform.PS5
                or RuntimePlatform.Switch => false,

            // Unknown platforms
            _ => false
        };

        if (application.ProductName is string productName
            && !string.IsNullOrWhiteSpace(productName)
            && productName.Any(c => c != '.')) // productName consisting solely of '.'
        {
            productName = Regex.Replace(productName, @"\n|\r|\t|\/|\\|\.{2}|@", "_");
            Release = $"{productName}@{application.Version}";
        }
        else
        {
            Release = application.Version;
        }

        // While building, the Editor says whether the player is a development build: in the Editor itself, every
        // build counts as one.
        Environment = application.IsEditor && !isBuilding ? "editor"
            : (isBuilding ? isDevelopmentBuild : application.IsDevelopmentBuild) ? "debug"
            : "production";

        DefaultRelease = Release;
        DefaultEnvironment = Environment;

        CaptureStructuredLogsForLogType = new Dictionary<LogType, bool>
        {
            { LogType.Log, false },
            { LogType.Warning, false },
            { LogType.Assert, false },
            { LogType.Error, false },
            { LogType.Exception, false }
        };

        AddBreadcrumbsForLogType = new Dictionary<LogType, bool>
        {
            { LogType.Log, true},
            { LogType.Warning, true},
            { LogType.Assert, true},
            { LogType.Error, true},
        };

        // Only assign the cache directory path if we're on a "known" platform.
        // Special casing Switch:   `Application.persistentDataPath` implicitly creates a directory and crashes.
        // Special casing Xbox:     `Application.persistentDataPath` returns an empty string on packaged builds.
        if (IsKnownPlatform(application.Platform)
            && application.Platform is not RuntimePlatform.Switch
            && !application.Platform.IsSwitch2()
            && application.Platform is not RuntimePlatform.GameCoreXboxSeries
            && application.Platform is not RuntimePlatform.GameCoreXboxOne)
        {
            CacheDirectoryPath = application.PersistentDataPath;
        }
    }

    internal static bool IsKnownPlatform(RuntimePlatform? platform = null)
    {
        platform ??= ApplicationAdapter.Instance.Platform;
        return platform
            is RuntimePlatform.Android
            or RuntimePlatform.IPhonePlayer
            or RuntimePlatform.OSXEditor
            or RuntimePlatform.OSXPlayer
            or RuntimePlatform.OSXServer
            or RuntimePlatform.WindowsEditor
            or RuntimePlatform.WindowsPlayer
            or RuntimePlatform.WindowsServer
            or RuntimePlatform.LinuxEditor
            or RuntimePlatform.LinuxPlayer
            or RuntimePlatform.LinuxServer
            or RuntimePlatform.WebGLPlayer
            or RuntimePlatform.GameCoreXboxSeries
            or RuntimePlatform.GameCoreXboxOne
            or RuntimePlatform.PS5
            or RuntimePlatform.Switch
            || platform.Value.IsSwitch2();
    }

    public override string ToString()
    {
        return $@"Sentry SDK Options:
Capture In Editor: {CaptureInEditor}
Release: {Release}
Environment: {Environment}
Offline Caching: {(CacheDirectoryPath is null ? "disabled" : "enabled")}
";
    }
}

/// <summary>
/// <see cref="CompressionLevel"/> with an additional value for Automatic
/// </summary>
public enum CompressionLevelWithAuto
{
    /// <summary>
    /// The Unity SDK will attempt to choose the best option for the target player.
    /// </summary>
    Auto = -1,
    /// <summary>
    /// The compression operation should be optimally compressed, even if the operation takes a longer time (and CPU) to complete.
    /// Not supported on IL2CPP.
    /// </summary>
    Optimal = CompressionLevel.Optimal,
    /// <summary>
    /// The compression operation should complete as quickly as possible, even if the resulting data is not optimally compressed.
    /// Not supported on IL2CPP.
    /// </summary>
    Fastest = CompressionLevel.Fastest,
    /// <summary>
    /// No compression should be performed.
    /// </summary>
    NoCompression = CompressionLevel.NoCompression,
}

/// <summary>
/// Controls for the JPEG compression quality of the attached screenshot
/// </summary>
public enum ScreenshotQuality
{
    /// <summary>
    /// Full quality
    /// </summary>
    Full,
    /// <summary>
    /// High quality
    /// </summary>
    High,
    /// <summary>
    /// Medium quality
    /// </summary>
    Medium,
    /// <summary>
    /// Low quality
    /// </summary>
    Low
}

public enum NativeInitializationType
{
    /// <summary>
    /// The native SDK will be initialized at runtime through the C# layer. Options that you set programmatically
    /// will apply to the native SDK as well.
    /// </summary>
    Runtime,
    /// <summary>
    /// The SDK will bake the options available at build time. The native SDK will auto-initialize outside the of the
    /// game. Options that you modify programmatically will not apply to the native SDK.
    /// </summary>
    BuildTime,
    /// <summary>
    /// The app that embeds the game owns the native SDK, e.g. when using Unity as a Library. The SDK does not initialize
    /// or close the native SDK. It attaches to it if the app has initialized it before the game starts. Options that
    /// you set in Unity do not apply to the native SDK. Events from the game use the app's release, environment, and
    /// trace, unless the release and environment are set in the options. Currently supported on Android and iOS.
    /// Experimental: the behavior may change between releases.
    /// On Android, when the game runs in its own process, where the app did not initialize the native SDK, the SDK
    /// initializes it there with the options set in Unity and owns it in that process.
    /// </summary>
    External,
}
