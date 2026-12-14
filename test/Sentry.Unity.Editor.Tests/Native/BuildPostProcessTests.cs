using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sentry.Unity.Editor.Native;
using Sentry.Unity.Tests.SharedClasses;
using UnityEditor;

namespace Sentry.Unity.Editor.Tests.Native;

public class BuildPostProcessTests
{
    private string _testDir = null!;
    private TestLogger _logger = null!;

    [SetUp]
    public void SetUp()
    {
        _testDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(_testDir);
        _logger = new TestLogger();
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_testDir))
        {
            Directory.Delete(_testDir, true);
        }
    }

    [Test]
    public void AddPath_FileExists_AddsToList()
    {
        var paths = new List<string>();
        var testFile = Path.Combine(_testDir, "test.exe");
        File.WriteAllText(testFile, "test");

        BuildPostProcess.AddPath(paths, testFile, _logger);

        Assert.AreEqual(1, paths.Count);
        Assert.AreEqual(testFile, paths[0]);
    }

    [Test]
    public void AddPath_DirectoryExists_AddsToList()
    {
        var paths = new List<string>();
        var testSubDir = Path.Combine(_testDir, "subdir");
        Directory.CreateDirectory(testSubDir);

        BuildPostProcess.AddPath(paths, testSubDir, _logger);

        Assert.AreEqual(1, paths.Count);
        Assert.AreEqual(testSubDir, paths[0]);
    }

    [Test]
    public void AddPath_PathDoesNotExist_DoesNotAddToList()
    {
        var paths = new List<string>();
        var nonExistentPath = Path.Combine(_testDir, "nonexistent.dll");

        BuildPostProcess.AddPath(paths, nonExistentPath, _logger);

        Assert.AreEqual(0, paths.Count);
    }

    [Test]
    public void AddPath_RequiredPathMissing_LogsWarning()
    {
        var paths = new List<string>();
        var nonExistentPath = Path.Combine(_testDir, "required.dll");

        BuildPostProcess.AddPath(paths, nonExistentPath, _logger, required: true);

        Assert.AreEqual(0, paths.Count);
        Assert.IsTrue(_logger.Logs.Any(l =>
            l.logLevel == SentryLevel.Warning &&
            l.message.Contains("Required path not found")));
    }

    [TestCase(BuildTarget.StandaloneWindows, WindowsBackend.Crashpad, "Sentry~", "x86")]
    [TestCase(BuildTarget.StandaloneWindows64, WindowsBackend.Crashpad, "Sentry~", "x64")]
    [TestCase(BuildTarget.StandaloneWindows, WindowsBackend.Native, "SentryNative~", "x86")]
    [TestCase(BuildTarget.StandaloneWindows64, WindowsBackend.Native, "SentryNative~", "x64")]
    public void GetWindowsBackendDir_ResolvesBackendAndArchitecture(
        BuildTarget target, WindowsBackend backend, string expectedBackendDir, string expectedArchDir)
    {
        var options = new SentryUnityOptions();
        options.WindowsBackend = backend;

        var actual = BuildPostProcess.GetWindowsBackendDir(target, options);

        Assert.AreEqual(expectedArchDir, Path.GetFileName(actual));
        Assert.AreEqual(expectedBackendDir, Path.GetFileName(Path.GetDirectoryName(actual)));
    }

    [TestCase(LinuxBackend.Breakpad, "Sentry~", "x86_64")]
    [TestCase(LinuxBackend.Breakpad, "Sentry~", "ARM64")]
    [TestCase(LinuxBackend.Native, "SentryNative~", "x86_64")]
    [TestCase(LinuxBackend.Native, "SentryNative~", "ARM64")]
    public void GetLinuxBackendDir_ResolvesBackendAndArchitecture(
        LinuxBackend backend, string expectedBackendDir, string arch)
    {
        var options = new SentryUnityOptions();
        options.LinuxBackend = backend;

        var actual = BuildPostProcess.GetLinuxBackendDir(options, arch);

        Assert.AreEqual(arch, Path.GetFileName(actual));
        Assert.AreEqual(expectedBackendDir, Path.GetFileName(Path.GetDirectoryName(actual)));
    }

    [TestCase(MacosBackend.Auto, false, "Sentry~")]
    [TestCase(MacosBackend.Auto, true, "SentryNative~")]
    [TestCase(MacosBackend.Cocoa, true, "Sentry~")]
    [TestCase(MacosBackend.Native, false, "SentryNative~")]
    public void GetMacosBackendDir_ResolvesBackendByScriptingBackend(
        MacosBackend backend, bool isMono, string expectedBackendDir)
    {
        var options = new SentryUnityOptions();
        options.MacosBackend = backend;

        var actual = BuildPostProcess.GetMacosBackendDir(options, isMono);

        Assert.AreEqual(expectedBackendDir, Path.GetFileName(actual));
    }
}
