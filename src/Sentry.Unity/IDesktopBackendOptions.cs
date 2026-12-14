namespace Sentry.Unity;

/// <summary>
/// The desktop crash backends, as both <see cref="SentryUnityOptions"/> and the options asset hold them. The obsolete
/// <see cref="ExperimentalSentryUnityOptions"/> backend properties forward to them.
/// </summary>
internal interface IDesktopBackendOptions
{
    MacosBackend MacosBackend { get; set; }
    WindowsBackend WindowsBackend { get; set; }
    LinuxBackend LinuxBackend { get; set; }
}
