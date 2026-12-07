using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using Sentry.Extensibility;
using Sentry.Unity.Integrations;
using UnityEngine;
using UnityEngine.Networking;

namespace Sentry.Unity.Editor;

internal static class SentryCli
{
    // Both the version and the hashes are updated by scripts/update-cli.ps1
    internal const string Version = "4.6.0";
    internal static readonly Dictionary<string, string> ArchiveHashes = new()
    {
        ["sentry-darwin-arm64.gz"] = "5eb9288c0b275acc676b7f456a86e66d5d8be43bc5209aa358bd87265ddc6fe7",
        ["sentry-darwin-x64.gz"] = "af941f0bf539daa1d95b7ab2693fc6c1478960ff5680ea79a449defe7bbb1203",
        ["sentry-linux-arm64.gz"] = "10a5a26d6009e33d4f4f4bab99e643c23083b083030466096b9b45637529d41a",
        ["sentry-linux-x64.gz"] = "2532cb671f99a247b5e19ca226749454f49b4d7159cb4bd36c66e64ff170a11c",
        ["sentry-windows-arm64.exe.gz"] = "36a4ba68acb9554ae70613002245d7049b5e6e7e96d34f16897429c365a6ceef",
        ["sentry-windows-x64.exe.gz"] = "a75a744a0b33d6a984a3044934e0efeef49a34062142785e4420ba905098f6c9",
    };

    // Xcode can build the exported project on either kind of Mac, so it gets both and its upload script picks one.
    internal const string SentryCliMacOSArm64 = "sentry-darwin-arm64";
    internal const string SentryCliMacOSX64 = "sentry-darwin-x64";

    internal const string PropertiesFileName = "sentry.properties";

    private const string DownloadUrl = "https://downloads.sentry-cdn.com/sentry-cli/" + Version;
    private const int DownloadTimeoutSeconds = 600;
    internal static readonly string CacheDirectory = Path.Combine("Library", "SentryCli", Version);

    [DllImport("libc", SetLastError = true)]
    private static extern int chmod(string pathname, int mode);

    /// <summary>
    /// Sentry CLI v4 reads its settings from the environment, not from <c>sentry.properties</c>.
    /// </summary>
    internal static Dictionary<string, string> GetEnvironment(SentryCliOptions cliOptions, SentryOptions options)
    {
        var environment = new Dictionary<string, string>
        {
            ["SENTRY_CLI_NO_TELEMETRY"] = "1",
            ["SENTRY_CLI_NO_UPDATE_CHECK"] = "1",
            ["SENTRY_LOG_LEVEL"] = options.DiagnosticLevel.ToCliLogLevel(),
        };

        if (!string.IsNullOrEmpty(cliOptions.Auth))
        {
            environment["SENTRY_AUTH_TOKEN"] = cliOptions.Auth!;
            // Without it, an account from `sentry auth login` wins over the auth token.
            environment["SENTRY_FORCE_ENV_TOKEN"] = "1";
        }

        if (!string.IsNullOrEmpty(cliOptions.Organization))
        {
            environment["SENTRY_ORG"] = cliOptions.Organization!;
        }

        if (!string.IsNullOrEmpty(cliOptions.Project))
        {
            environment["SENTRY_PROJECT"] = cliOptions.Project!;
        }

        if (UrlOverride(options.Dsn, cliOptions.UrlOverride) is { } urlOverride)
        {
            environment["SENTRY_URL"] = urlOverride;
            environment["SENTRY_HOST"] = urlOverride;
        }

        return environment;
    }

    /// <summary>
    /// Writes the CLI's environment for Gradle and Xcode, which run the CLI after the Unity build is done.
    /// </summary>
    public static string CreateSentryProperties(string propertiesPath, SentryCliOptions cliOptions, SentryOptions options)
    {
        var propertiesFile = Path.Combine(propertiesPath, PropertiesFileName);
        using var properties = File.CreateText(propertiesFile);
        foreach (var variable in GetEnvironment(cliOptions, options))
        {
            properties.WriteLine($"{variable.Key}={variable.Value}");
        }

        return propertiesFile;
    }

    /// <summary>
    /// Returns the CLI for <paramref name="executableName"/>, by default the one that runs on this machine.
    /// It comes from <see cref="SentryCliOptions.CliDirectory"/> when that is set, and is downloaded otherwise.
    /// With <paramref name="outDirectory"/>, the CLI is copied there, for projects that run it after Unity is done.
    /// </summary>
    public static string SetupSentryCli(SentryCliOptions cliOptions, IDiagnosticLogger? logger,
        string? outDirectory = null, string? executableName = null)
    {
        executableName ??= GetSentryCliPlatformExecutable();
        var sentryCliPath = GetSentryCliPath(cliOptions, executableName, logger);

        if (outDirectory is not null)
        {
            if (!Directory.Exists(outDirectory))
            {
                throw new DirectoryNotFoundException($"Output project directory not found: {outDirectory}");
            }

            var outCliPath = Path.Combine(outDirectory, executableName);
            File.Copy(sentryCliPath, outCliPath, true);
            sentryCliPath = outCliPath;
        }

        SetExecutePermission(sentryCliPath);
        return sentryCliPath;
    }

    internal static string GetSentryCliPlatformExecutable(RuntimePlatform? buildHost = null, Architecture? architecture = null)
    {
        buildHost ??= ApplicationAdapter.Instance.Platform;
        architecture ??= RuntimeInformation.OSArchitecture;

        var arch = architecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            _ => throw new InvalidOperationException($"There is no Sentry CLI for {architecture}. Sentry CLI v4 has no 32-bit builds.")
        };

        return buildHost switch
        {
            RuntimePlatform.WindowsEditor => $"sentry-windows-{arch}.exe",
            RuntimePlatform.OSXEditor => $"sentry-darwin-{arch}",
            RuntimePlatform.LinuxEditor => $"sentry-linux-{arch}",
            _ => throw new InvalidOperationException($"Cannot get the Sentry CLI for {buildHost}")
        };
    }

    internal static string GetSentryCliPath(SentryCliOptions cliOptions, string executableName, IDiagnosticLogger? logger,
        string? cacheDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(cliOptions.CliDirectory))
        {
            var localCliPath = Path.GetFullPath(Path.Combine(cliOptions.CliDirectory, executableName));
            if (!File.Exists(localCliPath))
            {
                throw new FileNotFoundException(
                    $"Could not find the Sentry CLI at '{localCliPath}'. Put {executableName} from " +
                    $"https://github.com/getsentry/toolkit/releases/tag/cli@{Version} there, " +
                    "or clear 'CliDirectory' to download it.", localCliPath);
            }

            return localCliPath;
        }

        var cachedCliPath = Path.GetFullPath(Path.Combine(cacheDirectory ?? CacheDirectory, executableName));
        if (!File.Exists(cachedCliPath))
        {
            Download(executableName, cachedCliPath, logger);
        }

        return cachedCliPath;
    }

    private static void Download(string executableName, string destination, IDiagnosticLogger? logger)
    {
        var archiveName = $"{executableName}.gz";
        if (!ArchiveHashes.TryGetValue(archiveName, out var expectedHash))
        {
            throw new InvalidOperationException($"There is no Sentry CLI download for {executableName}.");
        }

        var url = $"{DownloadUrl}/{archiveName}";
        logger?.LogInfo("Downloading the Sentry CLI from {0}", url);

        // Each download gets its own directory, so that Editors building at the same time don't share files.
        var downloadDirectory = Path.Combine(Path.GetDirectoryName(destination)!, Guid.NewGuid().ToString());
        Directory.CreateDirectory(downloadDirectory);
        try
        {
            var archive = Path.Combine(downloadDirectory, archiveName);
            // UnityWebRequest uses the Editor's proxy settings.
            using (var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET, new DownloadHandlerFile(archive), null))
            {
                request.timeout = DownloadTimeoutSeconds;
                var operation = request.SendWebRequest();
                while (!operation.isDone)
                {
                    Thread.Sleep(50);
                }

                if (request.result != UnityWebRequest.Result.Success)
                {
                    throw new IOException(
                        $"Could not download the Sentry CLI from {url}: {request.error}. To build without downloading it, " +
                        $"get {executableName} from https://github.com/getsentry/toolkit/releases/tag/cli@{Version} " +
                        "and set 'CliDirectory' in the Sentry CLI options to the folder that contains it.");
                }
            }

            VerifySha256(archive, expectedHash);

            var unpacked = Path.Combine(downloadDirectory, executableName);
            using (var source = new GZipStream(File.OpenRead(archive), CompressionMode.Decompress))
            using (var target = File.Create(unpacked))
            {
                source.CopyTo(target);
            }

            SetExecutePermission(unpacked);
            try
            {
                File.Move(unpacked, destination);
            }
            catch (IOException) when (File.Exists(destination))
            {
                logger?.LogDebug("Another build has already downloaded {0}", destination);
            }
        }
        finally
        {
            Directory.Delete(downloadDirectory, true);
        }
    }

    internal static void VerifySha256(string filePath, string expectedHash)
    {
        using var sha256 = SHA256.Create();
        using var stream = File.OpenRead(filePath);
        var actualHash = string.Concat(sha256.ComputeHash(stream).Select(b => b.ToString("x2")));
        if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"'{filePath}' has the SHA-256 hash {actualHash} instead of {expectedHash}.");
        }
    }

    internal static void SetExecutePermission(string? filePath = null, IApplication? application = null)
    {
        application ??= ApplicationAdapter.Instance;
        if (application.Platform == RuntimePlatform.WindowsEditor)
        {
            return;
        }

        // 493 is the integer value for permissions 755
        if (chmod(Path.GetFullPath(filePath), 493) != 0)
        {
            throw new UnauthorizedAccessException($"Failed to set permission to {filePath}");
        }
    }

    internal static string? UrlOverride(string? dsnOption, string? urlOverrideOption)
    {
        string? result = urlOverrideOption;
        if (string.IsNullOrEmpty(result) && !string.IsNullOrEmpty(dsnOption))
        {
            var uri = new Uri(dsnOption);

            // Override the URL if the DSN is configured to a non-default server
            if (!uri.DnsSafeHost.Equals("sentry.io") && !uri.DnsSafeHost.EndsWith(".sentry.io"))
            {
                result = new UriBuilder(uri.Scheme, uri.DnsSafeHost, uri.Port, "").Uri.AbsoluteUri.TrimEnd('/');
            }
        }
        return string.IsNullOrEmpty(result) ? null : result;
    }

    private static string ToCliLogLevel(this SentryLevel level)
    {
        return level switch
        {
            SentryLevel.Debug => "debug",
            SentryLevel.Info => "info",
            SentryLevel.Warning => "warn",
            SentryLevel.Error => "error",
            SentryLevel.Fatal => "error",
            _ => throw new ArgumentOutOfRangeException(nameof(level), level, null)
        };
    }
}
