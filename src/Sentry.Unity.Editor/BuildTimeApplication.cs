using System;
using Sentry.Unity.Integrations;
using UnityEngine;

namespace Sentry.Unity.Editor;

/// <summary>
/// The player being built, as the options see it while the Editor builds it: not the Editor, and a development
/// build when the build is one. Everything else comes from the Editor's <see cref="ApplicationAdapter"/>.
/// </summary>
internal sealed class BuildTimeApplication : IApplication
{
    public static readonly BuildTimeApplication Instance = new(ApplicationAdapter.Instance);

    private readonly IApplication _editor;

    private BuildTimeApplication(IApplication editor) => _editor = editor;

    public bool IsEditor => false;

    // In the Editor, Debug.isDebugBuild is always true, so it can't say what the player will be.
    public bool IsDevelopmentBuild => DevelopmentBuildFlag.IsDevelopmentBuild;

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
