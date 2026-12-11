using System;
using System.Linq;
using NUnit.Framework;
using Sentry.Unity.Tests.Stubs;
using UnityEngine;

namespace Sentry.Unity.Tests;

public class SentryUnityOptionsExtensionsTests
{
    private class Fixture
    {
        public TestApplication TestApplication { get; set; } = new();
        public bool Enabled { get; set; } = true;
        public string Dsn { get; set; } = "http://test.com";
        public bool CaptureInEditor { get; set; } = true;
        public bool Debug { get; set; } = true;

        public SentryUnityOptions GetSut() => new()
        {
            Enabled = Enabled,
            Dsn = Dsn,
            CaptureInEditor = CaptureInEditor,
            Debug = Debug,
        };
    }

    private Fixture _fixture = new();

    [SetUp]
    public void SetUp() => _fixture = new Fixture();

    [Test]
    public void Validate_OptionsDisabled_ReturnsFalse()
    {
        _fixture.Enabled = false;
        var options = _fixture.GetSut();

        var isValid = options.IsValid();

        Assert.IsFalse(isValid);
    }

    [Test]
    public void Validate_DsnEmpty_ReturnsFalse()
    {
        _fixture.Dsn = string.Empty;
        var options = _fixture.GetSut();

        var isValid = options.IsValid();

        Assert.IsFalse(isValid);
    }

    [Test]
    public void ShouldInitializeSdk_CorrectlyConfiguredForEditor_ReturnsTrue()
    {
        var options = _fixture.GetSut();

        var shouldInitialize = options.ShouldInitializeSdk(_fixture.TestApplication);

        Assert.IsTrue(shouldInitialize);
    }

    [Test]
    public void ShouldInitializeSdk_OptionsNull_ReturnsFalse()
    {
        _fixture.TestApplication = new TestApplication(false);
        SentryUnityOptions? options = null;

        var shouldInitialize = options.ShouldInitializeSdk(_fixture.TestApplication);

        Assert.IsFalse(shouldInitialize);
    }

    [Test]
    public void ShouldInitializeSdk_CorrectlyConfigured_ReturnsTrue()
    {
        _fixture.TestApplication = new TestApplication(false);
        var options = _fixture.GetSut();

        var shouldInitialize = options.ShouldInitializeSdk(_fixture.TestApplication);

        Assert.IsTrue(shouldInitialize);
    }

    [Test]
    public void ShouldInitializeSdk_NotCaptureInEditorAndApplicationIsEditor_ReturnsFalse()
    {
        _fixture.CaptureInEditor = false;
        var options = _fixture.GetSut();

        var shouldInitialize = options.ShouldInitializeSdk(_fixture.TestApplication);

        Assert.IsFalse(shouldInitialize);
    }

    [Test]
    public void SetupLogging_DebugAndNoDiagnosticLogger_SetsUnityLogger()
    {
        var options = _fixture.GetSut();

        Assert.IsNull(options.DiagnosticLogger); // Sanity check

        options.SetupUnityLogging();

        Assert.IsInstanceOf<UnityLogger>(options.DiagnosticLogger);
    }

    [Test]
    public void SetupLogging_DebugFalse_DiagnosticLoggerIsNull()
    {
        _fixture.Debug = false;
        var options = _fixture.GetSut();
        options.DiagnosticLogger = new UnityLogger(options);

        options.SetupUnityLogging();

        Assert.IsNull(options.DiagnosticLogger);
    }

    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public void SetupLogging_DiagnosticLoggerSet_LeavesOrRemovesDiagnosticLogger(bool debug)
    {
        _fixture.Debug = debug;
        var options = _fixture.GetSut();
        options.DiagnosticLogger = new UnityLogger(options);

        options.SetupUnityLogging();

        Assert.AreEqual(debug, options.DiagnosticLogger is not null);
    }

    [Test]
    public void DisableUnityLoggingIntegration_RemovesUnityApplicationLoggingIntegration()
    {
        var options = _fixture.GetSut();

        Assert.IsTrue(options.Integrations.Any(i => i is Integrations.UnityApplicationLoggingIntegration));

        options.DisableUnityLoggingIntegration();

        Assert.IsFalse(options.Integrations.Any(i => i is Integrations.UnityApplicationLoggingIntegration));
    }

    [Test]
    public void DisableUnhandledExceptionCapture_RemovesUnityLogHandlerIntegration()
    {
        var options = _fixture.GetSut();

        Assert.IsTrue(options.Integrations.Any(i => i is Integrations.UnityLogHandlerIntegration));

        options.DisableUnhandledExceptionCapture();

        Assert.IsFalse(options.Integrations.Any(i => i is Integrations.UnityLogHandlerIntegration));
    }

    [Test]
    public void DisableUnhandledExceptionCapture_RemovesUnityWebGLExceptionHandler()
    {
        var application = new TestApplication(isEditor: false, platform: UnityEngine.RuntimePlatform.WebGLPlayer);
        var options = new SentryUnityOptions(application: application)
        {
            Enabled = true,
            Dsn = "http://test.com",
            CaptureInEditor = true,
            Debug = true,
        };

        Assert.IsTrue(options.Integrations.Any(i => i is Integrations.UnityWebGLExceptionHandler));

        options.DisableUnhandledExceptionCapture();

        Assert.IsFalse(options.Integrations.Any(i => i is Integrations.UnityWebGLExceptionHandler));
    }

    [Test]
    public void DisableUnhandledExceptionCapture_DoesNotRemoveUnityApplicationLoggingIntegration()
    {
        var options = _fixture.GetSut();

        options.DisableUnhandledExceptionCapture();

        Assert.IsTrue(options.Integrations.Any(i => i is Integrations.UnityApplicationLoggingIntegration));
    }

    [Test]
    [TestCase(RuntimePlatform.PS5, true, true)]
    [TestCase(RuntimePlatform.PS5, false, false)]
    [TestCase(RuntimePlatform.GameCoreXboxSeries, true, true)]
    [TestCase(RuntimePlatform.GameCoreXboxSeries, false, false)]
    [TestCase(RuntimePlatform.GameCoreXboxOne, true, true)]
    [TestCase(RuntimePlatform.GameCoreXboxOne, false, false)]
    public void IsNativeSupportEnabled_ConsolePlatforms_ReturnsExpectedValue(
        RuntimePlatform platform, bool optionEnabled, bool expectedResult)
    {
        var options = _fixture.GetSut();
        options.PlayStationNativeSupportEnabled = platform is RuntimePlatform.PS5
            ? optionEnabled
            : options.PlayStationNativeSupportEnabled;
        options.XboxNativeSupportEnabled = platform is RuntimePlatform.GameCoreXboxSeries or RuntimePlatform.GameCoreXboxOne
            ? optionEnabled
            : options.XboxNativeSupportEnabled;

        var result = options.IsNativeSupportEnabled(platform);

        Assert.AreEqual(expectedResult, result);
    }

    /// <summary>
    /// Switch 2 shares the Switch option. It is resolved by name because
    /// <c>RuntimePlatform.Switch2</c> does not exist on the Unity versions the SDK still supports,
    /// so this parses the member instead of referencing it and skips where it is unavailable.
    /// </summary>
    [Test]
    [TestCase(true, true)]
    [TestCase(false, false)]
    public void IsNativeSupportEnabled_Switch2_FollowsSwitchOption(bool optionEnabled, bool expectedResult)
    {
        if (!Enum.TryParse<RuntimePlatform>("Switch2", out var switch2))
        {
            Assert.Ignore("This Unity version predates 'RuntimePlatform.Switch2'.");
        }

        var options = _fixture.GetSut();
        options.SwitchNativeSupportEnabled = optionEnabled;

        Assert.AreEqual(expectedResult, options.IsNativeSupportEnabled(switch2));
    }

    [Test]
    public void IsSwitch2_OtherPlatforms_ReturnsFalse()
    {
        Assert.IsFalse(RuntimePlatform.Switch.IsSwitch2());
        Assert.IsFalse(RuntimePlatform.PS5.IsSwitch2());
        Assert.IsFalse(RuntimePlatform.WindowsPlayer.IsSwitch2());
    }

    [Test]
    public void ApplyNativeBackendShutdownTimeout_NativeBackendWithDefaultShutdownTimeout_RaisesToTenSeconds()
    {
        var options = new SentryUnityOptions(unityInfo: new TestUnityInfo());

        options.ApplyNativeBackendShutdownTimeout(RuntimePlatform.WindowsPlayer);

        Assert.AreEqual(TimeSpan.FromSeconds(10), options.ShutdownTimeout);
    }

    [Test]
    public void ApplyNativeBackendShutdownTimeout_NativeBackendWithUserShutdownTimeout_KeepsIt()
    {
        var options = new SentryUnityOptions(unityInfo: new TestUnityInfo()) { ShutdownTimeout = TimeSpan.FromSeconds(5) };

        options.ApplyNativeBackendShutdownTimeout(RuntimePlatform.LinuxPlayer);

        Assert.AreEqual(TimeSpan.FromSeconds(5), options.ShutdownTimeout);
    }

    [Test]
    public void ApplyNativeBackendShutdownTimeout_PlayerNotOnNativeBackend_KeepsDefaultShutdownTimeout()
    {
        var options = new SentryUnityOptions(unityInfo: new TestUnityInfo()) { WindowsBackend = WindowsBackend.Crashpad };

        options.ApplyNativeBackendShutdownTimeout(RuntimePlatform.WindowsPlayer);

        Assert.AreEqual(TimeSpan.FromSeconds(2), options.ShutdownTimeout);
    }

    [TestCase(true, 2)]
    [TestCase(false, 10)]
    public void ApplyNativeBackendShutdownTimeout_MacosAuto_RaisesOnlyUnderMono(bool il2cpp, int expectedSeconds)
    {
        var options = new SentryUnityOptions(unityInfo: new TestUnityInfo { IL2CPP = il2cpp });

        options.ApplyNativeBackendShutdownTimeout(RuntimePlatform.OSXPlayer);

        Assert.AreEqual(TimeSpan.FromSeconds(expectedSeconds), options.ShutdownTimeout);
    }
}
