using Sentry.Extensibility;
using Sentry.Unity.iOS;
using Sentry.Unity.Native;
using Sentry.Unity.NativeUtils;

namespace Sentry.Unity.MacOS;

internal static class SentryNativeMacos
{
    public static void Configure(SentryUnityOptions options)
    {
        var il2cpp = SentryPlatformServices.UnityInfo.IL2CPP;
        if (options.MacosBackend.Resolve(il2cpp) == MacosBackend.Native)
        {
            SentryNative.Configure(options);
            return;
        }

        if (!il2cpp)
        {
            options.DiagnosticLogger?.LogWarning(
                "Cocoa backend requires IL2CPP on macOS. Native crash reporting is disabled. " +
                "Pick Native or Auto for macOS under Advanced → Native Support (or set MacosBackend), " +
                "or enable IL2CPP.");
            return;
        }

        SentryNativeCocoa.Configure(options);
    }

    public static void Close(SentryUnityOptions? options)
    {
        if (options is null)
        {
            return;
        }

        var il2cpp = SentryPlatformServices.UnityInfo.IL2CPP;
        if (il2cpp && options.MacosBackend.Resolve(il2cpp) == MacosBackend.Cocoa)
        {
            SentryNativeCocoa.Close(options);
        }
    }
}
