using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Sentry.Extensibility;
using Sentry.Unity.Tests.SharedClasses;

namespace Sentry.Unity.Android.Tests;

public class AndroidReplaySessionTests
{
    private Action? _originalReinstallSentryNativeBackendStrategy;
    private TestAndroidReplayController _controller = null!;
    private readonly TestLogger _logger = new();

    [SetUp]
    public void SetUp()
    {
        _originalReinstallSentryNativeBackendStrategy =
            Interlocked.Exchange(ref SentryNative.ReinstallSentryNativeBackendStrategy, () => { });

        SentryNativeAndroid.SentryJava = new TestSentryJava();
        _controller = new TestAndroidReplayController();
        SentryNativeAndroid.ReplayController = _controller;

        // In the foreground, as the game starts: an Editor without focus reports a pause, e.g. in batch mode.
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);
    }

    [TearDown]
    public void TearDown()
    {
        SentryNative.ReinstallSentryNativeBackendStrategy = _originalReinstallSentryNativeBackendStrategy!;
        SentryNativeAndroid.ReplayController = null;
    }

    [Test]
    public void Configure_SessionReplayEnabledAtRuntime_UsesAndroidReplaySession()
    {
        var options = new SentryUnityOptions();
        options.Experimental.SessionReplay.OnErrorSampleRate = 1;

        SentryNativeAndroid.Configure(options);

        Assert.IsInstanceOf<AndroidReplaySession>(options.ReplaySession);
    }

    [Test]
    public void Configure_SessionReplayDisabled_KeepsDefaultReplaySession()
    {
        var options = new SentryUnityOptions();

        SentryNativeAndroid.Configure(options);

        Assert.IsNull(options.ReplaySession);
    }

    [Test]
    [TestCase(NativeInitializationType.BuildTime)]
    [TestCase(NativeInitializationType.External)]
    public void Configure_SessionReplayEnabledWithoutRuntimeInit_LogsAndIgnoresIt(
        NativeInitializationType initializationType)
    {
        var options = new SentryUnityOptions
        {
            AndroidNativeInitializationType = initializationType,
            DiagnosticLogger = _logger,
            Debug = true
        };
        options.Experimental.SessionReplay.SessionSampleRate = 1;

        SentryNativeAndroid.Configure(options);

        Assert.IsNull(options.ReplaySession);
        Assert.IsTrue(_logger.Logs.Any(log =>
            log.logLevel == SentryLevel.Warning &&
            log.message.Contains("Session replay requires the Android SDK to be initialized at runtime")));
    }

    [Test]
    public void CaptureReplay_ReturnsCapturedReplayId()
    {
        var replayId = SentryId.Create();
        _controller.CapturedReplayId = replayId.ToString();
        var sut = new AndroidReplaySession(_controller);

        Assert.AreEqual(replayId, sut.CaptureReplay(new SentryEvent()));
        Assert.AreEqual(1, _controller.CaptureReplayCalls);
    }

    [Test]
    [TestCase(null)]
    [TestCase("00000000000000000000000000000000")]
    public void NoReplay_ReturnsNull(string? nativeReplayId)
    {
        _controller.CapturedReplayId = nativeReplayId;
        _controller.ReplayId = nativeReplayId;
        var sut = new AndroidReplaySession(_controller);

        Assert.IsNull(sut.CaptureReplay(new SentryEvent()));
        Assert.IsNull(sut.ActiveReplayId);
    }

    [Test]
    public void ActiveReplayId_ReadsNativeScope()
    {
        var replayId = SentryId.Create();
        _controller.ReplayId = replayId.ToString();
        var sut = new AndroidReplaySession(_controller);

        Assert.AreEqual(replayId, sut.ActiveReplayId);
        Assert.AreEqual(0, _controller.CaptureReplayCalls);
    }

    [Test]
    public void Register_PausesAndResumesReplayWithUnity()
    {
        var options = new SentryUnityOptions { AutoSessionTrackingInterval = TimeSpan.FromHours(1) };
        options.Experimental.SessionReplay.OnErrorSampleRate = 1;
        SentryNativeAndroid.Configure(options);

        var integrations = RegisterReplayIntegrations(options);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(true);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);
        options.AutoSessionTrackingInterval = TimeSpan.Zero;
        SentryMonoBehaviour.Instance.UpdatePauseStatus(true);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);
        Dispose(integrations);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(true);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);

        CollectionAssert.AreEqual(
            new[] { "pause", "resume:False", "pause", "resume:True" },
            _controller.LifecycleCalls);
    }

    [Test]
    public void Register_PausesOncePerBackground()
    {
        var options = new SentryUnityOptions { AutoSessionTrackingInterval = TimeSpan.FromHours(1) };
        options.Experimental.SessionReplay.SessionSampleRate = 1;
        SentryNativeAndroid.Configure(options);

        var integrations = RegisterReplayIntegrations(options);
        // Losing focus and pausing both arrive when the game goes to the background.
        SentryMonoBehaviour.Instance.OnApplicationFocus(false);
        SentryMonoBehaviour.Instance.OnApplicationPause(true);
        SentryMonoBehaviour.Instance.OnApplicationPause(false);
        SentryMonoBehaviour.Instance.OnApplicationFocus(true);
        Dispose(integrations);

        CollectionAssert.AreEqual(new[] { "pause", "resume:False" }, _controller.LifecycleCalls);
    }

    [Test]
    public void Configure_SecondInit_HooksOnce()
    {
        var options = new SentryUnityOptions();
        options.Experimental.SessionReplay.OnErrorSampleRate = 1;
        SentryNativeAndroid.Configure(options);
        SentryNativeAndroid.Configure(options);

        var integrations = RegisterReplayIntegrations(options);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(true);
        Dispose(integrations);

        Assert.AreEqual(1, integrations.Length);
        CollectionAssert.AreEqual(new[] { "pause" }, _controller.LifecycleCalls);
    }

    [Test]
    public void Configure_SecondInitWithReplayOff_DropsTheIntegration()
    {
        var options = new SentryUnityOptions();
        options.Experimental.SessionReplay.OnErrorSampleRate = 1;
        SentryNativeAndroid.Configure(options);

        options.Experimental.SessionReplay.OnErrorSampleRate = 0;
        SentryNativeAndroid.Configure(options);

        CollectionAssert.IsEmpty(options.Integrations.OfType<AndroidReplayIntegration>());
    }

    [Test]
    public void CloseCallback_DropsTheReplayControllerForTheNextInit()
    {
        var options = new SentryUnityOptions();
        options.Experimental.SessionReplay.OnErrorSampleRate = 1;
        SentryNativeAndroid.Configure(options);

        options.NativeSupportCloseCallback!.Invoke(false);

        // The old controller holds the closed bridge: the next Init must create one on its own.
        Assert.IsNull(SentryNativeAndroid.ReplayController);
    }

    // As the SDK's Init registers the options' integrations, and its Close disposes them.
    private static AndroidReplayIntegration[] RegisterReplayIntegrations(SentryUnityOptions options)
    {
        var integrations = options.Integrations.OfType<AndroidReplayIntegration>().ToArray();
        foreach (var integration in integrations)
        {
            integration.Register(DisabledHub.Instance, options);
        }

        return integrations;
    }

    private static void Dispose(AndroidReplayIntegration[] integrations)
    {
        foreach (var integration in integrations)
        {
            integration.Dispose();
        }
    }
}
