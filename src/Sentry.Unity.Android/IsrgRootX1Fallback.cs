using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Sentry.Extensibility;
using UnityEngine;

namespace Sentry.Unity.Android;

/// <summary>
/// sentry.io's certificates chain to ISRG Root X1 (Let's Encrypt), which Android 7.1 (API 25) and older may lack.
/// On those devices, the SDK's own uploads to sentry.io get a handler that also trusts a bundled copy of that root.
/// The game's own traffic is not affected.
/// </summary>
internal static class IsrgRootX1Fallback
{
    // Android 7.1.1 added ISRG Root X1; API 25 also covers Android 7.1, which lacks it.
    private const int LastSdkIntWithoutIsrgRootX1 = 25;

    // SHA-256 of the DER of ISRG Root X1.
    internal const string RootSha256 = "96BCEC06264976F37460779ACF28C5A7CFE8A3C0AAE11A8FFCEE05C0BDDF08C6";

    // https://letsencrypt.org/certs/isrgrootx1.pem
    internal const string RootPem =
        "-----BEGIN CERTIFICATE-----\n" +
        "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\n" +
        "-----END CERTIFICATE-----\n";

    private static readonly Lazy<byte[]?> VerifiedRootDer = new(LoadVerifiedRootDer);
    private static readonly object VerifierLock = new();
    internal static IChainVerifier? SharedVerifier;

    /// <summary>
    /// Builds the checker that verifies chains with Android's trust manager; it sets that up with JNI, so it gets
    /// called on the SDK's JNI thread, at init. Replaced in tests.
    /// </summary>
    internal static Func<byte[], IDiagnosticLogger?, IChainVerifier> TrustManagerVerifierFactory =
        (rootDer, logger) => new AndroidTrustManagerChainVerifier(rootDer, logger);

    /// <summary>
    /// Attaches the SDK's JNI thread. Replaced in tests.
    /// </summary>
    internal static IAndroidJNI Jni = AndroidJNIAdapter.Instance;

    /// <summary>
    /// The logger of the shared verifier's JNI thread: the latest options' logger the fallback was applied with.
    /// </summary>
    internal static readonly ForwardingLogger SharedVerifierLogger = new();

    /// <summary>
    /// Reads the device's <c>Build.VERSION.SDK_INT</c>; <c>null</c> when it can't be read. Replaced in tests.
    /// </summary>
    internal static Func<int?> SdkIntReader = ReadSdkInt;

    /// <summary>
    /// Gives the SDK's own uploads a handler that also trusts ISRG Root X1, when <see cref="ShouldApply"/> says so.
    /// </summary>
    internal static void Apply(SentryUnityOptions options)
    {
        var logger = options.DiagnosticLogger;
        try
        {
            // Set by an earlier init with these options: decide again for the current DSN.
            if (options.CreateHttpMessageHandler?.Target is IsrgRootX1CertificateValidator)
            {
                options.CreateHttpMessageHandler = null;
            }

            if (!ShouldApply(options, SdkIntReader))
            {
                return;
            }

            var host = GetSentrySaasHost(options.Dsn)!;
            if (GetRootDer(logger) is null)
            {
                return;
            }

            var validator = new IsrgRootX1CertificateValidator(GetSharedVerifier(logger), host, logger);
            options.CreateHttpMessageHandler = validator.CreateHandler;

            logger?.LogDebug("Android 7.1 or older with a sentry.io DSN: the SDK's uploads also trust the bundled ISRG Root X1.");
        }
        catch (Exception e)
        {
            logger?.LogError(e, "Failed to set up trust of the bundled ISRG Root X1.");
        }
    }

    /// <summary>
    /// Whether the fallback applies: the game has not set <c>CreateHttpMessageHandler</c>, the DSN host is sentry.io
    /// or a subdomain of it, and the device runs Android 7.1 (API 25) or older.
    /// </summary>
    internal static bool ShouldApply(SentryUnityOptions options, Func<int?> sdkIntReader)
    {
        if (options.CreateHttpMessageHandler is not null || GetSentrySaasHost(options.Dsn) is null)
        {
            return false;
        }

        if (sdkIntReader() is not { } sdkInt)
        {
            options.DiagnosticLogger?.LogWarning(
                "Couldn't read the Android version, so the SDK's uploads don't trust the bundled ISRG Root X1: on " +
                "Android 7.1 and older, events may fail to reach sentry.io.");
            return false;
        }

        return sdkInt <= LastSdkIntWithoutIsrgRootX1;
    }

    /// <summary>
    /// The DSN's host when it is sentry.io or a subdomain of it (case-insensitive, one trailing dot allowed), else <c>null</c>.
    /// </summary>
    internal static string? GetSentrySaasHost(string? dsn)
    {
        if (string.IsNullOrWhiteSpace(dsn) || !Uri.TryCreate(dsn, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var host = uri.Host;
        var name = host.EndsWith(".", StringComparison.Ordinal) ? host.Substring(0, host.Length - 1) : host;
        return name.Equals("sentry.io", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".sentry.io", StringComparison.OrdinalIgnoreCase)
            ? host
            : null;
    }

    /// <summary>
    /// The DER of the bundled ISRG Root X1, or <c>null</c> (logged) when its SHA-256 doesn't match <see cref="RootSha256"/>.
    /// </summary>
    internal static byte[]? GetRootDer(IDiagnosticLogger? logger)
    {
        var der = VerifiedRootDer.Value;
        if (der is null)
        {
            logger?.LogError("The bundled ISRG Root X1 doesn't match its SHA-256 fingerprint. Not trusting it.");
        }

        return der;
    }

    internal static byte[] DecodePem(string pem)
    {
        var body = new StringBuilder();
        foreach (var line in pem.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length > 0 && !trimmed.StartsWith("-----", StringComparison.Ordinal))
            {
                body.Append(trimmed);
            }
        }

        return Convert.FromBase64String(body.ToString());
    }

    internal static string Sha256Hex(byte[] data)
    {
        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(data);
        var hex = new StringBuilder(hash.Length * 2);
        foreach (var b in hash)
        {
            hex.Append(b.ToString("X2"));
        }

        return hex.ToString();
    }

    private static byte[]? LoadVerifiedRootDer()
    {
        var der = DecodePem(RootPem);
        return Sha256Hex(der) == RootSha256 ? der : null;
    }

    private static IChainVerifier GetSharedVerifier(IDiagnosticLogger? logger)
    {
        lock (VerifierLock)
        {
            SharedVerifierLogger.Inner = logger;

            // One JNI thread for the process, however often the SDK gets initialized. A setup that throws leaves it
            // unset, so the next init tries again.
            var rootDer = GetRootDer(logger)!;
            return SharedVerifier ??= new JniThreadChainVerifier(
                () => TrustManagerVerifierFactory(rootDer, SharedVerifierLogger),
                Jni,
                JniThreadChainVerifier.DefaultTimeout,
                SharedVerifierLogger);
        }
    }

    /// <summary>
    /// Passes each message on to the logger it currently holds, so a re-initialized SDK's logger takes over.
    /// </summary>
    internal sealed class ForwardingLogger : IDiagnosticLogger
    {
        private volatile IDiagnosticLogger? _inner;

        public IDiagnosticLogger? Inner
        {
            get => _inner;
            set => _inner = value;
        }

        public bool IsEnabled(SentryLevel level) => _inner?.IsEnabled(level) ?? false;

        public void Log(SentryLevel logLevel, string message, Exception? exception = null, params object?[] args)
            => _inner?.Log(logLevel, message, exception, args);
    }

    private static int? ReadSdkInt()
    {
        if (Application.platform != RuntimePlatform.Android)
        {
            return null;
        }

        // JNI from a thread that isn't attached to the JVM aborts the process. Off the main thread, the API level comes
        // from `SystemInfo.operatingSystem`, which the SDK reads on the main thread at startup.
        if (!MainThreadData.IsMainThread())
        {
            return ParseSdkInt(MainThreadData.OperatingSystem);
        }

        try
        {
            using var version = new AndroidJavaClass("android.os.Build$VERSION");
            return version.GetStatic<int>("SDK_INT");
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// The API level in Unity's <c>SystemInfo.operatingSystem</c> on Android, e.g. 24 from
    /// <c>"Android OS 7.0 / API-24 (NYC/8695085)"</c>; <c>null</c> when it has none.
    /// </summary>
    internal static int? ParseSdkInt(string? operatingSystem)
    {
        var match = Regex.Match(operatingSystem ?? string.Empty, @"\bAPI-(\d+)");
        return match.Success && int.TryParse(match.Groups[1].Value, out var sdkInt) ? sdkInt : null;
    }
}
