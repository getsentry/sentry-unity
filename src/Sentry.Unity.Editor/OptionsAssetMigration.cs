using UnityEditor;
using UnityEngine;

namespace Sentry.Unity.Editor;

/// <summary>
/// Saves the options asset once after loading changed options saved in an older format, and tells the user what
/// changed.
/// </summary>
[InitializeOnLoad]
internal static class OptionsAssetMigration
{
    // The asset database can't be used while the Editor is still loading; delayCall runs once it's done.
    static OptionsAssetMigration() =>
        EditorApplication.delayCall += () => Migrate(ScriptableSentryUnityOptions.GetConfigPath());

    /// <summary>
    /// Saves the asset at <paramref name="path"/> when loading it changed options saved in an older format, and logs
    /// one warning with the changes the user should hear about.
    /// </summary>
    /// <returns>Whether the asset was saved.</returns>
    internal static bool Migrate(string path, ILogger? logger = null)
    {
        var options = AssetDatabase.LoadAssetAtPath<ScriptableSentryUnityOptions>(path);
        if (options == null || !options.TakeLoadMigration(out var notes))
        {
            return false;
        }

        EditorUtility.SetDirty(options);
        AssetDatabase.SaveAssetIfDirty(options);

        if (notes.Count > 0)
        {
            (logger ?? Debug.unityLogger).Log(LogType.Warning, UnityLogger.LogTag,
                $"The options asset at '{path}' was updated from an older format: {string.Join(" ", notes)}");
        }

        return true;
    }
}
