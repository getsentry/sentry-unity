using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Sentry.Unity.Editor;

/// <summary>
/// Warns on a player build when the options, after the options configuration script ran, set the obsolete
/// SendDefaultPii, which has no effect.
/// </summary>
internal class SendDefaultPiiBuildPreProcess : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report) => Warn(SentryScriptableObject.LoadOptions(isBuilding: true));

    /// <returns>Whether the warning was logged.</returns>
    internal static bool Warn(SentryUnityOptions? options, ILogger? logger = null)
    {
#pragma warning disable CS0618 // Read only to point to its replacement
        if (options is null || !options.SendDefaultPii)
#pragma warning restore CS0618
        {
            return false;
        }

        (logger ?? Debug.unityLogger).Log(LogType.Warning, UnityLogger.LogTag,
            "SendDefaultPii has no effect, and the build collects no user info from it. Remove SendDefaultPii from " +
            "your options configuration. To collect user info, call " +
            "options.ConfigureDataCollection(dataCollection => dataCollection.UserInfo = true) there instead, or turn " +
            "on 'Collect user info' in the Sentry window's Enrichment tab.");
        return true;
    }
}
