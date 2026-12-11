using System;
using Sentry.Integrations;
using UnityEngine.SceneManagement;

namespace Sentry.Unity.Integrations;

internal class SceneManagerIntegration : ISdkIntegration, IDisposable
{
    private readonly ISceneManager _sceneManager;
    private Action<SceneAdapter, LoadSceneMode>? _onSceneLoaded;
    private Action<SceneAdapter>? _onSceneUnloaded;
    private Action<SceneAdapter, SceneAdapter>? _onActiveSceneChanged;

    public SceneManagerIntegration() : this(SceneManagerAdapter.Instance)
    {
    }

    internal SceneManagerIntegration(ISceneManager sceneManager) => _sceneManager = sceneManager;

    public void Register(IHub hub, SentryOptions options)
    {
        _onSceneLoaded = OnSceneManagerOnSceneLoaded;
        _onSceneUnloaded = SceneManagerOnSceneUnloaded;
        _onActiveSceneChanged = SceneManagerOnActiveSceneChanged;
        _sceneManager.SceneLoaded += _onSceneLoaded;
        _sceneManager.SceneUnloaded += _onSceneUnloaded;
        _sceneManager.ActiveSceneChanged += _onActiveSceneChanged;

        void OnSceneManagerOnSceneLoaded(SceneAdapter scene, LoadSceneMode mode)
        {
            // In case Hub is disabled, avoid allocations below
            if (!hub.IsEnabled)
            {
                return;
            }

            hub.AddBreadcrumb(
                message: $"Scene '{scene.Name}' was loaded",
                category: "scene.loaded");
        }

        void SceneManagerOnSceneUnloaded(SceneAdapter scene)
        {
            // In case Hub is disabled, avoid allocations below
            if (!hub.IsEnabled)
            {
                return;
            }

            hub.AddBreadcrumb(
                message: $"Scene '{scene.Name}' was unloaded",
                category: "scene.unloaded");
        }

        void SceneManagerOnActiveSceneChanged(SceneAdapter fromScene, SceneAdapter toScene)
        {
            // In case Hub is disabled, avoid allocations below
            if (!hub.IsEnabled)
            {
                return;
            }

            hub.AddBreadcrumb(
                message: fromScene.Name == null
                    ? $"Changed active scene to '{toScene.Name}'"
                    : $"Changed active scene '{fromScene.Name}' to '{toScene.Name}'",
                category: "scene.changed");
        }
    }

    public void Dispose()
    {
        _sceneManager.SceneLoaded -= _onSceneLoaded;
        _sceneManager.SceneUnloaded -= _onSceneUnloaded;
        _sceneManager.ActiveSceneChanged -= _onActiveSceneChanged;
        _onSceneLoaded = null;
        _onSceneUnloaded = null;
        _onActiveSceneChanged = null;
    }
}
