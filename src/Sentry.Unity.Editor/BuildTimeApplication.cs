using System;
using Sentry.Unity.Integrations;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Sentry.Unity.Editor;

/// <summary>
/// The player being built, as the options and the symbol upload see it while the Editor builds it: not the Editor,
/// and a development build when the build is one. Everything else comes from the Editor's
/// <see cref="ApplicationAdapter"/>.
/// </summary>
/// <remarks>
/// Whether the build is a development build is taken from the build's own options, so a scripted
/// <c>BuildPipeline.BuildPlayer</c> call matches the player's <c>Debug.isDebugBuild</c> even when the Development
/// Build checkbox says otherwise. It is recorded before the SDK's other build steps run, and stays until the next
/// build starts or the scripts reload; before the first build, the checkbox decides. Code drawn outside a build
/// reads the checkbox instead. In the Editor, <c>Debug.isDebugBuild</c> is always true, so it can't say what the player will be.
/// </remarks>
internal sealed class BuildTimeApplication : IApplication, IPreprocessBuildWithReport
{
    public static readonly BuildTimeApplication Instance = new();

    private static bool? _currentBuildIsDevelopment;

    private readonly IApplication _editor = ApplicationAdapter.Instance;

    public int callbackOrder => int.MinValue;

    public void OnPreprocessBuild(BuildReport report) => Remember(report.summary.options);

    internal static void Remember(BuildOptions? buildOptions) =>
        _currentBuildIsDevelopment = buildOptions?.HasFlag(BuildOptions.Development);

    public bool IsEditor => false;

    public bool IsDevelopmentBuild => _currentBuildIsDevelopment ?? EditorUserBuildSettings.development;

    public event Application.LogCallback LogMessageReceived
    {
        add => _editor.LogMessageReceived += value;
        remove => _editor.LogMessageReceived -= value;
    }

    public event Action LowMemory
    {
        add => _editor.LowMemory += value;
        remove => _editor.LowMemory -= value;
    }

    public event Action Quitting
    {
        add => _editor.Quitting += value;
        remove => _editor.Quitting -= value;
    }

    public string ActiveSceneName => _editor.ActiveSceneName;
    public string ProductName => _editor.ProductName;
    public string Version => _editor.Version;
    public string BuildGUID => _editor.BuildGUID;
    public string UnityVersion => _editor.UnityVersion;
    public string PersistentDataPath => _editor.PersistentDataPath;
    public RuntimePlatform Platform => _editor.Platform;
    public NetworkReachability InternetReachability => _editor.InternetReachability;
}
