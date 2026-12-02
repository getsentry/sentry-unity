using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Sentry.Extensibility;
using Sentry.Unity.Integrations;
using Sentry.Unity.Tests.Stubs;
using UnityEngine;

namespace Sentry.Unity.Tests;

[TestFixture]
public class ScriptableSentryUnityOptionsTests
{
    private const string TestSentryOptionsFileName = "TestSentryOptions.json";

    class Fixture
    {
        public TestApplication Application { get; set; } = new(
            productName: "TestApplication",
            version: "0.1.0",
            persistentDataPath: "test/persistent/data/path");
    }

    class TestOptionsConfiguration : SentryOptionsConfiguration
    {
        public bool GotCalled;
        public override void Configure(SentryUnityOptions options) => GotCalled = true;
    }

    [SetUp]
    public void Setup() => _fixture = new Fixture();
    private Fixture _fixture = null!;

    [Test]
    [TestCase(true, true)]
    [TestCase(false, false)]
    public void ToSentryUnityOptions_ValueMapping_AreEqual(bool isBuilding, bool enableOfflineCaching)
    {
        var expectedOptions = new SentryUnityOptions
        {
            Enabled = false,
            Dsn = "test",
            CaptureInEditor = false,
            TracesSampleRate = 1.0f,
#pragma warning disable CS0618 // Type or member is obsolete
            EnableLogDebouncing = true,
#pragma warning restore CS0618
            AutoSessionTracking = false,
            AutoSessionTrackingInterval = TimeSpan.FromSeconds(1),
            AttachStacktrace = true,
            AttachScreenshot = true,
            MaxBreadcrumbs = 1,
            ReportAssembliesMode = ReportAssembliesMode.None,
            SendDefaultPii = true,
            IsEnvironmentUser = true,
            MaxCacheItems = 1,
            CacheDirectoryPath = enableOfflineCaching ? _fixture.Application.PersistentDataPath : null,
            InitCacheFlushTimeout = TimeSpan.FromSeconds(1),
            SampleRate = 0.5f,
            ShutdownTimeout = TimeSpan.FromSeconds(1),
            MaxQueueItems = 1,
            Release = "testRelease",
            Environment = "testEnvironment",
            Debug = true,
            DiagnosticLevel = SentryLevel.Info,
        };

        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        scriptableOptions.Enabled = expectedOptions.Enabled;
        scriptableOptions.Dsn = expectedOptions.Dsn;
        scriptableOptions.CaptureInEditor = expectedOptions.CaptureInEditor;
#pragma warning disable CS0618 // Type or member is obsolete
        scriptableOptions.EnableLogDebouncing = expectedOptions.EnableLogDebouncing;
#pragma warning restore CS0618
        scriptableOptions.TracesSampleRate = (double)expectedOptions.TracesSampleRate;
        scriptableOptions.AutoSessionTracking = expectedOptions.AutoSessionTracking;
        scriptableOptions.AutoSessionTrackingInterval = (int)expectedOptions.AutoSessionTrackingInterval.TotalMilliseconds;
        scriptableOptions.AttachStacktrace = expectedOptions.AttachStacktrace;
        scriptableOptions.AttachScreenshot = expectedOptions.AttachScreenshot;
        scriptableOptions.MaxBreadcrumbs = expectedOptions.MaxBreadcrumbs;
        scriptableOptions.ReportAssembliesMode = expectedOptions.ReportAssembliesMode;
        scriptableOptions.SendDefaultPii = expectedOptions.SendDefaultPii;
        scriptableOptions.IsEnvironmentUser = expectedOptions.IsEnvironmentUser;
        scriptableOptions.MaxCacheItems = expectedOptions.MaxCacheItems;
        scriptableOptions.EnableOfflineCaching = enableOfflineCaching;
        scriptableOptions.InitCacheFlushTimeout = (int)expectedOptions.InitCacheFlushTimeout.TotalMilliseconds;
        scriptableOptions.SampleRate = (float)expectedOptions.SampleRate;
        scriptableOptions.ShutdownTimeout = (int)expectedOptions.ShutdownTimeout.TotalMilliseconds;
        scriptableOptions.MaxQueueItems = expectedOptions.MaxQueueItems;
        scriptableOptions.ReleaseOverride = expectedOptions.Release;
        scriptableOptions.EnvironmentOverride = expectedOptions.Environment;
        scriptableOptions.Debug = expectedOptions.Debug;
        scriptableOptions.DebugOnlyInEditor = false; // Affects Debug otherwise
        scriptableOptions.DiagnosticLevel = expectedOptions.DiagnosticLevel;

        var optionsActual = scriptableOptions.ToSentryUnityOptions(application: _fixture.Application, isBuilding: isBuilding);

        AssertOptions(expectedOptions, optionsActual);
    }

    [Test]
    [TestCase("", "", false, false)]
    [TestCase("game@1.0", "production", true, true)]
    public void ToSentryUnityOptions_Overrides_MarkReleaseAndEnvironmentOverridden(
        string releaseOverride, string environmentOverride, bool releaseOverridden, bool environmentOverridden)
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        scriptableOptions.ReleaseOverride = releaseOverride;
        scriptableOptions.EnvironmentOverride = environmentOverride;

        var options = scriptableOptions.ToSentryUnityOptions(application: _fixture.Application);

        Assert.AreEqual(releaseOverridden, options.ReleaseOverridden);
        Assert.AreEqual(environmentOverridden, options.EnvironmentOverridden);
    }

    [Test]
    public void ToSentryUnityOptions_NewOptions_CaptureNoStructuredLogs()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();

        var options = scriptableOptions.ToSentryUnityOptions(application: _fixture.Application);

        Assert.IsTrue(options.CaptureStructuredLogsForLogType.Values.All(capture => !capture));
    }

    [Test]
    public void ToSentryUnityOptions_OneStructuredLogToggle_CapturesOnlyThatType()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        scriptableOptions.StructuredLogOnDebugLogWarning = true;

        var options = scriptableOptions.ToSentryUnityOptions(application: _fixture.Application);

        CollectionAssert.AreEquivalent(
            new[] { LogType.Warning },
            options.CaptureStructuredLogsForLogType.Where(pair => pair.Value).Select(pair => pair.Key));
    }

    [Test]
    public void ToSentryUnityOptions_MapsAutoMetricsOptions()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        scriptableOptions.AutoFrameMetrics = true;
        scriptableOptions.FrameMetricsIntervalSeconds = 2;
        scriptableOptions.AutoMemoryMetrics = true;
        scriptableOptions.MemoryMetricsIntervalSeconds = 20;
        scriptableOptions.AutoGcMetrics = true;
        scriptableOptions.GcMetricsIntervalSeconds = 40;
        scriptableOptions.AutoNetworkMetrics = true;
        scriptableOptions.NetworkMetricsIntervalSeconds = 10;

        var options = scriptableOptions.ToSentryUnityOptions(application: _fixture.Application);

        Assert.IsTrue(options.AutoFrameMetrics);
        Assert.AreEqual(TimeSpan.FromSeconds(2), options.FrameMetricsInterval);
        Assert.IsTrue(options.AutoMemoryMetrics);
        Assert.AreEqual(TimeSpan.FromSeconds(20), options.MemoryMetricsInterval);
        Assert.IsTrue(options.AutoGcMetrics);
        Assert.AreEqual(TimeSpan.FromSeconds(40), options.GcMetricsInterval);
        Assert.IsTrue(options.AutoNetworkMetrics);
        Assert.AreEqual(TimeSpan.FromSeconds(10), options.NetworkMetricsInterval);
    }

    [Test]
    [TestCase(true, true)]
    [TestCase(false, false)]
    public void ShouldDebug_DebugOnlyInEditor_ReturnsExpectedDebug(bool isEditorPlayer, bool expectedDebug)
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        scriptableOptions.Debug = true;
        scriptableOptions.DebugOnlyInEditor = true;

        var actualDebug = scriptableOptions.ShouldDebug(isEditorPlayer);

        Assert.AreEqual(expectedDebug, actualDebug);
    }

    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public void ToSentryUnityOptions_HasOptionsConfiguration_GetsCalled(bool isBuilding)
    {
        var optionsConfiguration = ScriptableObject.CreateInstance<TestOptionsConfiguration>();
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        scriptableOptions.OptionsConfiguration = optionsConfiguration;

        scriptableOptions.ToSentryUnityOptions(isBuilding: isBuilding);

        Assert.True(optionsConfiguration.GotCalled);
    }

    [Test]
    public void ToSentryUnityOptions_WebExceptionFilterAdded()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();

        var options = scriptableOptions.ToSentryUnityOptions(_fixture.Application);

        var exceptionFiltersPropertyInfo = typeof(SentryOptions).GetProperty("ExceptionFilters", BindingFlags.NonPublic | BindingFlags.Instance);
        var filters = exceptionFiltersPropertyInfo.GetValue(options) as List<IExceptionFilter>;
        Assert.True(filters.OfType<UnityWebExceptionFilter>().Any());
    }

    [Test]
    public void ToSentryUnityOptions_UnitySocketExceptionFilterAdded()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();

        var options = scriptableOptions.ToSentryUnityOptions(_fixture.Application);

        var exceptionFiltersPropertyInfo = typeof(SentryOptions).GetProperty("ExceptionFilters", BindingFlags.NonPublic | BindingFlags.Instance);
        var filters = exceptionFiltersPropertyInfo.GetValue(options) as List<IExceptionFilter>;
        Assert.True(filters.OfType<UnitySocketExceptionFilter>().Any());
    }

    [Test]
    public void ToSentryUnityOptions_UnityBadGatewayExceptionFilterAdded()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();

        var options = scriptableOptions.ToSentryUnityOptions(_fixture.Application);

        var exceptionFiltersPropertyInfo = typeof(SentryOptions).GetProperty("ExceptionFilters", BindingFlags.NonPublic | BindingFlags.Instance);
        var filters = exceptionFiltersPropertyInfo.GetValue(options) as List<IExceptionFilter>;
        Assert.True(filters.OfType<UnityBadGatewayExceptionFilter>().Any());
    }

    [Test]
    public void ToSentryUnityOptions_CSharpAnrWatchdog_IsNotRegisteredByDefault()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();

        var options = scriptableOptions.ToSentryUnityOptions(_fixture.Application);

        Assert.That(options.Integrations.OfType<AnrIntegration>(), Is.Empty);
    }

    [Test]
    public void ToSentryUnityOptions_CSharpAnrWatchdog_IsRegisteredWhenExplicitlyEnabled()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
#pragma warning disable CS0618 // Type or member is obsolete
        scriptableOptions.AnrDetectionEnabled = true;
#pragma warning restore CS0618

        var options = scriptableOptions.ToSentryUnityOptions(_fixture.Application);

        Assert.AreEqual(1, options.Integrations.OfType<AnrIntegration>().Count());
    }

    [Test]
    public void Experimental_MacosBackend_DefaultValue_IsCocoa()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();

        Assert.AreEqual(MacosBackend.Cocoa, scriptableOptions.Experimental.MacosBackend);
    }

    [Test]
    public void ToSentryUnityOptions_MacosBackendNative_Propagates()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        scriptableOptions.Experimental.MacosBackend = MacosBackend.Native;

        var options = scriptableOptions.ToSentryUnityOptions(_fixture.Application);

        Assert.AreEqual(MacosBackend.Native, options.Experimental.MacosBackend);
    }

    [Test]
    public void Experimental_WindowsBackend_DefaultValue_IsCrashpad()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();

        Assert.AreEqual(WindowsBackend.Crashpad, scriptableOptions.Experimental.WindowsBackend);
    }

    [Test]
    public void ToSentryUnityOptions_WindowsBackendNative_Propagates()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        scriptableOptions.Experimental.WindowsBackend = WindowsBackend.Native;

        var options = scriptableOptions.ToSentryUnityOptions(_fixture.Application);

        Assert.AreEqual(WindowsBackend.Native, options.Experimental.WindowsBackend);
    }

    [Test]
    public void Experimental_LinuxBackend_DefaultValue_IsBreakpad()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();

        Assert.AreEqual(LinuxBackend.Breakpad, scriptableOptions.Experimental.LinuxBackend);
    }

    [Test]
    public void ToSentryUnityOptions_LinuxBackendNative_Propagates()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        scriptableOptions.Experimental.LinuxBackend = LinuxBackend.Native;

        var options = scriptableOptions.ToSentryUnityOptions(_fixture.Application);

        Assert.AreEqual(LinuxBackend.Native, options.Experimental.LinuxBackend);
    }

    [Test]
    public void ToSentryUnityOptions_NativeBackendWithDefaultShutdownTimeout_RaisesToTenSeconds()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        scriptableOptions.Experimental.WindowsBackend = WindowsBackend.Native;

        var options = scriptableOptions.ToSentryUnityOptions(_fixture.Application);

        Assert.AreEqual(TimeSpan.FromSeconds(10), options.ShutdownTimeout);
    }

    [Test]
    public void ToSentryUnityOptions_NativeBackendWithUserShutdownTimeout_KeepsIt()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        scriptableOptions.Experimental.LinuxBackend = LinuxBackend.Native;
        scriptableOptions.ShutdownTimeout = 5000;

        var options = scriptableOptions.ToSentryUnityOptions(_fixture.Application);

        Assert.AreEqual(TimeSpan.FromSeconds(5), options.ShutdownTimeout);
    }

    [Test]
    public void ToSentryUnityOptions_NoNativeBackend_KeepsDefaultShutdownTimeout()
    {
        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();

        var options = scriptableOptions.ToSentryUnityOptions(_fixture.Application);

        Assert.AreEqual(TimeSpan.FromSeconds(2), options.ShutdownTimeout);
    }

    public static void AssertOptions(SentryUnityOptions expected, SentryUnityOptions actual)
    {
        Assert.AreEqual(expected.Enabled, actual.Enabled);
        Assert.AreEqual(expected.Dsn, actual.Dsn);
        Assert.AreEqual(expected.CaptureInEditor, actual.CaptureInEditor);
#pragma warning disable CS0618 // Type or member is obsolete
        Assert.AreEqual(expected.EnableLogDebouncing, actual.EnableLogDebouncing);
#pragma warning restore CS0618
        Assert.AreEqual(expected.TracesSampleRate, actual.TracesSampleRate);
        Assert.AreEqual(expected.AutoSessionTracking, actual.AutoSessionTracking);
        Assert.AreEqual(expected.AutoSessionTrackingInterval, actual.AutoSessionTrackingInterval);
        Assert.AreEqual(expected.AttachStacktrace, actual.AttachStacktrace);
        Assert.AreEqual(expected.AttachScreenshot, actual.AttachScreenshot);
        Assert.AreEqual(expected.MaxBreadcrumbs, actual.MaxBreadcrumbs);
        Assert.AreEqual(expected.ReportAssembliesMode, actual.ReportAssembliesMode);
        Assert.AreEqual(expected.SendDefaultPii, actual.SendDefaultPii);
        Assert.AreEqual(expected.IsEnvironmentUser, actual.IsEnvironmentUser);
        Assert.AreEqual(expected.MaxCacheItems, actual.MaxCacheItems);
        Assert.AreEqual(expected.InitCacheFlushTimeout, actual.InitCacheFlushTimeout);
        Assert.AreEqual(expected.SampleRate, actual.SampleRate);
        Assert.AreEqual(expected.ShutdownTimeout, actual.ShutdownTimeout);
        Assert.AreEqual(expected.MaxQueueItems, actual.MaxQueueItems);
        Assert.AreEqual(expected.Release, actual.Release);
        Assert.AreEqual(expected.Environment, actual.Environment);
        Assert.AreEqual(expected.CacheDirectoryPath, actual.CacheDirectoryPath);
        Assert.AreEqual(expected.Debug, actual.Debug);
        Assert.AreEqual(expected.DiagnosticLevel, actual.DiagnosticLevel);
    }

    private static string GetTestOptionsFilePath()
    {
        var assemblyFolderPath = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        Assert.NotNull(assemblyFolderPath);
        return Path.Combine(assemblyFolderPath!, TestSentryOptionsFileName);
    }
}
