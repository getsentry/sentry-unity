using System;
using System.Linq;
using NUnit.Framework;
using Sentry.Unity.Integrations;
using Sentry.Unity.Tests.Stubs;
using UnityEngine;

namespace Sentry.Unity.Tests;

public sealed class SentryUnityOptionsTests
{
    class Fixture
    {
        public TestApplication Application { get; set; } = new(
            productName: "TestApplication",
            version: "0.1.0",
            buildGUID: "12345",
            persistentDataPath: "test/persistent/data/path");
        public bool IsBuilding { get; set; }
        public bool IsDevelopmentBuild { get; set; }

        public SentryUnityOptions GetSut() =>
            new(Application, isBuilding: IsBuilding, isDevelopmentBuild: IsDevelopmentBuild);
    }

    [SetUp]
    public void Setup() => _fixture = new Fixture();
    private Fixture _fixture = null!;

    [Test]
    // In the Editor
    [TestCase(true, false, true, false, "editor")]
    // While building: the Editor's own debug flag doesn't count, the build's does
    [TestCase(true, true, true, false, "production")]
    [TestCase(true, true, false, true, "debug")]
    // In a player
    [TestCase(false, false, false, false, "production")]
    [TestCase(false, false, true, false, "debug")]
    public void Ctor_Environment_DependsOnEditorAndDevelopmentBuild(bool isEditor, bool isBuilding,
        bool isDebugApplication, bool isDevelopmentBuild, string expectedEnvironment)
    {
        _fixture.Application = new TestApplication(isEditor: isEditor, isDevelopmentBuild: isDebugApplication);
        _fixture.IsBuilding = isBuilding;
        _fixture.IsDevelopmentBuild = isDevelopmentBuild;

        var sut = _fixture.GetSut();

        Assert.AreEqual(expectedEnvironment, sut.Environment);
    }

    [Test]
    [TestCase(true, "some/path", "some/path")]
    [TestCase(false, "some/path", null)]
    public void Ctor_IfPlatformIsKnown_SetsCacheDirectoryPath(bool isKnownPlatform, string applicationDataPath, string? expectedCacheDirectoryPath)
    {
        // Picking obsolete CloudRendering because it won't accidentally be supported
#pragma warning disable CS0618 // CloudRendering obsolete
        _fixture.Application.Platform = isKnownPlatform ? RuntimePlatform.LinuxPlayer : RuntimePlatform.CloudRendering;
#pragma warning restore CS0618 // CloudRendering is obsolete
        _fixture.Application.PersistentDataPath = applicationDataPath;

        var sut = _fixture.GetSut();

        Assert.AreEqual(sut.CacheDirectoryPath, expectedCacheDirectoryPath);
    }

    /// <summary>
    /// Switch 2 is resolved by name because <c>RuntimePlatform.Switch2</c> does not exist on the Unity versions
    /// the SDK still supports, so this parses the member instead of referencing it.
    /// </summary>
    private static RuntimePlatform GetSwitch2OrIgnore()
    {
        if (!Enum.TryParse<RuntimePlatform>("Switch2", out var switch2))
        {
            Assert.Ignore("This Unity version predates 'RuntimePlatform.Switch2'.");
        }

        return switch2;
    }

    [Test]
    public void IsKnownPlatform_Switch2_IsTrue() =>
        Assert.IsTrue(SentryUnityOptions.IsKnownPlatform(GetSwitch2OrIgnore()));

    /// <summary>
    /// Just like on Switch, `Application.persistentDataPath` implicitly creates a directory and crashes.
    /// </summary>
    [Test]
    public void Ctor_Switch2_DoesNotSetCacheDirectoryPath()
    {
        _fixture.Application.Platform = GetSwitch2OrIgnore();
        _fixture.Application.PersistentDataPath = "some/path";

        var sut = _fixture.GetSut();

        Assert.IsNull(sut.CacheDirectoryPath);
    }

    [Test]
    public void Ctor_IsGlobalModeEnabled_IsTrue() => Assert.IsTrue(_fixture.GetSut().IsGlobalModeEnabled);

    [Test]
    public void Ctor_RegistersAnIntegrationForEachAutoMetricsMonitor()
    {
        var integrations = _fixture.GetSut().Integrations;

        Assert.That(integrations.OfType<FrameTimeMetricsIntegration>().Count(), Is.EqualTo(1));
        Assert.That(integrations.OfType<GameStatsMetricsIntegration>().Count(), Is.EqualTo(1));
        Assert.That(integrations.OfType<GcMetricsIntegration>().Count(), Is.EqualTo(1));
        Assert.That(integrations.OfType<NetworkMetricsIntegration>().Count(), Is.EqualTo(1));
    }

    [Test]
    public void Ctor_Release_IsProductNameAtVersion() =>
        Assert.AreEqual(
            $"{_fixture.Application.ProductName}@{_fixture.Application.Version}",
            _fixture.GetSut().Release);

    [Test]
    public void UseAppReleaseAndEnvironment_DefaultsKept_UsesAppValues()
    {
        var options = _fixture.GetSut();

        options.UseAppReleaseAndEnvironment(() => "app@1.0", () => "42", () => "staging");

        Assert.AreEqual("app@1.0", options.Release);
        Assert.AreEqual("42", options.Distribution);
        Assert.AreEqual("staging", options.Environment);
    }

    [Test]
    public void UseAppReleaseAndEnvironment_SetInOptions_KeepsOptions()
    {
        var options = _fixture.GetSut();
        options.Release = "game@2.0";
        options.Distribution = "7";
        options.Environment = "game";

        options.UseAppReleaseAndEnvironment(() => "app@1.0", () => "42", () => "staging");

        Assert.AreEqual("game@2.0", options.Release);
        Assert.AreEqual("7", options.Distribution);
        Assert.AreEqual("game", options.Environment);
    }

    [Test]
    public void UseAppReleaseAndEnvironment_DefaultsSetAsOverrides_KeepsOptions()
    {
        var options = _fixture.GetSut();
        options.ReleaseOverridden = true;
        options.EnvironmentOverridden = true;
        var release = options.Release;
        var environment = options.Environment;

        options.UseAppReleaseAndEnvironment(() => "app@1.0", () => "42", () => "staging");

        Assert.AreEqual(release, options.Release);
        Assert.IsNull(options.Distribution);
        Assert.AreEqual(environment, options.Environment);
    }

    [Test]
    public void UseAppReleaseAndEnvironment_AppHasNoValues_KeepsDefaults()
    {
        var options = _fixture.GetSut();
        var release = options.Release;
        var environment = options.Environment;

        options.UseAppReleaseAndEnvironment(() => null, () => "42", () => null);

        Assert.AreEqual(release, options.Release);
        Assert.IsNull(options.Distribution);
        Assert.AreEqual(environment, options.Environment);
    }

    [Test]
    [TestCase("\n")]
    [TestCase("\t")]
    [TestCase("/")]
    [TestCase("\\")]
    [TestCase("..")]
    [TestCase("@")]
    public void Ctor_Release_DoesNotContainInvalidCharacters(string invalidString)
    {
        var prefix = "test";
        var suffix = "application";
        var version = "0.1.0";
        _fixture.Application = new TestApplication(productName: $"{prefix}{invalidString}{suffix}", version: version);

        Assert.AreEqual($"{prefix}_{suffix}@{version}", _fixture.GetSut().Release);
    }

    [Test]
    public void Ctor_Release_IgnoresDotOnlyProductNames()
    {
        _fixture.Application = new TestApplication(productName: ".........", version: "0.1.0");
        Assert.AreEqual($"{_fixture.Application.Version}", _fixture.GetSut().Release);
    }

    [Test]
    [TestCase(RuntimePlatform.WindowsPlayer, true)]
    [TestCase(RuntimePlatform.WindowsServer, true)]
    [TestCase(RuntimePlatform.OSXPlayer, true)]
    [TestCase(RuntimePlatform.OSXServer, true)]
    [TestCase(RuntimePlatform.LinuxPlayer, true)]
    [TestCase(RuntimePlatform.LinuxServer, true)]
    [TestCase(RuntimePlatform.Android, false)]
    [TestCase(RuntimePlatform.IPhonePlayer, false)]
    [TestCase(RuntimePlatform.GameCoreXboxSeries, false)]
    [TestCase(RuntimePlatform.GameCoreXboxOne, false)]
    [TestCase(RuntimePlatform.PS5, false)]
    [TestCase(RuntimePlatform.Switch, false)]
    [TestCase(RuntimePlatform.WindowsEditor, false)]
    [TestCase(RuntimePlatform.OSXEditor, false)]
    [TestCase(RuntimePlatform.LinuxEditor, false)]
    [TestCase(RuntimePlatform.WebGLPlayer, false)]
    public void Ctor_IsEnvironmentUser_DefaultsBasedOnPlatform(RuntimePlatform platform, bool expectedValue)
    {
        _fixture.Application.Platform = platform;

        var sut = _fixture.GetSut();

        Assert.AreEqual(expectedValue, sut.IsEnvironmentUser);
    }

    [Test]
    public void Options_DesktopBackends_DefaultToNativeAndAuto()
    {
        var options = new SentryUnityOptions();

        Assert.AreEqual(WindowsBackend.Native, options.WindowsBackend);
        Assert.AreEqual(LinuxBackend.Native, options.LinuxBackend);
        Assert.AreEqual(MacosBackend.Auto, options.MacosBackend);
    }

    [Test]
    public void Options_ExperimentalBackends_ForwardToTheOptions()
    {
        var options = new SentryUnityOptions();

#pragma warning disable CS0618 // Type or member is obsolete
        options.Experimental.WindowsBackend = WindowsBackend.Crashpad;
        options.Experimental.LinuxBackend = LinuxBackend.Breakpad;
        options.Experimental.MacosBackend = MacosBackend.Cocoa;
        options.MacosBackend = MacosBackend.Native;

        Assert.AreEqual(WindowsBackend.Crashpad, options.WindowsBackend);
        Assert.AreEqual(LinuxBackend.Breakpad, options.LinuxBackend);
        Assert.AreEqual(MacosBackend.Native, options.Experimental.MacosBackend);
#pragma warning restore CS0618
    }

    [Test]
    public void Options_EnableAppHangTracking_DefaultsToFalse()
    {
        var options = new SentryUnityOptions();
        Assert.IsFalse(options.EnableAppHangTracking);
    }

    [Test]
    public void Options_EnableAppHangTracking_IsSettable()
    {
        var options = new SentryUnityOptions();
        options.EnableAppHangTracking = true;
        Assert.IsTrue(options.EnableAppHangTracking);
    }
}
