using System;
using NUnit.Framework;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Debug = UnityEngine.Debug;
using Sentry.Extensibility;
using Sentry.Unity.Integrations;
using Sentry.Unity.NativeUtils;
using Sentry.Unity.Tests.SharedClasses;
using Sentry.Unity.Tests.Stubs;
using UnityEngine;

namespace Sentry.Unity.Tests;

public class SentryUnitySelfInitializationTests
{
    [TearDown]
    public void TearDown()
    {
        if (SentrySdk.IsEnabled)
        {
            SentrySdk.Close();
        }
    }

    [Test]
    public void AsyncStackTrace()
    {
        var options = new SentryUnityOptions(application: new TestApplication())
        {
            AttachStacktrace = true
        };
        var sut = new SentryStackTraceFactory(options);

        IList<SentryStackFrame> framesSentry = null!;
        StackFrame[] framesManual = null!;
        Task.Run(() =>
        {
            var stackTrace = new StackTrace(true);
            framesManual = stackTrace.GetFrames();

            var sentryStackTrace = sut.Create()!;
            var framesReversed = new System.Collections.Generic.List<SentryStackFrame>(sentryStackTrace.Frames);
            framesReversed.Reverse();
            framesSentry = framesReversed;
            return 42; // returning a value here messes up a stack trace
        }).Wait();

        Debug.Log("Manually captured stack trace:");
        foreach (var frame in framesManual)
        {
            Debug.Log($"  {frame} in {frame.GetMethod()?.DeclaringType?.FullName}");
        }

        Debug.Log("");

        Debug.Log("Sentry captured stack trace:");
        foreach (var frame in framesSentry)
        {
            Debug.Log($"  {frame.Function} in {frame.Module} from ({frame.Package})");
        }

        // Sentry captured frame must be cleaned up - the return type removed from the module (method name)
        Assert.AreEqual("System.Threading.Tasks.Task`1", framesSentry[0].Module);

        // Sanity check - the manually captured stack frame must contain the wrong format method
        Assert.IsTrue(framesManual[1].GetMethod()?.DeclaringType?.FullName?.StartsWith("System.Threading.Tasks.Task`1[[System.Int32"));
    }

    [Test]
    public void SentryUnity_OptionsValid_Initializes()
    {
        var options = new SentryUnityOptions(application: new TestApplication())
        {
            Dsn = SentryTests.TestDsn
        };
        SentrySdk.Init(options);

        Assert.IsTrue(SentrySdk.IsEnabled);
    }

    [Test]
    public void SentryUnity_FilterBadGatewayExceptionsDisabled_RemovesBadGatewayFilter()
    {
        var options = new SentryUnityOptions(application: new TestApplication())
        {
            Dsn = SentryTests.TestDsn,
            FilterBadGatewayExceptions = false
        };

        SentrySdk.Init(options);

        var exceptionFiltersPropertyInfo = typeof(SentryOptions).GetProperty("ExceptionFilters", BindingFlags.NonPublic | BindingFlags.Instance);
        var filters = (List<IExceptionFilter>)exceptionFiltersPropertyInfo!.GetValue(options);
        Assert.That(filters.OfType<UnityBadGatewayExceptionFilter>(), Is.Empty);
    }

    [Test]
    public void LastEventId_EventCaptured_ReturnsCapturedEventId()
    {
        var options = new SentryUnityOptions(application: new TestApplication())
        {
            Dsn = SentryTests.TestDsn,
            CreateHttpMessageHandler = () => new TestHttpClientHandler("LastEventIdTest")
        };
        SentrySdk.Init(options);

        var capturedId = SentrySdk.CaptureMessage("test message");

        Assert.AreNotEqual(SentryId.Empty, capturedId);
        Assert.AreEqual(capturedId, SentrySdk.LastEventId);
    }

    [Test]
    public void SentryUnity_OptionsInvalid_DoesNotInitialize()
    {
        var options = new SentryUnityOptions(application: new TestApplication());

        // Even tho the defaults are set the DSN is missing making the options invalid for initialization
        SentrySdk.Init(options);

        Assert.IsFalse(SentrySdk.IsEnabled);
    }

    [Test]
    public void Init_WhileRunning_ReplacesTheRunningSdk()
    {
        var sentByFirst = 0;
        var firstOptions = new SentryUnityOptions(application: new TestApplication()) { Dsn = SentryTests.TestDsn };
        firstOptions.SetBeforeSend((e, _) =>
        {
            sentByFirst++;
            return null;
        });
        SentrySdk.Init(firstOptions);
        var firstHub = Sentry.SentrySdk.CurrentHub;

        var sentBySecond = 0;
        var secondOptions = new SentryUnityOptions(application: new TestApplication()) { Dsn = SentryTests.TestDsn };
        secondOptions.SetBeforeSend((e, _) =>
        {
            sentBySecond++;
            return null;
        });
        SentrySdk.Init(secondOptions);

        SentrySdk.CaptureMessage("sent after the second init");

        Assert.IsTrue(SentrySdk.IsEnabled);
        Assert.IsFalse(firstHub.IsEnabled);
        Assert.AreEqual(0, sentByFirst);
        Assert.AreEqual(1, sentBySecond);
    }

    [Test]
    public void Init_WhileRunning_DropsTheScope()
    {
        SentrySdk.Init(new SentryUnityOptions(application: new TestApplication()) { Dsn = SentryTests.TestDsn });
        SentrySdk.ConfigureScope(scope => scope.SetTag("first_init", "true"));

        SentrySdk.Init(new SentryUnityOptions(application: new TestApplication()) { Dsn = SentryTests.TestDsn });

        SentrySdk.ConfigureScope(scope => Assert.IsFalse(scope.Tags.ContainsKey("first_init")));
    }

    [Test]
    public void Init_WhileRunning_ClosesTheNativeSdkForARestart()
    {
        bool? restarting = null;
        var options = new SentryUnityOptions(application: new TestApplication()) { Dsn = SentryTests.TestDsn };
        options.NativeSupportCloseCallback = r => restarting = r;
        SentrySdk.Init(options);

        SentrySdk.Init(new SentryUnityOptions(application: new TestApplication()) { Dsn = SentryTests.TestDsn });

        Assert.AreEqual(true, restarting);
    }

    [Test]
    public void Init_WhileRunningWithDisabledOptions_LeavesTheNativeSdkClosed()
    {
        SentrySdk.Init(new SentryUnityOptions(application: new TestApplication()) { Dsn = SentryTests.TestDsn });

        var platformConfigured = false;
        var originalPlatformConfiguration = SentryPlatformServices.PlatformConfiguration;
        SentryPlatformServices.PlatformConfiguration = _ => platformConfigured = true;
        try
        {
            SentrySdk.Init(new SentryUnityOptions(application: new TestApplication())
            {
                Dsn = SentryTests.TestDsn,
                Enabled = false
            });
        }
        finally
        {
            SentryPlatformServices.PlatformConfiguration = originalPlatformConfiguration;
        }

        Assert.IsFalse(platformConfigured);
        Assert.IsFalse(SentrySdk.IsEnabled);
    }

    [Test]
    public void Init_SameOptionsTwice_AddsTheProcessorsOnce()
    {
        var options = new SentryUnityOptions(application: new TestApplication())
        {
            Dsn = SentryTests.TestDsn,
            AttachViewHierarchy = true
        };

        SentrySdk.Init(options);
        SentrySdk.Init(options);

        Assert.AreEqual(1, options.EventProcessors.Count(p => p.Type == typeof(ViewHierarchyEventProcessor)));
    }

    [Test]
    public void Init_AfterClose_InitializesAgain()
    {
        SentrySdk.Init(new SentryUnityOptions(application: new TestApplication()) { Dsn = SentryTests.TestDsn });
        SentrySdk.Close();
        Assert.IsFalse(SentrySdk.IsEnabled);

        SentrySdk.Init(new SentryUnityOptions(application: new TestApplication()) { Dsn = SentryTests.TestDsn });

        Assert.IsTrue(SentrySdk.IsEnabled);
    }

    [Test]
    public void Init_AfterSdkClosedOnQuit_InitializesAgain()
    {
        SentrySdk.Init(new SentryUnityOptions(application: new TestApplication()) { Dsn = SentryTests.TestDsn });
        var closedHub = Sentry.SentrySdk.CurrentHub;

        // Quitting closes the hub but keeps the Unity SDK, as when the Editor leaves play mode with domain reload off.
        Sentry.SentrySdk.Close();
        Assert.IsFalse(SentrySdk.IsEnabled);

        SentrySdk.Init(new SentryUnityOptions(application: new TestApplication()) { Dsn = SentryTests.TestDsn });

        Assert.IsTrue(SentrySdk.IsEnabled);
        Assert.AreNotSame(closedHub, Sentry.SentrySdk.CurrentHub);
    }

    [Test]
    public void GetLastRunState_WithoutInit_ReturnsUnknown()
    {
        // Make sure SDK is closed
        SentrySdk.Close();

        // Act
        var result = SentrySdk.GetLastRunState();

        // Assert
        Assert.AreEqual(SentrySdk.CrashedLastRun.Unknown, result);
    }

    [Test]
    public void GetLastRunState_WhenCrashed_ReturnsCrashed()
    {
        // Arrange
        var options = new SentryUnityOptions(application: new TestApplication())
        {
            Dsn = SentryTests.TestDsn,
            CrashedLastRun = () => true // Mock crashed state
        };

        // Act
        SentrySdk.Init(options);
        var result = SentrySdk.GetLastRunState();

        // Assert
        Assert.AreEqual(SentrySdk.CrashedLastRun.Crashed, result);
    }

    [Test]
    public void GetLastRunState_WhenNotCrashed_ReturnsDidNotCrash()
    {
        // Arrange
        var options = new SentryUnityOptions(application: new TestApplication())
        {
            Dsn = SentryTests.TestDsn,
            CrashedLastRun = () => false // Mock non-crashed state
        };

        // Act
        SentrySdk.Init(options);
        var result = SentrySdk.GetLastRunState();

        // Assert
        Assert.AreEqual(SentrySdk.CrashedLastRun.DidNotCrash, result);
    }

    [Test]
    public void GetLastRunState_WithNullDelegate_ReturnsUnknown()
    {
        // Arrange
        var options = new SentryUnityOptions(application: new TestApplication())
        {
            Dsn = SentryTests.TestDsn,
            CrashedLastRun = null // Explicitly set to null
        };

        // Act
        SentrySdk.Init(options);
        var result = SentrySdk.GetLastRunState();

        // Assert
        Assert.AreEqual(SentrySdk.CrashedLastRun.Unknown, result);
    }

    [Test]
    public void CaptureFeedback_AddScreenshot_AddsScreenshotNextToHintAttachments()
    {
        SentryHint? sentHint = null;
        var options = new SentryUnityOptions(application: new TestApplication()) { Dsn = SentryTests.TestDsn };
        options.SetBeforeSendFeedback((_, hint) =>
        {
            sentHint = hint;
            return null;
        });
        SentrySdk.Init(options);

        var hint = SentryHint.WithAttachments(new SentryAttachment(AttachmentType.Default,
            new ByteAttachmentContent(new byte[] { 1 }), "log.txt", "text/plain"));
        SentrySdk.CaptureFeedback("The bugs are too friendly", hint: hint, addScreenshot: true);

        Assert.IsNotNull(sentHint);
        CollectionAssert.AreEquivalent(new[] { "log.txt", "screenshot.jpg" },
            sentHint!.Attachments.Select(attachment => attachment.FileName));
    }

    [Test]
    public void ConfigureUnsupportedPlatformFallbacks()
    {
        var options = new SentryUnityOptions(application: new TestApplication())
        {
            DisableFileWrite = false,
            AutoSessionTracking = true
        };
        // Picking obsolete CloudRendering because it won't accidentally be supported
#pragma warning disable CS0618 // CloudRendering obsolete
        const RuntimePlatform unsupportedPlatform = RuntimePlatform.CloudRendering;
#pragma warning restore CS0618 // CloudRendering is obsolete

        SentryUnitySdk.ConfigureUnsupportedPlatformFallbacks(options, unsupportedPlatform);

        Assert.IsTrue(options.DisableFileWrite);
        Assert.IsFalse(options.AutoSessionTracking);
        Assert.IsTrue(options.BackgroundWorker is WebBackgroundWorker);
    }
}
