using System;
using System.Collections.Generic;
using Sentry.Extensibility;
using Sentry.Unity.Integrations;
using UnityEngine;
using UnityEngine.Serialization;

namespace Sentry.Unity;

public class ScriptableSentryUnityOptions : ScriptableObject, ISerializationCallbackReceiver, IDesktopBackendOptions
{
    /// <summary>
    /// Relative to Assets/Resources
    /// </summary>
    internal const string ConfigRootFolder = "Sentry";

    /// <summary>
    /// Main Sentry config name for Unity
    /// </summary>
    internal const string ConfigName = "SentryOptions";

    /// <summary>
    /// Path for the config for Unity
    /// </summary>
    public static string GetConfigPath(string? notDefaultConfigName = null)
        => $"Assets/Resources/{ConfigRootFolder}/{notDefaultConfigName ?? ConfigName}.asset";

    [field: SerializeField] public bool Enabled { get; set; } = true;

    [field: SerializeField] public string? Dsn { get; set; }
    [field: SerializeField] public bool CaptureInEditor { get; set; } = true;

    [field: SerializeField] public bool EnableErrorEventThrottling { get; set; } = false;
    [field: SerializeField] public int ThrottleDedupeWindow { get; set; } = (int)TimeSpan.FromSeconds(1).TotalMilliseconds;

    // Read the log debouncing settings that options assets saved before carry. When debouncing was on, error event
    // throttling is turned on once on load, with the debounce time for errors as its dedupe window.
    [SerializeField]
    [FormerlySerializedAs("<EnableLogDebouncing>k__BackingField")]
    private bool _legacyLogDebouncing;

    [SerializeField]
    [FormerlySerializedAs("<DebounceTimeError>k__BackingField")]
    private int _legacyDebounceTimeError = (int)TimeSpan.FromSeconds(1).TotalMilliseconds;

    [field: SerializeField] public double TracesSampleRate { get; set; } = 0;
    [field: SerializeField] public bool AutoStartupTraces { get; set; } = true;
    [field: SerializeField] public bool AutoSceneLoadTraces { get; set; } = true;
    [field: SerializeField] public bool AutoAwakeTraces { get; set; } = false;

    [field: SerializeField] public bool AutoSessionTracking { get; set; } = true;

    /// <summary>
    /// Interval in milliseconds a session terminates if put in the background.
    /// </summary>
    [field: SerializeField] public int AutoSessionTrackingInterval { get; set; } = (int)TimeSpan.FromSeconds(30).TotalMilliseconds;

    [field: SerializeField] public string ReleaseOverride { get; set; } = string.Empty;
    [field: SerializeField] public string EnvironmentOverride { get; set; } = string.Empty;
    [field: SerializeField] public bool AttachStacktrace { get; set; }
    [field: SerializeField] public bool AttachScreenshot { get; set; }
    [field: SerializeField] public ScreenshotQuality ScreenshotQuality { get; set; } = ScreenshotQuality.High;
    [field: SerializeField] public int ScreenshotCompression { get; set; } = 75;

    [field: SerializeField] public bool AttachViewHierarchy { get; set; } = false;
    [field: SerializeField] public int MaxViewHierarchyRootObjects { get; set; } = 100;
    [field: SerializeField] public int MaxViewHierarchyObjectChildCount { get; set; } = 20;
    [field: SerializeField] public int MaxViewHierarchyDepth { get; set; } = 10;

    [field: SerializeField] public bool AutoFrameMetrics { get; set; } = false;
    [field: SerializeField]
    public int FrameMetricsIntervalSeconds { get; set; } = 1;
    [field: SerializeField] public bool AutoMemoryMetrics { get; set; } = false;
    [field: SerializeField] public bool AutoGcMetrics { get; set; } = false;
    [field: SerializeField] public bool AutoNetworkMetrics { get; set; } = false;
    [field: SerializeField]
    [field: FormerlySerializedAs("<MemoryMetricsSampleIntervalSeconds>k__BackingField")]
    public int MemoryMetricsIntervalSeconds { get; set; } = 60;
    [field: SerializeField]
    [field: FormerlySerializedAs("<GcMetricsSampleIntervalSeconds>k__BackingField")]
    public int GcMetricsIntervalSeconds { get; set; } = 60;
    [field: SerializeField]
    [field: FormerlySerializedAs("<NetworkMetricsSampleIntervalSeconds>k__BackingField")]
    public int NetworkMetricsIntervalSeconds { get; set; } = 10;

    /// <summary>
    /// Has no effect. Each <c>StructuredLogOnDebugLog*</c> option says on its own whether that log type is sent as a
    /// structured log.
    /// </summary>
    [Obsolete("Has no effect: turn on the StructuredLogOnDebugLog* options for the log types to send as structured logs. This property will be removed in a future version.")]
    public bool EnableStructuredLogging { get => true; set { } }

    // Reads the "Enable Structured Logging" switch that options assets saved before carry. When it was off, the
    // per-type toggles below are turned off once on load, so those projects keep sending no structured logs.
    [SerializeField]
    [FormerlySerializedAs("<EnableStructuredLogging>k__BackingField")]
    private bool _structuredLogTogglesMigrated = true;

    [field: SerializeField] public bool StructuredLogOnDebugLog { get; set; } = false;
    [field: SerializeField] public bool StructuredLogOnDebugLogWarning { get; set; } = false;
    [field: SerializeField] public bool StructuredLogOnDebugLogAssertion { get; set; } = false;
    [field: SerializeField] public bool StructuredLogOnDebugLogError { get; set; } = false;
    [field: SerializeField] public bool StructuredLogOnDebugLogException { get; set; } = false;

    /// <summary>
    /// Has no effect. The <c>BreadcrumbsFor*</c> options decide on their own which log types add breadcrumbs, whether
    /// or not they are sent as structured logs.
    /// </summary>
    [Obsolete("Has no effect: the BreadcrumbsFor* options decide on their own which log types add breadcrumbs, whether or not they are sent as structured logs. This property will be removed in a future version.")]
    public bool AddBreadcrumbsWithStructuredLogs { get => true; set { } }

    // Reads the "Attach logs as breadcrumbs in addition to sending them as structured logs" switch that options assets
    // saved before carry. When it was off, the breadcrumb toggle of each log type sent as a structured log is turned off
    // once on load, so those log types keep adding no breadcrumbs.
    [SerializeField]
    [FormerlySerializedAs("<AddBreadcrumbsWithStructuredLogs>k__BackingField")]
    private bool _breadcrumbTogglesMigrated = true;

    [field: SerializeField] public bool BreadcrumbsForLogs { get; set; } = true;
    [field: SerializeField] public bool BreadcrumbsForWarnings { get; set; } = true;
    [field: SerializeField] public bool BreadcrumbsForAsserts { get; set; } = true;
    [field: SerializeField] public bool BreadcrumbsForErrors { get; set; } = true;
    [field: SerializeField] public bool CaptureLogErrorEvents { get; set; } = true;

    [field: SerializeField] public int MaxBreadcrumbs { get; set; } = SentryConstants.DefaultMaxBreadcrumbs;

    [field: SerializeField] public ReportAssembliesMode ReportAssembliesMode { get; set; } = ReportAssembliesMode.Version;
    [field: SerializeField] public bool SendDefaultPii { get; set; }
    [field: SerializeField] public bool IsEnvironmentUser { get; set; }

    [field: SerializeField] public bool EnableOfflineCaching { get; set; } = true;
    [field: SerializeField] public int MaxCacheItems { get; set; } = 30;

    /// <summary>
    /// Time in milliseconds for flushing the cache at startup
    /// </summary>
    [field: SerializeField] public int InitCacheFlushTimeout { get; set; } = (int)TimeSpan.Zero.TotalMilliseconds;
    [field: SerializeField] public float SampleRate { get; set; } = 1.0f;
    [field: SerializeField] public int ShutdownTimeout { get; set; } = 2000;
    [field: SerializeField] public int MaxQueueItems { get; set; } = 30;

    // Read the C# ANR watchdog settings that options assets saved before carry. When the watchdog was on, App Hang
    // Tracking is turned on once on load, with the watchdog's timeout when App Hang Tracking was off.
    [SerializeField]
    [FormerlySerializedAs("<AnrDetectionEnabled>k__BackingField")]
    private bool _legacyAnrWatchdog;

    [SerializeField]
    [FormerlySerializedAs("<AnrTimeout>k__BackingField")]
    private int _legacyAnrTimeout = (int)TimeSpan.FromSeconds(5).TotalMilliseconds;

    [field: SerializeField] public bool EnableAppHangTracking { get; set; } = false;
    [field: SerializeField] public int AppHangTimeout { get; set; } = (int)TimeSpan.FromSeconds(5).TotalMilliseconds;

    [field: SerializeField] public bool CaptureFailedRequests { get; set; } = true;

    // We hold the status codes as a list of ints to be able to serialize it in the editor.
    [field: SerializeField] public List<int> FailedRequestStatusCodes { get; set; } = new() { 500, 599 };

    [field: SerializeField] public bool FilterBadGatewayExceptions { get; set; } = true;
    [field: SerializeField] public bool FilterWebExceptions { get; set; } = true;
    [field: SerializeField] public bool FilterSocketExceptions { get; set; } = true;

    [field: SerializeField] public bool IosNativeSupportEnabled { get; set; } = true;
    [field: SerializeField] public bool AndroidNativeSupportEnabled { get; set; } = true;
    [field: SerializeField] public bool NdkIntegrationEnabled { get; set; } = true;
    [field: SerializeField] public bool NdkScopeSyncEnabled { get; set; } = true;
    [field: SerializeField] public int PostGenerateGradleProjectCallbackOrder { get; set; } = 1;
    [field: SerializeField] public bool WindowsNativeSupportEnabled { get; set; } = true;
    [field: SerializeField] public bool MacosNativeSupportEnabled { get; set; } = true;
    [field: SerializeField] public bool LinuxNativeSupportEnabled { get; set; } = true;
    [field: SerializeField] public WindowsBackend WindowsBackend { get; set; } = WindowsBackend.Native;
    [field: SerializeField] public MacosBackend MacosBackend { get; set; } = MacosBackend.Auto;
    [field: SerializeField] public LinuxBackend LinuxBackend { get; set; } = LinuxBackend.Native;
    [field: SerializeField] public bool XboxNativeSupportEnabled { get; set; } = true;
    [field: SerializeField] public bool PlayStationNativeSupportEnabled { get; set; } = true;
    [field: SerializeField] public bool SwitchNativeSupportEnabled { get; set; } = true;
    [field: SerializeField] public bool Il2CppLineNumberSupportEnabled { get; set; } = true;

    [field: SerializeField] public ExperimentalSentryUnityOptions Experimental { get; set; } = new();
    [field: SerializeField] public SentryOptionsConfiguration? OptionsConfiguration { get; set; }

    [field: SerializeField] public bool Debug { get; set; } = true;
    [field: SerializeField] public bool DebugOnlyInEditor { get; set; } = true;
    [field: SerializeField] public SentryLevel DiagnosticLevel { get; set; } = SentryLevel.Warning;

    // Set when loading changed the options; the Editor saves the asset once and logs the notes. Nothing is logged
    // here: this runs while the asset loads, off the main thread at times, and in players too.
    [NonSerialized] private bool _migratedOnLoad;
    [NonSerialized] private List<string>? _migrationNotes;

    private void OnEnable() => Experimental.SetOwner(this);

    void ISerializationCallbackReceiver.OnBeforeSerialize() { }

    void ISerializationCallbackReceiver.OnAfterDeserialize()
    {
        Experimental.SetOwner(this);

        // The structured log toggles settle first: a log type that ends up not sent as a structured log keeps its
        // breadcrumbs.
        MigrateStructuredLogToggles();
        MigrateBreadcrumbToggles();
        MigrateLogDebouncing();
        // The experimental switch settles first: App Hang Tracking it turns on counts as already on for the watchdog.
        MigrateNativeAppHangTracking();
        MigrateAnrWatchdog();
        MigrateDesktopBackends();
    }

    /// <summary>
    /// Whether loading this asset changed options saved in an older format, with a note for each change the user
    /// should hear about. Each change is reported once.
    /// </summary>
    internal bool TakeLoadMigration(out IReadOnlyList<string> notes)
    {
        var migrated = _migratedOnLoad;
        notes = _migrationNotes ?? (IReadOnlyList<string>)Array.Empty<string>();
        _migratedOnLoad = false;
        _migrationNotes = null;
        return migrated;
    }

    private void AddMigrationNote(string note) => (_migrationNotes ??= new List<string>()).Add(note);

    internal void MigrateStructuredLogToggles()
    {
        if (_structuredLogTogglesMigrated)
        {
            return;
        }

        _migratedOnLoad = true;

        StructuredLogOnDebugLog = false;
        StructuredLogOnDebugLogWarning = false;
        StructuredLogOnDebugLogAssertion = false;
        StructuredLogOnDebugLogError = false;
        StructuredLogOnDebugLogException = false;
        _structuredLogTogglesMigrated = true;
    }

    internal void MigrateBreadcrumbToggles()
    {
        if (_breadcrumbTogglesMigrated)
        {
            return;
        }

        _migratedOnLoad = true;

        BreadcrumbsForLogs &= !StructuredLogOnDebugLog;
        BreadcrumbsForWarnings &= !StructuredLogOnDebugLogWarning;
        BreadcrumbsForAsserts &= !StructuredLogOnDebugLogAssertion;
        BreadcrumbsForErrors &= !StructuredLogOnDebugLogError;
        _breadcrumbTogglesMigrated = true;
    }

    internal void MigrateLogDebouncing()
    {
        if (!_legacyLogDebouncing)
        {
            return;
        }

        _legacyLogDebouncing = false;
        _migratedOnLoad = true;
        if (EnableErrorEventThrottling)
        {
            AddMigrationNote("Log debouncing was removed. Error Event Throttling was already on and keeps its " +
                             $"{ThrottleDedupeWindow} ms dedupe window.");
            return;
        }

        EnableErrorEventThrottling = true;
        ThrottleDedupeWindow = _legacyDebounceTimeError;
        AddMigrationNote("Log debouncing was removed. It was on, so Error Event Throttling is now on, with the " +
                         $"debounce time for errors as its dedupe window ({ThrottleDedupeWindow} ms). It throttles " +
                         "repeated error events only: warnings and logs are no longer debounced.");
    }

    internal void MigrateNativeAppHangTracking()
    {
        if (!Experimental.TakeLegacyNativeAppHangTracking())
        {
            return;
        }

        _migratedOnLoad = true;
        if (EnableAppHangTracking)
        {
            return;
        }

        EnableAppHangTracking = true;
        AddMigrationNote("Experimental native app hang tracking was removed. It was on, so App Hang Tracking is " +
                         "now on, which also covers iOS and macOS.");
    }

    internal void MigrateDesktopBackends()
    {
        if (!Experimental.TakeLegacyDesktopBackends())
        {
            return;
        }

        _migratedOnLoad = true;
        AddMigrationNote("The desktop crash backends moved out of Experimental to Advanced → Native Support, and the " +
                         "backends saved under Experimental no longer apply. Windows and Linux now use the Native " +
                         "backend (sentry-native), and macOS uses Auto: Cocoa under IL2CPP, Native under Mono. To " +
                         "switch back, set Windows Backend to Crashpad, Linux Backend to Breakpad or macOS Backend " +
                         "to Cocoa there.");
    }

    internal void MigrateAnrWatchdog()
    {
        if (!_legacyAnrWatchdog)
        {
            return;
        }

        _legacyAnrWatchdog = false;
        _migratedOnLoad = true;
        if (EnableAppHangTracking)
        {
            AddMigrationNote("The C# ANR watchdog was removed. App Hang Tracking was already on and keeps its " +
                             $"{AppHangTimeout} ms timeout.");
            return;
        }

        EnableAppHangTracking = true;
        AppHangTimeout = _legacyAnrTimeout;
        AddMigrationNote("The C# ANR watchdog was removed. It was on, so App Hang Tracking is now on, with the " +
                         $"watchdog's timeout ({AppHangTimeout} ms).");
    }

    /// <summary>
    /// Loads the ScriptableSentryUnityOptions from <c>Resource</c>.
    /// </summary>
    /// <returns>The <c>SentryUnityOptions</c> generated from the <c>ScriptableSentryUnityOptions</c></returns>
    /// <remarks>
    /// This gets called from <c>SentryInitialization</c> during the game's startup.
    /// </remarks>
    public static SentryUnityOptions? LoadSentryUnityOptions()
    {
        var scriptableOptions = Resources.Load<ScriptableSentryUnityOptions>($"{ConfigRootFolder}/{ConfigName}");
        if (scriptableOptions is not null)
        {
            return scriptableOptions.ToSentryUnityOptions();
        }

        return null;
    }

    internal SentryUnityOptions ToSentryUnityOptions(
        IApplication? application = null,
        ISentryUnityInfo? unityInfo = null,
        bool isBuilding = false)
    {
        application ??= ApplicationAdapter.Instance;

        var options = new SentryUnityOptions(application, unityInfo: unityInfo, isBuilding: isBuilding)
        {
            Enabled = Enabled,
            Dsn = Dsn,
            CaptureInEditor = CaptureInEditor,
            TracesSampleRate = TracesSampleRate,
            AutoStartupTraces = AutoStartupTraces,
            AutoSceneLoadTraces = AutoSceneLoadTraces,
            AutoSessionTracking = AutoSessionTracking,
            AutoSessionTrackingInterval = TimeSpan.FromMilliseconds(AutoSessionTrackingInterval),
            AttachStacktrace = AttachStacktrace,
            AttachScreenshot = AttachScreenshot,
            ScreenshotQuality = ScreenshotQuality,
            ScreenshotCompression = ScreenshotCompression,
            AttachViewHierarchy = AttachViewHierarchy,
            MaxViewHierarchyRootObjects = MaxViewHierarchyRootObjects,
            MaxViewHierarchyObjectChildCount = MaxViewHierarchyObjectChildCount,
            MaxViewHierarchyDepth = MaxViewHierarchyDepth,
            AutoFrameMetrics = AutoFrameMetrics,
            FrameMetricsInterval = TimeSpan.FromSeconds(FrameMetricsIntervalSeconds),
            AutoMemoryMetrics = AutoMemoryMetrics,
            AutoGcMetrics = AutoGcMetrics,
            AutoNetworkMetrics = AutoNetworkMetrics,
            MemoryMetricsInterval = TimeSpan.FromSeconds(MemoryMetricsIntervalSeconds),
            GcMetricsInterval = TimeSpan.FromSeconds(GcMetricsIntervalSeconds),
            NetworkMetricsInterval = TimeSpan.FromSeconds(NetworkMetricsIntervalSeconds),
            MaxBreadcrumbs = MaxBreadcrumbs,
            ReportAssembliesMode = ReportAssembliesMode,
            SendDefaultPii = SendDefaultPii,
            IsEnvironmentUser = IsEnvironmentUser,
            MaxCacheItems = MaxCacheItems,
            InitCacheFlushTimeout = TimeSpan.FromMilliseconds(InitCacheFlushTimeout),
            SampleRate = SampleRate == 1.0f ? null : SampleRate, // To skip the random check for dropping events
            ShutdownTimeout = TimeSpan.FromMilliseconds(ShutdownTimeout),
            MaxQueueItems = MaxQueueItems,
            // Because SentryOptions.Debug is used inside the .NET SDK to setup the ConsoleLogger we
            // need to set it here directly.
            Debug = ShouldDebug(application.IsEditor && !isBuilding),
            DiagnosticLevel = DiagnosticLevel,
            CaptureLogErrorEvents = CaptureLogErrorEvents,
            EnableAppHangTracking = EnableAppHangTracking,
            AppHangTimeout = TimeSpan.FromMilliseconds(AppHangTimeout),
            CaptureFailedRequests = CaptureFailedRequests,
            FilterBadGatewayExceptions = FilterBadGatewayExceptions,
            IosNativeSupportEnabled = IosNativeSupportEnabled,
            AndroidNativeSupportEnabled = AndroidNativeSupportEnabled,
            NdkIntegrationEnabled = NdkIntegrationEnabled,
            NdkScopeSyncEnabled = NdkScopeSyncEnabled,
            PostGenerateGradleProjectCallbackOrder = PostGenerateGradleProjectCallbackOrder,
            WindowsNativeSupportEnabled = WindowsNativeSupportEnabled,
            MacosNativeSupportEnabled = MacosNativeSupportEnabled,
            LinuxNativeSupportEnabled = LinuxNativeSupportEnabled,
            XboxNativeSupportEnabled = XboxNativeSupportEnabled,
            PlayStationNativeSupportEnabled = PlayStationNativeSupportEnabled,
            SwitchNativeSupportEnabled = SwitchNativeSupportEnabled,
            Il2CppLineNumberSupportEnabled = Il2CppLineNumberSupportEnabled,
            PerformanceAutoInstrumentationEnabled = AutoAwakeTraces,
            CaptureStructuredLogsForLogType =
            {
                [LogType.Log] = StructuredLogOnDebugLog,
                [LogType.Warning] = StructuredLogOnDebugLogWarning,
                [LogType.Assert] = StructuredLogOnDebugLogAssertion,
                [LogType.Error] = StructuredLogOnDebugLogError,
                [LogType.Exception] = StructuredLogOnDebugLogException
            }
        };

        options.MacosBackend = MacosBackend;
        options.WindowsBackend = WindowsBackend;
        options.LinuxBackend = LinuxBackend;

        // By default, the cacheDirectoryPath gets set on known platforms. We're overwriting this behaviour here.
        if (!EnableOfflineCaching)
        {
            options.CacheDirectoryPath = null;
        }

        if (!string.IsNullOrWhiteSpace(ReleaseOverride))
        {
            options.Release = ReleaseOverride;
            options.ReleaseOverridden = true;
        }

        if (!string.IsNullOrWhiteSpace(EnvironmentOverride))
        {
            options.Environment = EnvironmentOverride;
            options.EnvironmentOverridden = true;
        }

        options.AddBreadcrumbsForLogType[LogType.Log] = BreadcrumbsForLogs;
        options.AddBreadcrumbsForLogType[LogType.Warning] = BreadcrumbsForWarnings;
        options.AddBreadcrumbsForLogType[LogType.Assert] = BreadcrumbsForAsserts;
        options.AddBreadcrumbsForLogType[LogType.Error] = BreadcrumbsForErrors;

        options.FailedRequestStatusCodes = new List<HttpStatusCodeRange>();
        for (var i = 0; i < FailedRequestStatusCodes.Count; i += 2)
        {
            options.FailedRequestStatusCodes.Add(
                new HttpStatusCodeRange(FailedRequestStatusCodes[i], FailedRequestStatusCodes[i + 1]));
        }

        if (OptionsConfiguration != null)
        {
            options.LogDebug("OptionsConfiguration found. Calling configure.");
            OptionsConfiguration.Configure(options);
        }

        if (EnableErrorEventThrottling && options.Throttler is null)
        {
            options.Throttler = new ErrorEventThrottler(TimeSpan.FromMilliseconds(ThrottleDedupeWindow));
        }

        // We need to set up logging here because the configure callback might have changed the debug options.
        // Without setting up here we might miss out on logs between option-loading (now) and Init - i.e. native configuration
        options.SetupUnityLogging();

        // The macOS / Windows / Linux Native backends hand crash uploads to an out-of-process handler that gets
        // killed when the player exits. Raise the untouched default so the handler has time to flush, and keep a
        // value the user chose.
        if (options.MacosBackend == MacosBackend.Native
            || options.WindowsBackend == WindowsBackend.Native
            || options.LinuxBackend == LinuxBackend.Native)
        {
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
                    "Native backend: ShutdownTimeout of {0}ms is below the recommended {1}ms. Crash reports may not finish uploading before the player exits.",
                    (int)options.ShutdownTimeout.TotalMilliseconds,
                    (int)recommended.TotalMilliseconds);
            }
        }

        // ExceptionFilters are added by default to the options.
        HandleExceptionFilter(options);

        return options;
    }

    private void HandleExceptionFilter(SentryUnityOptions options)
    {
        if (!FilterWebExceptions)
        {
            options.RemoveExceptionFilter<UnityWebExceptionFilter>();
        }

        if (!FilterSocketExceptions)
        {
            options.RemoveExceptionFilter<UnitySocketExceptionFilter>();
        }
    }

    internal bool ShouldDebug(bool isEditorPlayer)
    {
        if (!isEditorPlayer)
        {
            return !DebugOnlyInEditor && Debug;
        }

        return Debug;
    }
}
