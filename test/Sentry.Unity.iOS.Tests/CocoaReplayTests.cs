using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sentry.Extensibility;
using Sentry.Unity.Tests.SharedClasses;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sentry.Unity.iOS.Tests;

public class CocoaReplayTests
{
    private FakeCocoaReplay _replay = null!;
    private TestLogger _logger = null!;
    private SentryUnityOptions _options = null!;
    private readonly List<CocoaReplayIntegration> _integrations = new();

    [SetUp]
    public void SetUp()
    {
        _replay = new FakeCocoaReplay();
        _logger = new TestLogger();
        _options = new SentryUnityOptions { Debug = true, DiagnosticLogger = _logger };
        // In the foreground, as the game starts: an Editor without focus reports a pause, e.g. in batch mode.
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);
    }

    [TearDown]
    public void TearDown()
    {
        _options.NativeSupportCloseCallback?.Invoke(false);
        DisposeIntegrations();
    }

    [Test]
    public void Register_SessionSampled_InstallsFrameProviderAndStartsSessionReplay()
    {
        _options.Experimental.SessionReplay.SessionSampleRate = 0.5;
        _options.Experimental.SessionReplay.OnErrorSampleRate = 1;

        SetupAndRegister(() => 0.4);

        CollectionAssert.AreEqual(new[] { "InstallFrameProvider", "Start" }, _replay.Calls);
    }

    [Test]
    public void Register_SessionNotSampledWithOnErrorRate_BuffersReplay()
    {
        _options.Experimental.SessionReplay.SessionSampleRate = 0.5;
        _options.Experimental.SessionReplay.OnErrorSampleRate = 0.1;

        SetupAndRegister(() => 0.5);

        CollectionAssert.AreEqual(new[] { "InstallFrameProvider", "StartBuffering" }, _replay.Calls);
    }

    [Test]
    public void Register_SessionNotSampledWithoutOnErrorRate_StartsNothing()
    {
        _options.Experimental.SessionReplay.SessionSampleRate = 0.5;

        SetupAndRegister(() => 0.9);

        CollectionAssert.AreEqual(new[] { "InstallFrameProvider" }, _replay.Calls);
    }

    [Test]
    public void Register_FrameProviderNotInstalled_LeavesReplayOffLogsErrorAndLinksNoReplay()
    {
        _replay.Installed = false;
        _replay.Captured = true;
        _replay.ReplayId = SentryId.Create().ToString();

        var session = UseReplay();
        SentryMonoBehaviour.Instance.UpdatePauseStatus(true);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);

        Assert.IsNull(session.CaptureReplay(new SentryEvent()));
        Assert.IsNull(session.ActiveReplayId);
        CollectionAssert.AreEqual(new[] { "InstallFrameProvider" }, _replay.Calls);
        Assert.IsTrue(_logger.Logs.Any(log => log.logLevel == SentryLevel.Error));
    }

    [Test]
    public void Register_FrameProviderInstallThrows_LeavesReplayOffLogsErrorAndLinksNoReplay()
    {
        _replay.InstallFrameProviderThrows = true;
        _replay.Captured = true;
        _replay.ReplayId = SentryId.Create().ToString();

        var session = UseReplay();
        SentryMonoBehaviour.Instance.UpdatePauseStatus(true);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);

        Assert.IsNull(session.CaptureReplay(new SentryEvent()));
        CollectionAssert.AreEqual(new[] { "InstallFrameProvider" }, _replay.Calls);
        Assert.IsTrue(_logger.Logs.Any(log => log.logLevel == SentryLevel.Error && log.exception is not null));
    }

    [Test]
    public void Register_StartingReplayThrows_LogsErrorStopsAndLinksNoReplay()
    {
        _options.Experimental.SessionReplay.OnErrorSampleRate = 1;
        _replay.StartBufferingThrows = true;
        _replay.Captured = true;
        _replay.ReplayId = SentryId.Create().ToString();

        var session = Setup(() => 0.5);
        Assert.DoesNotThrow(RegisterIntegrations);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(true);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);

        Assert.IsNull(session.CaptureReplay(new SentryEvent()));
        CollectionAssert.AreEqual(
            new[] { "InstallFrameProvider", "StartBuffering", "CancelFrameRequest", "Stop" }, _replay.Calls);
        Assert.AreEqual(0, RecorderHosts());
        Assert.IsTrue(_logger.Logs.Any(log => log.logLevel == SentryLevel.Error && log.exception is not null));
    }

    [Test]
    public void CanRecord_ReplayOff_ReturnsFalseWithoutLogging()
    {
        Assert.IsFalse(CocoaReplaySession.CanRecord(_options, supportsAsyncGPUReadback: true));
        Assert.IsEmpty(_logger.Logs);
    }

    [Test]
    public void Setup_ReplayOff_ReturnsNullWithoutTouchingReplay()
    {
        // Build-time init: with replay off, no warning that replay is ignored.
        _options.IosNativeInitializationType = NativeInitializationType.BuildTime;

        var session = CocoaReplaySession.Setup(_options, initializedAtRuntime: false, canRecord: false, _replay);

        Assert.IsNull(session);
        CollectionAssert.IsEmpty(_replay.Calls);
        CollectionAssert.IsEmpty(_options.Integrations.OfType<CocoaReplayIntegration>());
        Assert.IsEmpty(_logger.Logs);
    }

    [Test]
    public void Setup_NotInitializedAtRuntime_LogsWarningAndReturnsNull()
    {
        _options.IosNativeInitializationType = NativeInitializationType.BuildTime;
        _options.Experimental.SessionReplay.OnErrorSampleRate = 1;

        var session = CocoaReplaySession.Setup(_options, initializedAtRuntime: false, canRecord: false, _replay);

        Assert.IsNull(session);
        CollectionAssert.IsEmpty(_replay.Calls);
        CollectionAssert.IsEmpty(_options.Integrations.OfType<CocoaReplayIntegration>());
        Assert.IsTrue(_logger.Logs.Any(log =>
            log.logLevel == SentryLevel.Warning &&
            log.message.Contains("Session replay requires the iOS SDK to be initialized at runtime")));
    }

    [Test]
    public void Setup_WithoutAsyncGPUReadback_LogsErrorAndAddsNoIntegration()
    {
        _options.Experimental.SessionReplay.OnErrorSampleRate = 1;

        var canRecord = CocoaReplaySession.CanRecord(_options, supportsAsyncGPUReadback: false);
        var session = CocoaReplaySession.Setup(_options, initializedAtRuntime: true, canRecord, _replay);

        Assert.IsFalse(canRecord);
        Assert.IsNull(session);
        CollectionAssert.IsEmpty(_replay.Calls);
        CollectionAssert.IsEmpty(_options.Integrations.OfType<CocoaReplayIntegration>());
        Assert.IsTrue(_logger.Logs.Any(log =>
            log.logLevel == SentryLevel.Error && log.message.Contains("async GPU readback")));
    }

    [Test]
    public void Setup_RuntimeInitWithReadback_AddsIntegrationWithoutTouchingNative()
    {
        _options.Experimental.SessionReplay.OnErrorSampleRate = 1;

        var canRecord = CocoaReplaySession.CanRecord(_options, supportsAsyncGPUReadback: true);
        var session = CocoaReplaySession.Setup(_options, initializedAtRuntime: true, canRecord, _replay, () => 0.5);

        Assert.IsInstanceOf<CocoaReplaySession>(session);
        Assert.AreEqual(1, _options.Integrations.OfType<CocoaReplayIntegration>().Count());
        CollectionAssert.IsEmpty(_replay.Calls);
    }

    [Test]
    public void ShortBackground_CancelsFrameRequestThenPausesAndResumesReplay()
    {
        _options.AutoSessionTrackingInterval = TimeSpan.FromHours(1);
        UseReplay();

        SentryMonoBehaviour.Instance.UpdatePauseStatus(true);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);

        CollectionAssert.AreEqual(new[] { "InstallFrameProvider", "Start", "CancelFrameRequest", "Pause", "Resume" },
            _replay.Calls);
    }

    [Test]
    public void LongBackground_StopsReplayAndSamplesAnother()
    {
        _options.Experimental.SessionReplay.SessionSampleRate = 0.5;
        _options.Experimental.SessionReplay.OnErrorSampleRate = 1;
        _options.AutoSessionTrackingInterval = TimeSpan.Zero;
        var samples = new Queue<double>(new[] { 0.1, 0.9 });
        SetupAndRegister(samples.Dequeue);

        SentryMonoBehaviour.Instance.UpdatePauseStatus(true);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);

        CollectionAssert.AreEqual(
            new[] { "InstallFrameProvider", "Start", "CancelFrameRequest", "Pause", "Stop", "StartBuffering" },
            _replay.Calls);
    }

    [Test]
    public void CloseCallback_CancelsFrameRequestAndStopsReplay()
    {
        var session = UseReplay();
        _replay.Captured = true;
        _replay.ReplayId = SentryId.Create().ToString();

        CloseSdk();
        SentryMonoBehaviour.Instance.UpdatePauseStatus(true);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);

        CollectionAssert.AreEqual(new[] { "InstallFrameProvider", "Start", "CancelFrameRequest", "Stop" },
            _replay.Calls);
        Assert.IsNull(session.CaptureReplay(new SentryEvent()));
        Assert.AreEqual(0, RecorderHosts());
    }

    [Test]
    public void Dispose_UnhooksPauseAndResume()
    {
        UseReplay();

        DisposeIntegrations();
        SentryMonoBehaviour.Instance.UpdatePauseStatus(true);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);

        CollectionAssert.AreEqual(new[] { "InstallFrameProvider", "Start" }, _replay.Calls);
    }

    // pins existing behaviour
    [Test]
    public void SdkStartedAgainAfterClose_InstallsFrameProviderAgainBeforeTheReplayStarts()
    {
        UseReplay();
        CloseSdk();
        DropEarlierIntegration();
        _replay.Calls.Clear();

        UseReplay();

        CollectionAssert.AreEqual(new[] { "InstallFrameProvider", "Start" }, _replay.Calls);
    }

    [Test]
    public void SecondInit_ReplacesTheIntegrationAndRunsOneReplay()
    {
        _options.Experimental.SessionReplay.OnErrorSampleRate = 1;
        _options.AutoSessionTrackingInterval = TimeSpan.FromHours(1);
        _options.ReplaySession = SetupAndRegister(() => 0.5);

        CloseSdk();
        Assert.IsNull(_options.ReplaySession);
        DropEarlierIntegration();
        CollectionAssert.IsEmpty(_options.Integrations.OfType<CocoaReplayIntegration>());

        _options.Experimental.SessionReplay.SessionSampleRate = 1;
        _options.ReplaySession = SetupAndRegister(() => 0.5);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(true);
        SentryMonoBehaviour.Instance.UpdatePauseStatus(false);

        Assert.IsInstanceOf<CocoaReplaySession>(_options.ReplaySession);
        Assert.AreEqual(1, _options.Integrations.OfType<CocoaReplayIntegration>().Count());
        CollectionAssert.AreEqual(
            new[]
            {
                "InstallFrameProvider", "StartBuffering", "CancelFrameRequest", "Stop",
                "InstallFrameProvider", "Start", "CancelFrameRequest", "Pause", "Resume",
            },
            _replay.Calls);
        Assert.AreEqual(1, RecorderHosts());
    }

    [UnityTest]
    public IEnumerator UnityCapture_TakingFrameRequestFails_CancelsItAndStopsCapturing()
    {
        _replay.TakeFrameRequestThrows = true;
        UseReplay();

        yield return null;
        yield return null;
        yield return null;

        Assert.AreEqual(1, _replay.FrameRequestsPolled);
        CollectionAssert.AreEqual(new[] { "InstallFrameProvider", "Start", "CancelFrameRequest" }, _replay.Calls);
    }

    [UnityTest]
    public IEnumerator UnityCapture_FrameRequestWithoutSize_IsCancelledWithoutCapturing()
    {
        _replay.FrameRequests.Enqueue((1, 0, 0));
        UseReplay();

        yield return null;
        yield return null;
        yield return null;

        CollectionAssert.AreEqual(new[] { "InstallFrameProvider", "Start", "CancelFrameRequest" }, _replay.Calls);
        Assert.Greater(_replay.FrameRequestsPolled, 1);
    }

    [UnityTest]
    public IEnumerator UnityCapture_HostDisabled_CancelsFrameRequestUntilEnabled()
    {
        UseReplay();
        yield return null;
        var host = SentryMonoBehaviour.Instance.GetComponents<UnityReplayRecorderHost>()
            .Single(component => component.Recorder is not null);

        host.enabled = false;
        var polled = _replay.FrameRequestsPolled;
        yield return null;
        yield return null;

        CollectionAssert.AreEqual(new[] { "InstallFrameProvider", "Start", "CancelFrameRequest" }, _replay.Calls);
        Assert.AreEqual(polled, _replay.FrameRequestsPolled);

        host.enabled = true;
        yield return null;
        yield return null;

        Assert.Greater(_replay.FrameRequestsPolled, polled);
    }

    [Test]
    public void CocoaReplaySession_CaptureReplay_ReturnsReplayId()
    {
        var replayId = SentryId.Create();
        _replay.Captured = true;
        _replay.ReplayId = replayId.ToString();
        var sut = new CocoaReplaySession(_replay) { IsRecording = true };

        Assert.AreEqual(replayId, sut.CaptureReplay(new SentryEvent()));
        CollectionAssert.AreEqual(new[] { "Capture" }, _replay.Calls);
    }

    [Test]
    public void CocoaReplaySession_NotCaptured_ReturnsNull()
    {
        _replay.Captured = false;
        _replay.ReplayId = SentryId.Create().ToString();
        var sut = new CocoaReplaySession(_replay) { IsRecording = true };

        Assert.IsNull(sut.CaptureReplay(new SentryEvent()));
    }

    [Test]
    public void CocoaReplaySession_ActiveReplayId_ReadsNativeScope()
    {
        var replayId = SentryId.Create();
        _replay.ReplayId = replayId.ToString();
        var sut = new CocoaReplaySession(_replay) { IsRecording = true };

        Assert.AreEqual(replayId, sut.ActiveReplayId);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("00000000000000000000000000000000")]
    public void CocoaReplaySession_NoReplay_ReturnsNull(string? nativeReplayId)
    {
        _replay.Captured = true;
        _replay.ReplayId = nativeReplayId;
        var sut = new CocoaReplaySession(_replay) { IsRecording = true };

        Assert.IsNull(sut.CaptureReplay(new SentryEvent()));
        Assert.IsNull(sut.ActiveReplayId);
    }

    private CocoaReplaySession UseReplay()
    {
        _options.Experimental.SessionReplay.SessionSampleRate = 1;
        return SetupAndRegister(() => 0);
    }

    private CocoaReplaySession SetupAndRegister(Func<double> random)
    {
        var session = Setup(random);
        RegisterIntegrations();
        return session;
    }

    private CocoaReplaySession Setup(Func<double> random) =>
        CocoaReplaySession.Setup(_options, initializedAtRuntime: true, canRecord: true, _replay, random)!;

    // As the SDK's Init registers the options' integrations, and its Close disposes them.
    private void RegisterIntegrations()
    {
        foreach (var integration in _options.Integrations.OfType<CocoaReplayIntegration>())
        {
            integration.Register(DisabledHub.Instance, _options);
            _integrations.Add(integration);
        }
    }

    // As the SDK closes: the close callbacks, then the integrations are disposed.
    private void CloseSdk()
    {
        _options.NativeSupportCloseCallback?.Invoke(false);
        _options.NativeSupportCloseCallback = null;
        DisposeIntegrations();
    }

    // As the next Init's Configure starts: native support off returns right after it drops the earlier integration.
    private void DropEarlierIntegration()
    {
        _options.IosNativeSupportEnabled = false;
        SentryNativeCocoa.Configure(_options, RuntimePlatform.IPhonePlayer);
        _options.IosNativeSupportEnabled = true;
    }

    private void DisposeIntegrations()
    {
        foreach (var integration in _integrations)
        {
            integration.Dispose();
        }

        _integrations.Clear();
    }

    private static int RecorderHosts() => SentryMonoBehaviour.Instance.GetComponents<UnityReplayRecorderHost>()
        .Count(host => host.Recorder is not null);

    private class FakeCocoaReplay : ICocoaReplay
    {
        public List<string> Calls { get; } = new();
        public bool Captured { get; set; }
        public string? ReplayId { get; set; }

        public void Start() => Calls.Add("Start");
        public bool StartBufferingThrows { get; set; }

        public void StartBuffering()
        {
            Calls.Add("StartBuffering");
            if (StartBufferingThrows)
            {
                throw new InvalidOperationException("Starting the replay failed.");
            }
        }
        public void Pause() => Calls.Add("Pause");
        public void Resume() => Calls.Add("Resume");
        public void Stop() => Calls.Add("Stop");

        public bool Capture()
        {
            Calls.Add("Capture");
            return Captured;
        }

        public string? GetReplayId() => ReplayId;

        public bool Installed { get; set; } = true;
        public bool InstallFrameProviderThrows { get; set; }

        public bool InstallFrameProvider()
        {
            Calls.Add("InstallFrameProvider");
            if (InstallFrameProviderThrows)
            {
                throw new InvalidOperationException("Installing the frame provider failed.");
            }

            return Installed;
        }

        // Requests sentry-cocoa makes, as (id, width, height).
        public Queue<(int, int, int)> FrameRequests { get; } = new();
        public bool TakeFrameRequestThrows { get; set; }
        public int FrameRequestsPolled { get; private set; }

        // Polled every frame while Unity captures: counted, not one of the calls the tests follow.
        public int TakeFrameRequest(out int width, out int height)
        {
            FrameRequestsPolled++;
            if (TakeFrameRequestThrows)
            {
                throw new InvalidOperationException("Taking the frame request failed.");
            }

            var (request, requestWidth, requestHeight) = FrameRequests.Count > 0 ? FrameRequests.Dequeue() : (0, 0, 0);
            width = requestWidth;
            height = requestHeight;
            return request;
        }

        public void DeliverFrame(int request, IntPtr rgba, int width, int height) => Calls.Add("DeliverFrame");
        public void CancelFrameRequest() => Calls.Add("CancelFrameRequest");
    }
}
