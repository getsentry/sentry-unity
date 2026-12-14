using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Sentry.Unity.Tests.SharedClasses;
using UnityEditor;
using UnityEngine;

namespace Sentry.Unity.Editor.Tests;

public class ScriptableSentryUnityOptionsTests
{
    [Test]
    public void ScriptableSentryUnityOptions_Creation_AllPropertiesPresent()
    {
        const string testOptionsPath = "Assets/TestOptions.asset";
        var testOptionsFilePath = Path.Combine(Application.dataPath, "TestOptions.asset");

        var scriptableOptions = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        AssetDatabase.CreateAsset(scriptableOptions, testOptionsPath);
        AssetDatabase.SaveAssets();

        var optionsAsString = File.ReadAllText(testOptionsFilePath);

        StringAssert.Contains("Enabled", optionsAsString);
        StringAssert.Contains("Dsn", optionsAsString);
        StringAssert.Contains("CaptureInEditor", optionsAsString);
        StringAssert.Contains("EnableErrorEventThrottling", optionsAsString);
        StringAssert.Contains("ThrottleDedupeWindow", optionsAsString);
        StringAssert.Contains("TracesSampleRate", optionsAsString);
        StringAssert.Contains("AutoSessionTracking", optionsAsString);
        StringAssert.Contains("AutoSessionTrackingInterval", optionsAsString);
        StringAssert.Contains("ReleaseOverride", optionsAsString);
        StringAssert.Contains("EnvironmentOverride", optionsAsString);
        StringAssert.Contains("AttachStacktrace", optionsAsString);
        StringAssert.Contains("AttachScreenshot", optionsAsString);
        StringAssert.Contains("ScreenshotQuality", optionsAsString);
        StringAssert.Contains("ScreenshotCompression", optionsAsString);
        StringAssert.Contains("MaxBreadcrumbs", optionsAsString);
        StringAssert.Contains("ReportAssembliesMode", optionsAsString);
        StringAssert.Contains("CollectUserInfo", optionsAsString);
        StringAssert.Contains("IsEnvironmentUser", optionsAsString);
        StringAssert.Contains("EnableOfflineCaching", optionsAsString);
        StringAssert.Contains("MaxCacheItems", optionsAsString);
        StringAssert.Contains("InitCacheFlushTimeout", optionsAsString);
        StringAssert.Contains("SampleRate", optionsAsString);
        StringAssert.Contains("ShutdownTimeout", optionsAsString);
        StringAssert.Contains("MaxQueueItems", optionsAsString);
        StringAssert.Contains("IosNativeSupportEnabled", optionsAsString);
        StringAssert.Contains("AndroidNativeSupportEnabled", optionsAsString);
        StringAssert.Contains("WindowsNativeSupportEnabled", optionsAsString);
        StringAssert.Contains("MacosNativeSupportEnabled", optionsAsString);
        StringAssert.Contains("LinuxNativeSupportEnabled", optionsAsString);
        StringAssert.Contains("Il2CppLineNumberSupportEnabled", optionsAsString);
        StringAssert.Contains("OptionsConfiguration", optionsAsString);
        StringAssert.Contains("Debug", optionsAsString);
        StringAssert.Contains("DebugOnlyInEditor", optionsAsString);
        StringAssert.Contains("DiagnosticLevel", optionsAsString);

        AssetDatabase.DeleteAsset(testOptionsPath);
        AssetDatabase.Refresh();
    }

    private string _legacyFolder = null!;

    [SetUp]
    public void SetUp() => _legacyFolder = Path.Combine("Assets", Guid.NewGuid().ToString("N"));

    [TearDown]
    public void TearDown() => AssetDatabase.DeleteAsset(_legacyFolder);

    [Test]
    public void LoadLegacyAsset_StructuredLoggingSwitchOff_TurnsAllTogglesOff()
    {
        var options = LoadLegacyAsset(enableStructuredLogging: false, toggles: AllOn());

        Assert.IsFalse(options.StructuredLogOnDebugLog);
        Assert.IsFalse(options.StructuredLogOnDebugLogWarning);
        Assert.IsFalse(options.StructuredLogOnDebugLogAssertion);
        Assert.IsFalse(options.StructuredLogOnDebugLogError);
        Assert.IsFalse(options.StructuredLogOnDebugLogException);
    }

    [Test]
    public void LoadLegacyAsset_StructuredLoggingSwitchOn_KeepsToggles()
    {
        var options = LoadLegacyAsset(enableStructuredLogging: true, toggles: o =>
        {
            o.StructuredLogOnDebugLog = false;
            o.StructuredLogOnDebugLogWarning = true;
            o.StructuredLogOnDebugLogAssertion = false;
            o.StructuredLogOnDebugLogError = true;
            o.StructuredLogOnDebugLogException = true;
        });

        Assert.IsFalse(options.StructuredLogOnDebugLog);
        Assert.IsTrue(options.StructuredLogOnDebugLogWarning);
        Assert.IsFalse(options.StructuredLogOnDebugLogAssertion);
        Assert.IsTrue(options.StructuredLogOnDebugLogError);
        Assert.IsTrue(options.StructuredLogOnDebugLogException);
    }

    [Test]
    public void LoadLegacyAsset_ToggleChangedAfterMigration_Sticks()
    {
        var migrated = LoadLegacyAsset(enableStructuredLogging: false, toggles: AllOn());
        migrated.StructuredLogOnDebugLogError = true;
        EditorUtility.SetDirty(migrated);
        AssetDatabase.SaveAssets();

        var reloaded = LoadCopy(File.ReadAllText(AssetDatabase.GetAssetPath(migrated)), "Reloaded.asset");

        Assert.IsTrue(reloaded.StructuredLogOnDebugLogError);
        Assert.IsFalse(reloaded.StructuredLogOnDebugLog);
        Assert.IsFalse(reloaded.StructuredLogOnDebugLogWarning);
        Assert.IsFalse(reloaded.StructuredLogOnDebugLogAssertion);
        Assert.IsFalse(reloaded.StructuredLogOnDebugLogException);
    }

    [Test]
    public void LoadLegacyAsset_AttachBreadcrumbsSwitchOff_TurnsOffBreadcrumbsOfStructuredLogTypes()
    {
        var options = LoadLegacyAsset(enableStructuredLogging: true, toggles: WarningAndErrorStructured(),
            addBreadcrumbsWithStructuredLogs: false);

        Assert.IsTrue(options.BreadcrumbsForLogs);
        Assert.IsFalse(options.BreadcrumbsForWarnings);
        Assert.IsTrue(options.BreadcrumbsForAsserts);
        Assert.IsFalse(options.BreadcrumbsForErrors);
    }

    [Test]
    public void LoadLegacyAsset_AttachBreadcrumbsSwitchOn_KeepsBreadcrumbToggles()
    {
        var options = LoadLegacyAsset(enableStructuredLogging: true, toggles: WarningAndErrorStructured(),
            addBreadcrumbsWithStructuredLogs: true);

        AssertAllBreadcrumbsOn(options);
    }

    [Test]
    public void LoadLegacyAsset_StructuredLoggingSwitchOff_KeepsBreadcrumbToggles()
    {
        var options = LoadLegacyAsset(enableStructuredLogging: false, toggles: AllOn(),
            addBreadcrumbsWithStructuredLogs: false);

        AssertAllBreadcrumbsOn(options);
    }

    [Test]
    public void LoadLegacyAsset_BreadcrumbToggleChangedAfterMigration_Sticks()
    {
        var migrated = LoadLegacyAsset(enableStructuredLogging: true, toggles: WarningAndErrorStructured(),
            addBreadcrumbsWithStructuredLogs: false);
        migrated.BreadcrumbsForWarnings = true;
        EditorUtility.SetDirty(migrated);
        AssetDatabase.SaveAssets();

        var reloaded = LoadCopy(File.ReadAllText(AssetDatabase.GetAssetPath(migrated)), "Reloaded.asset");

        Assert.IsTrue(reloaded.BreadcrumbsForWarnings);
        Assert.IsFalse(reloaded.BreadcrumbsForErrors);
    }

    [Test]
    public void LoadLegacyAsset_SendDefaultPiiOn_CollectUserInfoOn()
    {
        var options = LoadWithLegacyKeys(_ => { },
            ("<CollectUserInfo>k__BackingField: 0", "<SendDefaultPii>k__BackingField: 1"));

        Assert.IsTrue(options.CollectUserInfo);
    }

    [Test]
    public void LoadLegacyAsset_LogDebouncingOn_TurnsOnThrottlingWithErrorDebounceTime()
    {
        var options = LoadWithLegacyKeys(_ => { },
            ("_legacyLogDebouncing: 0", "<EnableLogDebouncing>k__BackingField: 1"),
            ("_legacyDebounceTimeError: 1000", "<DebounceTimeError>k__BackingField: 2500"));

        Assert.IsTrue(options.EnableErrorEventThrottling);
        Assert.AreEqual(2500, options.ThrottleDedupeWindow);
        Assert.IsTrue(options.TakeLoadMigration(out var notes));
        Assert.AreEqual(1, notes.Count);
    }

    [Test]
    public void LoadLegacyAsset_LogDebouncingOnWithThrottlingOn_KeepsThrottleWindow()
    {
        var options = LoadWithLegacyKeys(o =>
            {
                o.EnableErrorEventThrottling = true;
                o.ThrottleDedupeWindow = 700;
            },
            ("_legacyLogDebouncing: 0", "<EnableLogDebouncing>k__BackingField: 1"),
            ("_legacyDebounceTimeError: 1000", "<DebounceTimeError>k__BackingField: 2500"));

        Assert.IsTrue(options.EnableErrorEventThrottling);
        Assert.AreEqual(700, options.ThrottleDedupeWindow);
        Assert.IsTrue(options.TakeLoadMigration(out var notes));
        Assert.AreEqual(1, notes.Count);
    }

    [Test]
    public void LoadLegacyAsset_AnrWatchdogOn_TurnsOnAppHangTrackingWithWatchdogTimeout()
    {
        var options = LoadWithLegacyKeys(_ => { },
            ("_legacyAnrWatchdog: 0", "<AnrDetectionEnabled>k__BackingField: 1"),
            ("_legacyAnrTimeout: 5000", "<AnrTimeout>k__BackingField: 8000"));

        Assert.IsTrue(options.EnableAppHangTracking);
        Assert.AreEqual(8000, options.AppHangTimeout);
        Assert.IsTrue(options.TakeLoadMigration(out var notes));
        Assert.AreEqual(1, notes.Count);
    }

    [Test]
    public void LoadLegacyAsset_AnrWatchdogOnWithAppHangTrackingOn_KeepsAppHangTimeout()
    {
        var options = LoadWithLegacyKeys(o =>
            {
                o.EnableAppHangTracking = true;
                o.AppHangTimeout = 3000;
            },
            ("_legacyAnrWatchdog: 0", "<AnrDetectionEnabled>k__BackingField: 1"),
            ("_legacyAnrTimeout: 5000", "<AnrTimeout>k__BackingField: 8000"));

        Assert.IsTrue(options.EnableAppHangTracking);
        Assert.AreEqual(3000, options.AppHangTimeout);
        Assert.IsTrue(options.TakeLoadMigration(out _));
    }

    [Test]
    public void LoadLegacyAsset_AnrWatchdogOff_ChangesNothing()
    {
        var options = LoadWithLegacyKeys(_ => { },
            ("_legacyAnrWatchdog: 0", "<AnrDetectionEnabled>k__BackingField: 0"),
            ("_legacyAnrTimeout: 5000", "<AnrTimeout>k__BackingField: 8000"));

        Assert.IsFalse(options.EnableAppHangTracking);
        Assert.AreEqual(5000, options.AppHangTimeout);
        Assert.IsFalse(options.TakeLoadMigration(out _));
    }

    [Test]
    public void LoadLegacyAsset_ExperimentalAppHangTrackingAndWatchdogOn_TurnsOnAppHangTrackingWithItsOwnTimeout()
    {
        var options = LoadWithLegacyKeys(_ => { },
            ("_legacyNativeAppHangTracking: 0", "<EnableNativeAppHangTracking>k__BackingField: 1"),
            ("_legacyAnrWatchdog: 0", "<AnrDetectionEnabled>k__BackingField: 1"),
            ("_legacyAnrTimeout: 5000", "<AnrTimeout>k__BackingField: 8000"));

        Assert.IsTrue(options.EnableAppHangTracking);
        Assert.AreEqual(5000, options.AppHangTimeout);
        Assert.IsTrue(options.TakeLoadMigration(out var notes));
        Assert.AreEqual(2, notes.Count);
    }

    [Test]
    public void LoadLegacyAsset_ExperimentalAppHangTrackingOn_TurnsOnAppHangTrackingWithNote()
    {
        var options = LoadWithLegacyKeys(_ => { },
            ("_legacyNativeAppHangTracking: 0", "<EnableNativeAppHangTracking>k__BackingField: 1"));

        Assert.IsTrue(options.EnableAppHangTracking);
        Assert.IsTrue(options.TakeLoadMigration(out var notes));
        Assert.AreEqual(1, notes.Count);
    }

    [Test]
    public void LoadLegacyAsset_ExperimentalAppHangTrackingOnWithAppHangTrackingOn_MigratesWithoutNote()
    {
        var options = LoadWithLegacyKeys(o => o.EnableAppHangTracking = true,
            ("_legacyNativeAppHangTracking: 0", "<EnableNativeAppHangTracking>k__BackingField: 1"));

        Assert.IsTrue(options.EnableAppHangTracking);
        Assert.IsTrue(options.TakeLoadMigration(out var notes));
        Assert.AreEqual(0, notes.Count);
    }

    [Test]
    public void LoadLegacyAsset_ExperimentalBackend_IsIgnoredWithNote()
    {
        // Crashpad was 0 in the old enum.
        var options = LoadWithLegacyKeys(_ => { },
            ("_legacyDesktopBackends: -1", "<WindowsBackend>k__BackingField: 0"));

        Assert.AreEqual(WindowsBackend.Native, options.WindowsBackend);
        Assert.IsTrue(options.TakeLoadMigration(out var notes));
        Assert.AreEqual(1, notes.Count);
    }

    [Test]
    public void Migrate_LegacyAsset_SavesAndWarnsOnce()
    {
        var options = LoadWithLegacyKeys(_ => { },
            ("_legacyAnrWatchdog: 0", "<AnrDetectionEnabled>k__BackingField: 1"));
        var path = AssetDatabase.GetAssetPath(options);
        var logger = new UnityTestLogger();

        Assert.IsTrue(OptionsAssetMigration.Migrate(path, logger));
        Assert.IsFalse(OptionsAssetMigration.Migrate(path, logger));

        Assert.AreEqual(1, logger.Logs.Count);
        Assert.AreEqual(LogType.Warning, logger.Logs[0].Item1);
        var saved = File.ReadAllText(path);
        StringAssert.DoesNotContain("AnrDetectionEnabled", saved);
        var reloaded = LoadCopy(saved, "Reloaded.asset");
        Assert.IsTrue(reloaded.EnableAppHangTracking);
        Assert.IsFalse(reloaded.TakeLoadMigration(out _));
    }

    // Writes an options asset, swaps the given current keys for keys of an older format, and loads it fresh from disk.
    private ScriptableSentryUnityOptions LoadWithLegacyKeys(Action<ScriptableSentryUnityOptions> setup,
        params (string current, string legacy)[] keys)
    {
        AssetDatabase.CreateFolder("Assets", Path.GetFileName(_legacyFolder));
        var source = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        setup(source);
        var sourcePath = Path.Combine(_legacyFolder, "Source.asset");
        AssetDatabase.CreateAsset(source, sourcePath);
        AssetDatabase.SaveAssets();

        var yaml = File.ReadAllText(sourcePath);
        foreach (var (current, legacy) in keys)
        {
            StringAssert.Contains(current, yaml); // Sanity check
            yaml = yaml.Replace(current, legacy);
        }

        return LoadCopy(yaml, "Legacy.asset");
    }

    private static Action<ScriptableSentryUnityOptions> WarningAndErrorStructured() => o =>
    {
        o.StructuredLogOnDebugLogWarning = true;
        o.StructuredLogOnDebugLogError = true;
        o.BreadcrumbsForLogs = true;
        o.BreadcrumbsForWarnings = true;
        o.BreadcrumbsForAsserts = true;
        o.BreadcrumbsForErrors = true;
    };

    private static void AssertAllBreadcrumbsOn(ScriptableSentryUnityOptions options)
    {
        Assert.IsTrue(options.BreadcrumbsForLogs);
        Assert.IsTrue(options.BreadcrumbsForWarnings);
        Assert.IsTrue(options.BreadcrumbsForAsserts);
        Assert.IsTrue(options.BreadcrumbsForErrors);
    }

    private static Action<ScriptableSentryUnityOptions> AllOn() => o =>
    {
        o.StructuredLogOnDebugLog = true;
        o.StructuredLogOnDebugLogWarning = true;
        o.StructuredLogOnDebugLogAssertion = true;
        o.StructuredLogOnDebugLogError = true;
        o.StructuredLogOnDebugLogException = true;
    };

    // Writes an options asset as one saved before the per-type toggles stood on their own: with the
    // "Enable Structured Logging" and "Attach logs as breadcrumbs" switches in place of the migration markers.
    // Then loads it fresh from disk.
    private ScriptableSentryUnityOptions LoadLegacyAsset(bool enableStructuredLogging, Action<ScriptableSentryUnityOptions> toggles,
        bool addBreadcrumbsWithStructuredLogs = false)
    {
        AssetDatabase.CreateFolder("Assets", Path.GetFileName(_legacyFolder));
        var source = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        toggles(source);
        var sourcePath = Path.Combine(_legacyFolder, "Source.asset");
        AssetDatabase.CreateAsset(source, sourcePath);
        AssetDatabase.SaveAssets();

        var yaml = File.ReadAllText(sourcePath);
        var legacyYaml = Regex.Replace(yaml, @"_structuredLogTogglesMigrated: \d",
            $"<EnableStructuredLogging>k__BackingField: {(enableStructuredLogging ? 1 : 0)}");
        Assert.AreNotEqual(yaml, legacyYaml); // Sanity check
        var withBreadcrumbSwitch = Regex.Replace(legacyYaml, @"_breadcrumbTogglesMigrated: \d",
            $"<AddBreadcrumbsWithStructuredLogs>k__BackingField: {(addBreadcrumbsWithStructuredLogs ? 1 : 0)}");
        Assert.AreNotEqual(legacyYaml, withBreadcrumbSwitch); // Sanity check
        legacyYaml = withBreadcrumbSwitch;

        return LoadCopy(legacyYaml, "Legacy.asset");
    }

    private ScriptableSentryUnityOptions LoadCopy(string yaml, string fileName)
    {
        var path = Path.Combine(_legacyFolder, fileName);
        File.WriteAllText(path, yaml);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var options = AssetDatabase.LoadAssetAtPath<ScriptableSentryUnityOptions>(path);
        Assert.NotNull(options); // Sanity check
        return options;
    }
}
