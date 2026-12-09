using System;
using UnityEditor;
using UnityEngine;

namespace Sentry.Unity.Editor.ConfigurationWindow;

internal static class LoggingTab
{
    private const float MatrixColumnWidth = 110;
    private const float ToggleSize = 16;

    internal static void Display(ScriptableSentryUnityOptions options)
    {
        {
            GUILayout.Label("Debug.Log forwarding", EditorStyles.boldLabel);

            EditorGUI.indentLevel++;

            MatrixHeader(
                new GUIContent("Breadcrumbs",
                    "Adds the message as a breadcrumb, attached to the events sent after it."),
                new GUIContent("Structured Logs", "Sends the message to Sentry as a structured log."));

            (options.BreadcrumbsForLogs, options.StructuredLogOnDebugLog) = MatrixRow(
                new GUIContent("Debug.Log", "How the SDK forwards 'Debug.Log' messages to Sentry."),
                options.BreadcrumbsForLogs, options.StructuredLogOnDebugLog);
            (options.BreadcrumbsForWarnings, options.StructuredLogOnDebugLogWarning) = MatrixRow(
                new GUIContent("Debug.LogWarning", "How the SDK forwards 'Debug.LogWarning' messages to Sentry."),
                options.BreadcrumbsForWarnings, options.StructuredLogOnDebugLogWarning);
            (options.BreadcrumbsForAsserts, options.StructuredLogOnDebugLogAssertion) = MatrixRow(
                new GUIContent("Debug.LogAssertion", "How the SDK forwards 'Debug.LogAssertion' messages to Sentry."),
                options.BreadcrumbsForAsserts, options.StructuredLogOnDebugLogAssertion);
            (options.BreadcrumbsForErrors, options.StructuredLogOnDebugLogError) = MatrixRow(
                new GUIContent("Debug.LogError", "How the SDK forwards 'Debug.LogError' messages to Sentry."),
                options.BreadcrumbsForErrors, options.StructuredLogOnDebugLogError);
            (_, options.StructuredLogOnDebugLogException) = MatrixRow(
                new GUIContent("Debug.LogException", "How the SDK forwards 'Debug.LogException' messages to Sentry."),
                null, options.StructuredLogOnDebugLogException);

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

    private static void MatrixHeader(GUIContent breadcrumbs, GUIContent structuredLogs)
    {
        var (_, breadcrumbsColumn, structuredLogsColumn) = MatrixColumns();
        var style = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
        GUI.Label(breadcrumbsColumn, breadcrumbs, style);
        GUI.Label(structuredLogsColumn, structuredLogs, style);
    }

    // Draws one log type's row. Without a breadcrumbs value, the Breadcrumbs cell is shown ticked and disabled: the
    // .NET SDK adds the breadcrumbs for exceptions when it captures them.
    private static (bool breadcrumbs, bool structuredLog) MatrixRow(GUIContent label, bool? breadcrumbs,
        bool structuredLog)
    {
        var (labelColumn, breadcrumbsColumn, structuredLogsColumn) = MatrixColumns();
        EditorGUI.LabelField(labelColumn, label);

        var indentLevel = EditorGUI.indentLevel;
        EditorGUI.indentLevel = 0;

        if (breadcrumbs is { } value)
        {
            breadcrumbs = EditorGUI.Toggle(Centered(breadcrumbsColumn), value);
        }
        else
        {
            EditorGUI.BeginDisabledGroup(true);
            EditorGUI.Toggle(Centered(breadcrumbsColumn), true);
            EditorGUI.EndDisabledGroup();
            GUI.Label(breadcrumbsColumn, new GUIContent(string.Empty,
                "Breadcrumbs for exceptions are added by the .NET SDK when it captures them."));
        }

        structuredLog = EditorGUI.Toggle(Centered(structuredLogsColumn), structuredLog);

        EditorGUI.indentLevel = indentLevel;
        return (breadcrumbs ?? false, structuredLog);
    }

    private static (Rect label, Rect breadcrumbs, Rect structuredLogs) MatrixColumns()
    {
        var row = EditorGUILayout.GetControlRect();
        var label = new Rect(row.x, row.y, EditorGUIUtility.labelWidth, row.height);
        var breadcrumbs = new Rect(label.xMax, row.y, MatrixColumnWidth, row.height);
        var structuredLogs = new Rect(breadcrumbs.xMax, row.y, MatrixColumnWidth, row.height);
        return (label, breadcrumbs, structuredLogs);
    }

    private static Rect Centered(Rect column)
        => new(column.x + (column.width - ToggleSize) / 2, column.y, ToggleSize, column.height);
}
