using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Sentry.Unity.Editor.ConfigurationWindow;

internal static class AdvancedTab
{
    private static bool UnfoldAutomaticOptions;
    private static bool UnfoldNativeOptions;
    private static bool UnfoldExperimentalOptions;

    internal static void Display(ScriptableSentryUnityOptions options, SentryCliOptions? cliOptions)
    {
        UnfoldAutomaticOptions = EditorGUILayout.BeginFoldoutHeaderGroup(UnfoldAutomaticOptions, "Automatic Behaviour");
        EditorGUI.indentLevel++;
        if (UnfoldAutomaticOptions)
        {
            {
                options.AutoSessionTracking = EditorGUILayout.BeginToggleGroup(
                    new GUIContent("Auto Session Tracking", "Whether the SDK should start and end sessions " +
                                                            "automatically. If the timeout is reached the old session will" +
                                                            "be ended and a new one started."),
                    options.AutoSessionTracking);

                EditorGUI.indentLevel++;
                options.AutoSessionTrackingInterval = EditorGUILayout.IntField(
                    new GUIContent("Timeout [ms]", "The duration of time a session can stay paused " +
                                                           "(i.e. the application has been put in the background) before " +
                                                           "it is considered ended."),
                    options.AutoSessionTrackingInterval);
                options.AutoSessionTrackingInterval = Mathf.Max(0, options.AutoSessionTrackingInterval);
                EditorGUI.indentLevel--;
                EditorGUILayout.EndToggleGroup();
            }

            EditorGUILayout.Space();
            EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
            EditorGUILayout.Space();

            {
                GUILayout.Label("C# Watchdog (Deprecated)", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(
                    "The C# ANR watchdog is deprecated. Use EnableAppHangTracking instead. " +
                    "These settings will be removed in a future version.",
                    MessageType.Warning);

#pragma warning disable CS0618 // Type or member is obsolete
                options.AnrDetectionEnabled = EditorGUILayout.Toggle(
                    new GUIContent("Enable", "Whether the SDK should run the C# main-thread watchdog " +
                                             "to report 'Application Not Responding' events."),
                    options.AnrDetectionEnabled);

                options.AnrTimeout = EditorGUILayout.IntField(
                    new GUIContent("Watchdog Timeout [ms]",
                        "The duration in [ms] for how long the game has to be unresponsive " +
                        "before the C# watchdog reports an ANR event.\nDefault: 5000ms"),
                    options.AnrTimeout);
                options.AnrTimeout = Math.Max(0, options.AnrTimeout);
#pragma warning restore CS0618 // Type or member is obsolete
            }

            EditorGUILayout.Space();
            EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
            EditorGUILayout.Space();

            {
                GUILayout.Label("App Hang Tracking (Experimental)", EditorStyles.boldLabel);

                options.EnableAppHangTracking = EditorGUILayout.Toggle(
                    new GUIContent("Enable",
                        "Enables experimental app hang detection via sentry-cocoa on iOS and macOS with the Cocoa " +
                        "backend, and via sentry-native on Android and native desktop backends. Android requires NDK " +
                        "Integration; macOS requires the Native backend when using sentry-native."),
                    options.EnableAppHangTracking);

                options.AppHangTimeout = EditorGUILayout.IntField(
                    new GUIContent("App Hang Timeout [ms]",
                        "The duration in [ms] for how long the main thread has to be blocked " +
                        "before an app hang is reported. Shared with the experimental native app hang " +
                        "detection.\nDefault: 5000ms"),
                    options.AppHangTimeout);
                options.AppHangTimeout = Math.Max(0, options.AppHangTimeout);
            }

            EditorGUILayout.Space();
            EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
            EditorGUILayout.Space();

            {
                GUILayout.Label("Automatic Exception Filter", EditorStyles.boldLabel);

                options.FilterBadGatewayExceptions = EditorGUILayout.Toggle(
                    new GUIContent("BadGatewayException", "Whether the SDK automatically filters Bad Gateway " +
                                                          "exceptions before they are being sent to Sentry."),
                    options.FilterBadGatewayExceptions);

                options.FilterWebExceptions = EditorGUILayout.Toggle(
                    new GUIContent("WebException", "Whether the SDK automatically filters " +
                                                   "System.Net.WebException before they are being sent to Sentry."),
                    options.FilterWebExceptions);

                options.FilterSocketExceptions = EditorGUILayout.Toggle(
                    new GUIContent("SocketException", "Whether the SDK automatically filters " +
                                                      "System.Net.Sockets.SocketException with error code '10049' from " +
                                                      "being sent to Sentry."),
                    options.FilterSocketExceptions);
            }

            EditorGUILayout.Space();
            EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
            EditorGUILayout.Space();
        }

        EditorGUI.indentLevel--;
        EditorGUILayout.EndFoldoutHeaderGroup();

        UnfoldNativeOptions = EditorGUILayout.BeginFoldoutHeaderGroup(UnfoldNativeOptions, "Native Support");
        EditorGUI.indentLevel++;
        if (UnfoldNativeOptions)
        {
            GUILayout.Label("Desktop", EditorStyles.boldLabel);

            options.WindowsNativeSupportEnabled = EditorGUILayout.Toggle(
                new GUIContent("Windows", "Whether to enable native crashes support on Windows."),
                options.WindowsNativeSupportEnabled);

            options.MacosNativeSupportEnabled = EditorGUILayout.Toggle(
                new GUIContent("macOS", "Whether to enable native crashes support on macOS."),
                options.MacosNativeSupportEnabled);

            options.LinuxNativeSupportEnabled = EditorGUILayout.Toggle(
                new GUIContent("Linux", "Whether to enable native crashes support on Linux."),
                options.LinuxNativeSupportEnabled);

            GUILayout.Label("Mobile", EditorStyles.boldLabel);

            options.IosNativeSupportEnabled = EditorGUILayout.Toggle(
                new GUIContent("iOS", "Whether to enable Native iOS support to capture" +
                                                     "errors written in languages such as Objective-C, Swift, C and C++."),
                options.IosNativeSupportEnabled);

            options.AndroidNativeSupportEnabled = EditorGUILayout.Toggle(
                new GUIContent("Android", "Whether to enable Native Android support to " +
                                                         "capture errors written in languages such as Java, Kotlin, C and C++."),
                options.AndroidNativeSupportEnabled);
            if (options.AndroidNativeSupportEnabled
                            && PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP)
            {
                EditorGUILayout.HelpBox("Android native support requires IL2CPP scripting backend and is currently unsupported on Mono.", MessageType.Warning);
            }

            EditorGUI.indentLevel++;
            EditorGUI.BeginDisabledGroup(!options.AndroidNativeSupportEnabled);
            options.NdkIntegrationEnabled = EditorGUILayout.Toggle(
                new GUIContent("NDK Integration", "Whether to enable NDK Integration to capture" +
                                                  "errors written in languages such C and C++."),
                options.NdkIntegrationEnabled);
            EditorGUI.BeginDisabledGroup(!options.NdkIntegrationEnabled);
            options.NdkScopeSyncEnabled = EditorGUILayout.Toggle(
                new GUIContent("NDK Scope Sync", "Whether the SDK should sync the scope to the NDK layer."),
                options.NdkScopeSyncEnabled);
            EditorGUI.EndDisabledGroup();
            EditorGUI.EndDisabledGroup();
            EditorGUI.indentLevel--;

            GUILayout.Label("Console", EditorStyles.boldLabel);

            options.XboxNativeSupportEnabled = EditorGUILayout.Toggle(
                new GUIContent("Xbox", "Whether to enable native crash support on Xbox."),
                options.XboxNativeSupportEnabled);

            options.PlayStationNativeSupportEnabled = EditorGUILayout.Toggle(
                new GUIContent("PlayStation", "Whether to enable native crash support on PlayStation."),
                options.PlayStationNativeSupportEnabled);

            options.SwitchNativeSupportEnabled = EditorGUILayout.Toggle(
                new GUIContent("Nintendo Switch", "Whether to enable native scope sync support on Nintendo Switch and Switch 2."),
                options.SwitchNativeSupportEnabled);
        }

        EditorGUI.indentLevel--;
        EditorGUILayout.EndFoldoutHeaderGroup();

        EditorGUILayout.Space();
        EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
        EditorGUILayout.Space();

        {
            options.Il2CppLineNumberSupportEnabled = EditorGUILayout.Toggle(
                new GUIContent("IL2CPP line numbers", "Whether the SDK should provide line numbers for thrown " +
                                                       "exceptions in IL2CPP builds. Requires debug symbol upload."),
                options.Il2CppLineNumberSupportEnabled);

            if (options.Il2CppLineNumberSupportEnabled)
            {
                EditorGUILayout.HelpBox(
                    "This cannot add source lines to message events or to Debug.LogException called with a newly " +
                    "constructed exception. Capture a thrown exception to include its stack trace.",
                    MessageType.Info);

                if (cliOptions is not null && !cliOptions.IsValid(null, EditorUserBuildSettings.development))
                {
                    EditorGUILayout.BeginVertical(EditorStyles.helpBox);

                    var errorIcon = EditorGUIUtility.IconContent("console.erroricon").image;
                    var content = new GUIContent("The IL2CPP line number support relies on the Debug Symbol Upload to be enabled and configured." +
                                                 "\nAdditionally, this requires an Auth Token and the Project Name, and the Org Slug unless the token is an organization token." +
                                                 "\nLearn more about how our IL2CPP support works in our docs.", errorIcon);
                    EditorGUILayout.LabelField(content, EditorStyles.wordWrappedLabel);

                    if (GUILayout.Button("Open Documentation", EditorStyles.linkLabel))
                    {
                        Application.OpenURL("https://docs.sentry.io/platforms/unity/configuration/il2cpp/");
                    }

                    EditorGUILayout.EndVertical();
                }
            }
        }

        EditorGUILayout.Space();
        EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
        EditorGUILayout.Space();

        {
            GUILayout.Label("Metrics", EditorStyles.boldLabel);

            GUILayout.Label("EXPERIMENTAL: Auto-collect common game performance metrics and send them to Sentry.",
                EditorStyles.wordWrappedMiniLabel);

            options.AutoFrameMetrics = EditorGUILayout.BeginToggleGroup(
                new GUIContent("Auto Frame Metrics", "Periodically emit frame time, FPS, and CPU thread timings as Sentry metrics."),
                options.AutoFrameMetrics);
            EditorGUI.indentLevel++;

            options.FrameMetricsIntervalSeconds = EditorGUILayout.IntField(
                new GUIContent("Frame Interval (s)", "How often, in seconds, frame metrics are sampled." +
                                                       "\nDefault: 1"),
                options.FrameMetricsIntervalSeconds);
            if (options.FrameMetricsIntervalSeconds < 1)
            {
                options.FrameMetricsIntervalSeconds = 1;
            }

            EditorGUI.indentLevel--;
            EditorGUILayout.EndToggleGroup();

            options.AutoMemoryMetrics = EditorGUILayout.BeginToggleGroup(
                new GUIContent("Auto Memory Metrics", "Periodically emit memory usage as Sentry metrics."),
                options.AutoMemoryMetrics);
            EditorGUI.indentLevel++;
            options.MemoryMetricsIntervalSeconds = EditorGUILayout.IntField(
                new GUIContent("Memory Interval (s)", "How often, in seconds, memory metrics are sampled." +
                                                      "\nDefault: 60"),
                options.MemoryMetricsIntervalSeconds);
            if (options.MemoryMetricsIntervalSeconds < 1)
            {
                options.MemoryMetricsIntervalSeconds = 1;
            }
            EditorGUI.indentLevel--;
            EditorGUILayout.EndToggleGroup();

            options.AutoGcMetrics = EditorGUILayout.BeginToggleGroup(
                new GUIContent("Auto GC Metrics", "Periodically emit garbage-collection counts (per generation) " +
                                                    "as Sentry metrics."),
                options.AutoGcMetrics);
            EditorGUI.indentLevel++;
            options.GcMetricsIntervalSeconds = EditorGUILayout.IntField(
                new GUIContent("GC Interval (s)", "How often, in seconds, GC metrics are sampled." +
                                                  "\nDefault: 60"),
                options.GcMetricsIntervalSeconds);
            if (options.GcMetricsIntervalSeconds < 1)
            {
                options.GcMetricsIntervalSeconds = 1;
            }
            EditorGUI.indentLevel--;
            EditorGUILayout.EndToggleGroup();

            options.AutoNetworkMetrics = EditorGUILayout.BeginToggleGroup(
                new GUIContent("Auto Network Metrics", "Periodically emit basic multiplayer network metrics " +
                                                         "(round-trip time and connected-client count) as Sentry " +
                                                         "metrics. Requires the Netcode for GameObjects package."),
                options.AutoNetworkMetrics);
            EditorGUI.indentLevel++;
            options.NetworkMetricsIntervalSeconds = EditorGUILayout.IntField(
                new GUIContent("Network Interval (s)", "How often, in seconds, the network metrics are sampled." +
                                                       "\nDefault: 10"),
                options.NetworkMetricsIntervalSeconds);
            if (options.NetworkMetricsIntervalSeconds < 1)
            {
                options.NetworkMetricsIntervalSeconds = 1;
            }
            EditorGUI.indentLevel--;
            EditorGUILayout.EndToggleGroup();
        }

        EditorGUILayout.Space();
        EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
        EditorGUILayout.Space();

        UnfoldExperimentalOptions = EditorGUILayout.BeginFoldoutHeaderGroup(UnfoldExperimentalOptions, "Experimental");
        EditorGUI.indentLevel++;
        if (UnfoldExperimentalOptions)
        {
            EditorGUILayout.HelpBox(
                "Experimental options. Behavior and defaults may change between releases. " +
                "Set the values you depend on explicitly.",
                MessageType.Warning);

            using (new EditorGUI.DisabledScope(!options.MacosNativeSupportEnabled))
            {
                options.Experimental.MacosBackend = (MacosBackend)EditorGUILayout.EnumPopup(
                    new GUIContent(
                        "macOS Backend",
                        "Cocoa: uses sentry-cocoa via the Objective-C bridge. Requires IL2CPP.\n" +
                        "Native: uses sentry-native with the new out-of-process crash daemon. " +
                        "Uploads crashes immediately and supports both IL2CPP and Mono."),
                    options.Experimental.MacosBackend);
            }

            using (new EditorGUI.DisabledScope(!options.WindowsNativeSupportEnabled))
            {
                options.Experimental.WindowsBackend = (WindowsBackend)EditorGUILayout.EnumPopup(
                    new GUIContent(
                        "Windows Backend",
                        "Crashpad: ships crashpad_handler.exe as the out-of-process handler.\n" +
                        "Native: uses sentry-native's new out-of-process sentry-crash.exe daemon. " +
                        "Uploads crashes immediately."),
                    options.Experimental.WindowsBackend);
            }

            using (new EditorGUI.DisabledScope(!options.LinuxNativeSupportEnabled))
            {
                options.Experimental.LinuxBackend = (LinuxBackend)EditorGUILayout.EnumPopup(
                    new GUIContent(
                        "Linux Backend",
                        "Breakpad: in-process handler; crashes are uploaded on the next launch.\n" +
                        "Native: uses sentry-native's new out-of-process sentry-crash daemon. " +
                        "Uploads crashes immediately."),
                    options.Experimental.LinuxBackend);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Session Replay", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(
                       !options.AndroidNativeSupportEnabled && !options.IosNativeSupportEnabled))
            {
                var replay = options.Experimental.SessionReplay;
                replay.SessionSampleRate = ReplaySampleRateSlider(
                    "Session Sample Rate",
                    "Android and iOS only. The share of sessions recorded in full, from 0 to 1. Session replay " +
                    "is on when either sample rate is above 0, and needs the native SDK initialized at runtime.",
                    replay.SessionSampleRate);
                replay.OnErrorSampleRate = ReplaySampleRateSlider(
                    "On Error Sample Rate",
                    "Android and iOS only. The share of errors that send a replay of the moments before them, " +
                    "from 0 to 1. Session replay is on when either sample rate is above 0, and needs the native " +
                    "SDK initialized at runtime.",
                    replay.OnErrorSampleRate);
                replay.Quality = (SessionReplayQuality)EditorGUILayout.EnumPopup(
                    new GUIContent("Quality", "The replay's video quality. Higher quality sends larger replays."),
                    replay.Quality);
            }
        }
        EditorGUI.indentLevel--;
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    // The slider works in floats: the value is assigned back only when it moved, so a double isn't rounded on every
    // repaint.
    private static double ReplaySampleRateSlider(string label, string tooltip, double value)
    {
        var current = (float)value;
        var updated = EditorGUILayout.Slider(new GUIContent(label, tooltip), current, 0f, 1f);
        return updated == current ? value : Mathf.Clamp01(updated);
    }
}
