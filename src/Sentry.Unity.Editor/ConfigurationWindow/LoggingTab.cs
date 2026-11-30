using System;
using UnityEditor;
using UnityEngine;

namespace Sentry.Unity.Editor.ConfigurationWindow;

internal static class LoggingTab
{
    internal static void Display(ScriptableSentryUnityOptions options)
    {
        {
            GUILayout.Label("Automatically forward logs to Sentry for:", EditorStyles.boldLabel);

            EditorGUI.indentLevel++;

            options.StructuredLogOnDebugLog = EditorGUILayout.Toggle(
                new GUIContent("Debug.Log",
                    "Whether the SDK should forward Debug.Log messages to Sentry structured logging"),
                options.StructuredLogOnDebugLog);
            options.StructuredLogOnDebugLogWarning = EditorGUILayout.Toggle(
                new GUIContent("Debug.LogWarning",
                    "Whether the SDK should forward Debug.LogWarning messages to Sentry structured logging"),
                options.StructuredLogOnDebugLogWarning);
            options.StructuredLogOnDebugLogAssertion = EditorGUILayout.Toggle(
                new GUIContent("Debug.LogAssertion",
                    "Whether the SDK should forward Debug.LogAssertion messages to Sentry structured logging"),
                options.StructuredLogOnDebugLogAssertion);
            options.StructuredLogOnDebugLogError = EditorGUILayout.Toggle(
                new GUIContent("Debug.LogError",
                    "Whether the SDK should forward Debug.LogError messages to Sentry structured logging"),
                options.StructuredLogOnDebugLogError);
            options.StructuredLogOnDebugLogException = EditorGUILayout.Toggle(
                new GUIContent("Debug.LogException",
                    "Whether the SDK should forward Debug.LogException messages to Sentry structured logging"),
                options.StructuredLogOnDebugLogException);

            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space();
        EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
        EditorGUILayout.Space();

        {
            GUILayout.Label("Breadcrumbs", EditorStyles.boldLabel);

            options.AddBreadcrumbsWithStructuredLogs = EditorGUILayout.Toggle(
                new GUIContent("Attach logs as breadcrumbs in addition to sending them as structured logs",
                    "Applies only to the log types forwarded to Sentry as structured logs above: they add " +
                    "breadcrumbs only when this is on. Every other log type follows its own toggle below."),
                options.AddBreadcrumbsWithStructuredLogs);

            EditorGUI.indentLevel++;

            options.BreadcrumbsForLogs = BreadcrumbToggle(options, options.StructuredLogOnDebugLog,
                new GUIContent("Debug.Log", "Whether the SDK automatically adds breadcrumbs 'Debug.Log'."),
                options.BreadcrumbsForLogs);
            options.BreadcrumbsForWarnings = BreadcrumbToggle(options, options.StructuredLogOnDebugLogWarning,
                new GUIContent("Debug.LogWarning", "Whether the SDK automatically adds breadcrumbs for 'Debug.LogWarning'."),
                options.BreadcrumbsForWarnings);
            options.BreadcrumbsForAsserts = BreadcrumbToggle(options, options.StructuredLogOnDebugLogAssertion,
                new GUIContent("Debug.LogAssertion", "Whether the SDK automatically adds breadcrumbs for 'Debug.LogAssertion'."),
                options.BreadcrumbsForAsserts);
            options.BreadcrumbsForErrors = BreadcrumbToggle(options, options.StructuredLogOnDebugLogError,
                new GUIContent("Debug.LogError", "Whether the SDK automatically adds breadcrumbs for 'Debug.LogError'."),
                options.BreadcrumbsForErrors);

            EditorGUILayout.Space();

            options.MaxBreadcrumbs = EditorGUILayout.IntField(
                new GUIContent("Max Breadcrumbs", "Maximum number of breadcrumbs that get captured." +
                                                  "\nDefault: 100"),
                options.MaxBreadcrumbs);
            options.MaxBreadcrumbs = Math.Max(0, options.MaxBreadcrumbs);

            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space();
        EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
        EditorGUILayout.Space();

        {
            GUILayout.Label("CaptureMessage Settings", EditorStyles.boldLabel);
            EditorGUI.indentLevel++;

            options.CaptureLogErrorEvents = EditorGUILayout.Toggle(
                new GUIContent("Capture LogError", "Whether the SDK automatically captures events for 'Debug.LogError'."),
                options.CaptureLogErrorEvents);

            options.AttachStacktrace = EditorGUILayout.Toggle(
                new GUIContent("Attach Stack Trace", "Whether the SDK should include a stack trace for message events, " +
                                                     "including Debug.LogError. IL2CPP line number mapping applies only to " +
                                                     "thrown exceptions."),
                options.AttachStacktrace);

            EditorGUILayout.HelpBox(
                "Message events do not use IL2CPP line number mapping. CaptureMessage stack traces have no source lines. " +
                "Debug.LogError can include lines when Unity 6 source line numbers are enabled in Player Settings.",
                MessageType.Info);

            // Enhanced not supported on IL2CPP so not displaying this for the time being:
            // Options.StackTraceMode = (StackTraceMode) EditorGUILayout.EnumPopup(
            //     new GUIContent("Stacktrace Mode", "Enhanced is the default." +
            //                                       "\n - Enhanced: Include async, return type, args,..." +
            //                                       "\n - Original - Default .NET stack trace format."),
            //     Options.StackTraceMode);

            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space();
        EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
        EditorGUILayout.Space();

        {
            options.EnableErrorEventThrottling = EditorGUILayout.BeginToggleGroup(
                new GUIContent("Enable Error Event Throttling",
                    "Throttles error/exception events based on message and stacktrace to prevent repeated " +
                    "errors from consuming quota. Does not affect breadcrumbs or structured logs by default."),
                options.EnableErrorEventThrottling);

            EditorGUI.indentLevel++;

            options.ThrottleDedupeWindow = EditorGUILayout.IntField(
                new GUIContent("Dedupe Window [ms]",
                    "Time window for deduplicating repeated errors with the same fingerprint." +
                    "\nDefault: 1000"),
                options.ThrottleDedupeWindow);
            options.ThrottleDedupeWindow = Math.Max(0, options.ThrottleDedupeWindow);

            EditorGUI.indentLevel--;
            EditorGUILayout.EndToggleGroup();
        }

        EditorGUILayout.Space();
        EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
        EditorGUILayout.Space();

        // Deprecated Log Debouncing section
        {
            EditorGUILayout.LabelField("Deprecated Settings", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Log Debouncing is deprecated. Please use 'Enable Throttling' above instead. " +
                "These settings will be removed in a future version.",
                MessageType.Warning);

#pragma warning disable CS0618 // Type or member is obsolete
            options.EnableLogDebouncing = EditorGUILayout.BeginToggleGroup(
                new GUIContent("Enable Log Debouncing (Deprecated)", "The SDK debounces log messages of the " +
                                                        "same type if they are more frequent than once per second."),
                options.EnableLogDebouncing);

            EditorGUI.indentLevel++;

            options.DebounceTimeLog = EditorGUILayout.IntField(
                new GUIContent("Log Debounce [ms]", "The time that has to pass between events of " +
                                                    "LogType.Log before the SDK sends it again."),
                options.DebounceTimeLog);
            options.DebounceTimeLog = Math.Max(0, options.DebounceTimeLog);

            options.DebounceTimeWarning = EditorGUILayout.IntField(
                new GUIContent("Warning Debounce [ms]", "The time that has to pass between events of " +
                                                        "LogType.Warning before the SDK sends it again."),
                options.DebounceTimeWarning);
            options.DebounceTimeWarning = Math.Max(0, options.DebounceTimeWarning);

            options.DebounceTimeError = EditorGUILayout.IntField(
                new GUIContent("Error Debounce [ms]", "The time that has to pass between events of " +
                                                      "LogType.Assert, LogType.Exception and LogType.Error before " +
                                                      "the SDK sends it again."),
                options.DebounceTimeError);
            options.DebounceTimeError = Math.Max(0, options.DebounceTimeError);

            EditorGUI.indentLevel--;
            EditorGUILayout.EndToggleGroup();
#pragma warning restore CS0618 // Type or member is obsolete
        }
    }

    // A log type sent as a structured log adds breadcrumbs only with "Attach logs as breadcrumbs" on, so its
    // breadcrumb toggle is greyed out while that is off.
    private static bool BreadcrumbToggle(ScriptableSentryUnityOptions options, bool sentAsStructuredLog,
        GUIContent label, bool value)
    {
        EditorGUI.BeginDisabledGroup(sentAsStructuredLog && !options.AddBreadcrumbsWithStructuredLogs);
        value = EditorGUILayout.Toggle(label, value);
        EditorGUI.EndDisabledGroup();
        return value;
    }
}
