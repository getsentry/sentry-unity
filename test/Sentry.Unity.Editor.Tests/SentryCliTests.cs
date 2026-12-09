using System;
using System.IO;
using System.Runtime.InteropServices;
using NUnit.Framework;
using UnityEngine;

namespace Sentry.Unity.Editor.Tests;

public class SentryCliTests
{
    [Test]
    public void GetSentryCliPlatformExecutable_UnrecognizedPlatform_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => SentryCli.GetSentryCliPlatformExecutable(RuntimePlatform.LinuxPlayer, Architecture.X64));
    }

    [Test]
    public void GetSentryCliPlatformExecutable_32BitHost_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => SentryCli.GetSentryCliPlatformExecutable(RuntimePlatform.WindowsEditor, Architecture.X86));
    }

    [Test]
    [TestCase(RuntimePlatform.WindowsEditor, Architecture.X64, "sentry-windows-x64.exe")]
    [TestCase(RuntimePlatform.WindowsEditor, Architecture.Arm64, "sentry-windows-arm64.exe")]
    [TestCase(RuntimePlatform.OSXEditor, Architecture.X64, SentryCli.SentryCliMacOSX64)]
    [TestCase(RuntimePlatform.OSXEditor, Architecture.Arm64, SentryCli.SentryCliMacOSArm64)]
    [TestCase(RuntimePlatform.LinuxEditor, Architecture.X64, "sentry-linux-x64")]
    [TestCase(RuntimePlatform.LinuxEditor, Architecture.Arm64, "sentry-linux-arm64")]
    public void GetSentryCliPlatformExecutable_RecognizedPlatform_ReturnsReleaseAssetName(RuntimePlatform platform, Architecture architecture, string expectedName)
    {
        var actualName = SentryCli.GetSentryCliPlatformExecutable(platform, architecture);

        Assert.AreEqual(expectedName, actualName);
        Assert.IsTrue(SentryCli.ArchiveHashes.ContainsKey($"{actualName}.gz"));
    }

    [Test]
    public void GetSentryCliPath_CliDirectorySet_ReturnsLocalCli()
    {
        var cliDirectory = CreateTempDirectory();
        var expectedPath = Path.Combine(cliDirectory, "sentry-linux-x64");
        File.WriteAllText(expectedPath, "");
        var cliOptions = ScriptableObject.CreateInstance<SentryCliOptions>();
        cliOptions.CliDirectory = cliDirectory;

        var actualPath = SentryCli.GetSentryCliPath(cliOptions, "sentry-linux-x64", null);

        Assert.AreEqual(Path.GetFullPath(expectedPath), actualPath);
        Directory.Delete(cliDirectory, true);
    }

    [Test]
    public void GetSentryCliPath_CliDirectoryWithoutCli_ThrowsFileNotFoundException()
    {
        var cliDirectory = CreateTempDirectory();
        var cliOptions = ScriptableObject.CreateInstance<SentryCliOptions>();
        cliOptions.CliDirectory = cliDirectory;

        var ex = Assert.Throws<FileNotFoundException>(() => SentryCli.GetSentryCliPath(cliOptions, "sentry-linux-x64", null));

        StringAssert.Contains($"cli@{SentryCli.Version}", ex!.Message);
        Directory.Delete(cliDirectory, true);
    }

    [Test]
    public void GetSentryCliPath_CachedCli_ReturnsCachedCliWithoutDownloading()
    {
        var cacheDirectory = CreateTempDirectory();
        var expectedPath = Path.Combine(cacheDirectory, "sentry-linux-x64");
        File.WriteAllText(expectedPath, "");

        var actualPath = SentryCli.GetSentryCliPath(ScriptableObject.CreateInstance<SentryCliOptions>(), "sentry-linux-x64", null, cacheDirectory);

        Assert.AreEqual(Path.GetFullPath(expectedPath), actualPath);
        Directory.Delete(cacheDirectory, true);
    }

    [Test]
    public void VerifySha256_HashMatches_DoesNotThrow()
    {
        var file = Path.GetTempFileName();
        File.WriteAllText(file, "sentry");

        Assert.DoesNotThrow(() => SentryCli.VerifySha256(file, "0cf6855c1a3c323bfb9d788f7a55f0ce6cc765b2922c247c28ea21babf00c919"));
        File.Delete(file);
    }

    [Test]
    public void VerifySha256_HashDiffers_ThrowsInvalidDataException()
    {
        var file = Path.GetTempFileName();
        File.WriteAllText(file, "sentry");

        Assert.Throws<InvalidDataException>(() => SentryCli.VerifySha256(file, new string('0', 64)));
        File.Delete(file);
    }

    [Test]
    public void SetExecutePermission_FileDoesNotExist_ThrowsUnauthorizedAccessException()
    {
        if (Application.platform == RuntimePlatform.WindowsEditor)
        {
            Assert.Inconclusive("Skipping chmod on Windows.");
            return;
        }

        Assert.Throws<UnauthorizedAccessException>(() => SentryCli.SetExecutePermission("non-existent-file"));
    }

    [Test]
    public void GetEnvironment_AllOptionsSet_ContainsSentryCliOptions()
    {
        var cliOptions = ScriptableObject.CreateInstance<SentryCliOptions>();
        cliOptions.Auth = Guid.NewGuid().ToString();
        cliOptions.Organization = "testorg";
        cliOptions.Project = Guid.NewGuid().ToString();
        cliOptions.UrlOverride = "https://sentry.example.com";

        var environment = SentryCli.GetEnvironment(cliOptions, new SentryOptions { DiagnosticLevel = SentryLevel.Debug });

        Assert.AreEqual(cliOptions.Auth, environment["SENTRY_AUTH_TOKEN"]);
        Assert.AreEqual("1", environment["SENTRY_FORCE_ENV_TOKEN"]);
        Assert.AreEqual("testorg", environment["SENTRY_ORG"]);
        Assert.AreEqual(cliOptions.Project, environment["SENTRY_PROJECT"]);
        Assert.AreEqual("https://sentry.example.com", environment["SENTRY_URL"]);
        Assert.AreEqual("https://sentry.example.com", environment["SENTRY_HOST"]);
        Assert.AreEqual("debug", environment["SENTRY_LOG_LEVEL"]);
        Assert.AreEqual("1", environment["SENTRY_CLI_NO_TELEMETRY"]);
        Assert.AreEqual("1", environment["SENTRY_CLI_NO_UPDATE_CHECK"]);
    }

    [Test]
    public void GetEnvironment_OptionsNotSet_LeavesThemToTheCli()
    {
        var environment = SentryCli.GetEnvironment(ScriptableObject.CreateInstance<SentryCliOptions>(), new SentryOptions());

        CollectionAssert.DoesNotContain(environment.Keys, "SENTRY_AUTH_TOKEN");
        CollectionAssert.DoesNotContain(environment.Keys, "SENTRY_ORG");
        CollectionAssert.DoesNotContain(environment.Keys, "SENTRY_PROJECT");
        CollectionAssert.DoesNotContain(environment.Keys, "SENTRY_URL");
    }

    [Test]
    public void CreateSentryProperties_PropertyFileCreatedAndContainsEnvironment()
    {
        var propertiesDirectory = CreateTempDirectory();
        var cliOptions = ScriptableObject.CreateInstance<SentryCliOptions>();
        cliOptions.Auth = Guid.NewGuid().ToString();
        cliOptions.Project = Guid.NewGuid().ToString();

        SentryCli.CreateSentryProperties(propertiesDirectory, cliOptions, new());

        var properties = File.ReadAllLines(Path.Combine(propertiesDirectory, SentryCli.PropertiesFileName));

        CollectionAssert.Contains(properties, $"SENTRY_AUTH_TOKEN={cliOptions.Auth}");
        CollectionAssert.Contains(properties, $"SENTRY_PROJECT={cliOptions.Project}");

        Directory.Delete(propertiesDirectory, true);
    }

    [Test]
    public void SetupSentryCli_ProjectPathDoesNotExist_ThrowsDirectoryNotFoundException()
    {
        var cliDirectory = CreateLocalCli(out var cliOptions);

        Assert.Throws<DirectoryNotFoundException>(() => SentryCli.SetupSentryCli(cliOptions, null, "non-existent-path"));

        Directory.Delete(cliDirectory, true);
    }

    [Test]
    public void SetupSentryCli_ProjectPathExists_CopiesSentryCli()
    {
        var cliDirectory = CreateLocalCli(out var cliOptions);
        var fakeProjectDirectory = CreateTempDirectory();

        var returnedPath = SentryCli.SetupSentryCli(cliOptions, null, fakeProjectDirectory);
        var expectedPath = Path.Combine(fakeProjectDirectory, SentryCli.GetSentryCliPlatformExecutable());

        Assert.AreEqual(expectedPath, returnedPath);
        Assert.IsTrue(File.Exists(returnedPath));

        Directory.Delete(fakeProjectDirectory, true);
        Directory.Delete(cliDirectory, true);
    }

    [Test]
    public void UrlOverride()
    {
        Assert.IsNull(SentryCli.UrlOverride(null, null));
        Assert.IsNull(SentryCli.UrlOverride("", null));
        Assert.IsNull(SentryCli.UrlOverride(null, ""));
        Assert.IsNull(SentryCli.UrlOverride("", ""));
        Assert.IsNull(SentryCli.UrlOverride("https://key@o447951.ingest.sentry.io/5439417", null));
        Assert.IsNull(SentryCli.UrlOverride("https://foo.sentry.io/5439417", null));
        Assert.IsNull(SentryCli.UrlOverride("http://sentry.io", null));
        Assert.AreEqual("http://127.0.0.1:8000", SentryCli.UrlOverride("http://key@127.0.0.1:8000/12345", null));
        Assert.AreEqual("pass-through", SentryCli.UrlOverride("http://key@127.0.0.1:8000/12345", "pass-through"));
        Assert.AreEqual("https://example.com", SentryCli.UrlOverride("https://key@example.com/12345", null));
        Assert.AreEqual("http://localhost:8000", SentryCli.UrlOverride("http://key@localhost:8000/12345", null));
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(directory);
        return directory;
    }

    // A stand-in for the CLI of this machine, so that the tests don't download one
    private static string CreateLocalCli(out SentryCliOptions cliOptions)
    {
        var cliDirectory = CreateTempDirectory();
        File.WriteAllText(Path.Combine(cliDirectory, SentryCli.GetSentryCliPlatformExecutable()), "");
        cliOptions = ScriptableObject.CreateInstance<SentryCliOptions>();
        cliOptions.CliDirectory = cliDirectory;
        return cliDirectory;
    }
}
