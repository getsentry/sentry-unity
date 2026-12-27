using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace Sentry.Unity;

/// <summary>
/// Experimental options. APIs in this group may change without notice and their default values
/// may change between releases. Set the values you depend on explicitly.
/// </summary>
[Serializable]
public class ExperimentalSentryUnityOptions
{
    // The options these forwarders write to: the SentryUnityOptions or the options asset that holds this instance.
    // Without one, the values stay here.
    [NonSerialized] private IDesktopBackendOptions? _owner;
    [NonSerialized] private MacosBackend _macosBackend;
    [NonSerialized] private WindowsBackend _windowsBackend;
    [NonSerialized] private LinuxBackend _linuxBackend;

    public ExperimentalSentryUnityOptions() { }

    internal ExperimentalSentryUnityOptions(IDesktopBackendOptions owner) => _owner = owner;

    internal void SetOwner(IDesktopBackendOptions owner) => _owner = owner;

    /// <summary>
    /// Forwards to <see cref="SentryUnityOptions.MacosBackend"/>.
    /// </summary>
    [Obsolete("Use SentryUnityOptions.MacosBackend instead. This property will be removed in a future version.")]
    public MacosBackend MacosBackend
    {
        get => _owner?.MacosBackend ?? _macosBackend;
        set
        {
            if (_owner is null)
            {
                _macosBackend = value;
            }
            else
            {
                _owner.MacosBackend = value;
            }
        }
    }

    /// <summary>
    /// Forwards to <see cref="SentryUnityOptions.WindowsBackend"/>.
    /// </summary>
    [Obsolete("Use SentryUnityOptions.WindowsBackend instead. This property will be removed in a future version.")]
    public WindowsBackend WindowsBackend
    {
        get => _owner?.WindowsBackend ?? _windowsBackend;
        set
        {
            if (_owner is null)
            {
                _windowsBackend = value;
            }
            else
            {
                _owner.WindowsBackend = value;
            }
        }
    }

    /// <summary>
    /// Forwards to <see cref="SentryUnityOptions.LinuxBackend"/>.
    /// </summary>
    [Obsolete("Use SentryUnityOptions.LinuxBackend instead. This property will be removed in a future version.")]
    public LinuxBackend LinuxBackend
    {
        get => _owner?.LinuxBackend ?? _linuxBackend;
        set
        {
            if (_owner is null)
            {
                _linuxBackend = value;
            }
            else
            {
                _owner.LinuxBackend = value;
            }
        }
    }

    // Reads the backends that options assets saved before carry under Experimental. They no longer apply: any of them
    // being there sets this, and the options asset says so once on load.
    [SerializeField]
    [FormerlySerializedAs("<MacosBackend>k__BackingField")]
    [FormerlySerializedAs("<WindowsBackend>k__BackingField")]
    [FormerlySerializedAs("<LinuxBackend>k__BackingField")]
    private int _legacyDesktopBackends = -1;

    internal bool TakeLegacyDesktopBackends()
    {
        var found = _legacyDesktopBackends >= 0;
        _legacyDesktopBackends = -1;
        return found;
    }

    // Reads the experimental native app hang tracking switch that options assets saved before carry. The options asset
    // turns App Hang Tracking on once on load when it was on.
    [SerializeField]
    [FormerlySerializedAs("<EnableNativeAppHangTracking>k__BackingField")]
    private bool _legacyNativeAppHangTracking;

    internal bool TakeLegacyNativeAppHangTracking()
    {
        var enabled = _legacyNativeAppHangTracking;
        _legacyNativeAppHangTracking = false;
        return enabled;
    }

    /// <summary>
    /// Session replay on Android and iOS. Off by default.
    /// Set in the Advanced tab's Experimental section of the Sentry configuration window; code can override the values
    /// in the options configuration. The build adds the replay library to the Android project only when replay is
    /// enabled in the options used at build time. Replay needs the native SDK initialized at runtime:
    /// <see cref="SentryUnityOptions.AndroidNativeInitializationType"/> or
    /// <see cref="SentryUnityOptions.IosNativeInitializationType"/> set to
    /// <see cref="NativeInitializationType.Runtime"/>.
    /// </summary>
    [field: SerializeField] public SessionReplayOptions SessionReplay { get; private set; } = new();
}
