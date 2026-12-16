using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sentry.Unity.Integrations;

internal interface IApplication
{
    event Application.LogCallback LogMessageReceived;
    event Action LowMemory;
    event Action Quitting;
    string ActiveSceneName { get; }
    bool IsEditor { get; }
    bool IsDevelopmentBuild { get; }
    string ProductName { get; }
    string Version { get; }
    string BuildGUID { get; }
    string UnityVersion { get; }
    string PersistentDataPath { get; }
    RuntimePlatform Platform { get; }
    NetworkReachability InternetReachability { get; }
}

/// <summary>
/// The <see cref="IApplication"/> backed by Unity's <c>Application</c>.
/// </summary>
internal sealed class ApplicationAdapter : IApplication
{
    public static readonly ApplicationAdapter Instance = new();

    private ApplicationAdapter()
    {
        Application.logMessageReceivedThreaded += OnLogMessageReceived;
        Application.lowMemory += OnLowMemory;
        Application.quitting += OnQuitting;
    }

    public event Application.LogCallback? LogMessageReceived;
    public event Action? LowMemory;

    public event Action? Quitting;

    public string ActiveSceneName => SceneManager.GetActiveScene().name;

    public bool IsEditor => Application.isEditor;

    public bool IsDevelopmentBuild => Debug.isDebugBuild;

    public string ProductName => Application.productName;

    public string Version => Application.version;

    public string BuildGUID => Application.buildGUID;

    public string UnityVersion => Application.unityVersion;

    public string PersistentDataPath => Application.persistentDataPath;

    public RuntimePlatform Platform => Application.platform;

    public NetworkReachability InternetReachability => Application.internetReachability;

    private void OnLogMessageReceived(string condition, string stackTrace, LogType type)
        => LogMessageReceived?.Invoke(condition, stackTrace, type);

    private void OnLowMemory()
        => LowMemory?.Invoke();

    private void OnQuitting()
        => Quitting?.Invoke();
}
