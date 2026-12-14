using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Sentry.Unity.Editor;

/// <summary>
/// Whether the player being built is a development build, for the options the build bakes into the native SDKs.
/// </summary>
/// <remarks>
/// Taken from the build's own options, so a scripted <c>BuildPipeline.BuildPlayer</c> call matches the player's
/// <c>Debug.isDebugBuild</c> even when the Development Build checkbox says otherwise. It runs before the SDK's
/// other build steps; outside a build it falls back to the checkbox.
/// </remarks>
internal class DevelopmentBuildFlag : IPreprocessBuildWithReport
{
    private static bool? _currentBuild;

    public int callbackOrder => int.MinValue;

    public void OnPreprocessBuild(BuildReport report) => Remember(report.summary.options);

    internal static void Remember(BuildOptions? buildOptions) =>
        _currentBuild = buildOptions?.HasFlag(BuildOptions.Development);

    internal static bool IsDevelopmentBuild => _currentBuild ?? EditorUserBuildSettings.development;
}
