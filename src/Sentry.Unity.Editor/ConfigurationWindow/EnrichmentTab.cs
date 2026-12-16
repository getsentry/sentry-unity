using UnityEditor;
using UnityEngine;

namespace Sentry.Unity.Editor.ConfigurationWindow;

internal static class EnrichmentTab
{
    // Which release and environment override boxes the tab shows. A box shows only while its override
    // was saved when the window opened or the tab was selected, so a saved value can be edited or cleared
    // but no new one added: release and environment belong in code, through Options Configuration.
    // Taken once rather than every frame, so a box being edited doesn't vanish when emptied.
    internal readonly struct OverrideBoxes
    {
        public OverrideBoxes(bool release, bool environment)
        {
            Release = release;
            Environment = environment;
        }

        public bool Release { get; }
        public bool Environment { get; }

        internal static OverrideBoxes ForSaved(ScriptableSentryUnityOptions options) => new(
            !string.IsNullOrWhiteSpace(options.ReleaseOverride),
            !string.IsNullOrWhiteSpace(options.EnvironmentOverride));
    }

    internal static void Display(ScriptableSentryUnityOptions options, OverrideBoxes overrideBoxes)
    {
        {
            GUILayout.Label("If the SDK should collect information that identifies the player", EditorStyles.boldLabel);

            options.CollectUserInfo = EditorGUILayout.BeginToggleGroup(
                new GUIContent("Collect user info", "Whether the SDK collects information that identifies the " +
                                                    "player: the device's name and ID, the environment user name " +
                                                    "and the user's IP address, in C# and native events."),
                options.CollectUserInfo);
            EditorGUI.indentLevel++;

            options.IsEnvironmentUser = EditorGUILayout.Toggle(
                new GUIContent("Environment User Name", "Sends the machine's 'Environment.UserName' as the " +
                                                        "user's name. Needs 'Collect user info' on."),
                options.IsEnvironmentUser);

            EditorGUI.indentLevel--;
            EditorGUILayout.EndToggleGroup();
        }

        EditorGUILayout.Space();
        EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
        EditorGUILayout.Space();

        {
            options.AttachScreenshot = EditorGUILayout.BeginToggleGroup(
                new GUIContent("Attach Screenshots to Events", "Try to attach current screenshot on events.\n" +
                                                    "This is an early-access feature and may not work on all platforms (it is explicitly disabled on WebGL).\n" +
                                                    "For C# events, the screenshot is taken at the end of the current or next frame, and none is " +
                                                    "attached in the Editor or in batch mode. It is missing when no frame completes within a second, " +
                                                    "for example while the main thread hangs or the app is paused in the background.\n" +
                                                    "On Windows, with native support enabled, native crashes get a screenshot of the game's window, taken by the " +
                                                    "native SDK when the crash happens (not in batch mode or server builds)."),
                options.AttachScreenshot);
            EditorGUI.indentLevel++;

            options.ScreenshotQuality = (ScreenshotQuality)EditorGUILayout.EnumPopup(
                new GUIContent("Quality", "The resolution quality of the screenshot.\n" +
                                          "'Full': Fully of the current resolution\n" +
                                          "'High': 1080p\n" +
                                          "'Medium': 720p\n" +
                                          "'Low': 480p"),
                options.ScreenshotQuality);

            options.ScreenshotCompression = EditorGUILayout.IntSlider(
                new GUIContent("Compression", "The compression of the screenshot."),
                options.ScreenshotCompression, 1, 100);

            EditorGUI.indentLevel--;
            EditorGUILayout.EndToggleGroup();
        }

        EditorGUILayout.Space();
        EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
        EditorGUILayout.Space();

        {
            options.AttachViewHierarchy = EditorGUILayout.BeginToggleGroup(
                new GUIContent("Attach Hierarchy to Events", "Try to attach the current scene's hierarchy."),
                options.AttachViewHierarchy);
            EditorGUI.indentLevel++;

            options.MaxViewHierarchyRootObjects = EditorGUILayout.IntField(
                new GUIContent("Max Root GameObjects", "Maximum number of captured GameObjects in " +
                                                       "a scene root." +
                                                       "\nDefault: 100"),
                options.MaxViewHierarchyRootObjects);
            if (options.MaxViewHierarchyRootObjects <= 0)
            {
                options.MaxViewHierarchyRootObjects = 0;
            }

            options.MaxViewHierarchyObjectChildCount = EditorGUILayout.IntField(
                new GUIContent("Max Child Count Per Object", "Maximum number of child objects " +
                                                             "captured for each GameObject." +
                                                             "\nDefault: 20"),
                options.MaxViewHierarchyObjectChildCount);
            if (options.MaxViewHierarchyObjectChildCount <= 0)
            {
                options.MaxViewHierarchyObjectChildCount = 0;
            }

            options.MaxViewHierarchyDepth = EditorGUILayout.IntField(
                new GUIContent("Max Depth", "Maximum depth of the hierarchy to capture. " +
                                            "For example, setting 1 will only capture root GameObjects." +
                                            "\nDefault: 10"),
                options.MaxViewHierarchyDepth);
            if (options.MaxViewHierarchyDepth <= 0)
            {
                options.MaxViewHierarchyDepth = 0;
            }

            EditorGUI.indentLevel--;
            EditorGUILayout.EndToggleGroup();
        }

        EditorGUILayout.Space();
        EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
        EditorGUILayout.Space();

        {
            if (!overrideBoxes.Release && !overrideBoxes.Environment)
            {
                EditorGUILayout.LabelField(
                    "Release comes from Player Settings (product name and version); set Release or " +
                    "Environment in code through Options Configuration.",
                    EditorStyles.wordWrappedMiniLabel);
            }

            if (overrideBoxes.Release)
            {
                options.ReleaseOverride = EditorGUILayout.TextField(
                    new GUIContent("Override Release", "By default release is built from the Application info as: " +
                                                       "\"{productName}@{version}+{buildGUID}\". " +
                                                       "\nThis option is an override. Clear it to use the default, " +
                                                       "or set the release in code through Options Configuration."),
                    options.ReleaseOverride);
            }

            if (overrideBoxes.Environment)
            {
                options.EnvironmentOverride = EditorGUILayout.TextField(
                    new GUIContent("Override Environment", "Defaults to 'editor' in the Editor, 'debug' in " +
                                                           "development builds and 'production' otherwise." +
                                                           "\nThis option is an override. Clear it to use the default, " +
                                                           "or set the environment in code through Options Configuration."),
                    options.EnvironmentOverride);
            }
        }

        EditorGUILayout.Space();
        EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), Color.gray);
        EditorGUILayout.Space();

        {
            options.ReportAssembliesMode = (ReportAssembliesMode)EditorGUILayout.EnumPopup(
                new GUIContent("Report Assemblies Mode", "Whether or not to include referenced assemblies " +
                                                         "Version or InformationalVersion in each event sent to sentry."),
                options.ReportAssembliesMode);
        }
    }
}
