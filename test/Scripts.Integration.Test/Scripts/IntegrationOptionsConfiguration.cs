using System;
using System.Collections.Generic;
using System.IO;
using Sentry;
using Sentry.Extensibility;
using Sentry.Unity;
using UnityEngine;

public class IntegrationOptionsConfiguration : SentryOptionsConfiguration
{
    public override void Configure(SentryUnityOptions options)
    {
        Debug.Log("Sentry: IntegrationOptionsConfig::Configure() called");

        // DSN is baked into SentryOptions.asset at build time by configure-sentry.ps1
        // which passes the SENTRY_DSN env var to ConfigureOptions via the -dsn argument.
        // At test-run time, Integration.Tests.ps1 also reads SENTRY_DSN to verify events.

        options.Environment = "integration-test";
        options.Release = "sentry-unity-test@1.0.0";
        options.Distribution = "test-dist";

        options.AttachScreenshot = true;
        options.Debug = true;
        options.DiagnosticLevel = SentryLevel.Debug;
        options.DiagnosticLogger = Logger.Instance;
        options.TracesSampleRate = 1.0d;

        options.EnableLogs = true;

        // No custom HTTP handler -- events go to real sentry.io

        // Filtering test output from breadcrumbs
        options.AddBreadcrumbsForLogType = new Dictionary<LogType, bool>
        {
            { LogType.Error, true },
            { LogType.Assert, true },
            { LogType.Warning, true },
            { LogType.Log, false },
            { LogType.Exception, true },
        };

        // Disable ANR to avoid test interference
#pragma warning disable CS0618 // Type or member is obsolete
        options.DisableAnrIntegration();
#pragma warning restore CS0618 // Type or member is obsolete

        // App hang tracking is on only for the app hang test: on a slow device the 2s watchdog also fires
        // in the other tests, and its hang event carries their tags (a second event for the crash ID, say).
#if UNITY_EDITOR && UNITY_ANDROID
        // At build time there is no test argument. The Android build-time initialization leg bakes this value
        // into the manifest for every test, and its app hang test needs it on.
        options.EnableAppHangTracking = true;
#else
        options.EnableAppHangTracking = IntegrationTester.GetTestArg() == "app-hang-capture";
#endif
        options.AppHangTimeout = TimeSpan.FromSeconds(2);

        // Runtime initialization for integration tests
        options.AndroidNativeInitializationType = NativeInitializationType.Runtime;
        options.IosNativeInitializationType = NativeInitializationType.Runtime;

        options.Experimental.MacosBackend = MacosBackend.Cocoa;
        options.Experimental.WindowsBackend = WindowsBackend.Crashpad;
        options.Experimental.LinuxBackend = LinuxBackend.Breakpad;

        Debug.Log("Sentry: IntegrationOptionsConfig::Configure() finished");
    }
}
