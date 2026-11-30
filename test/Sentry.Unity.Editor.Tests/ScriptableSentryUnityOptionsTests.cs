using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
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
        StringAssert.Contains("SendDefaultPii", optionsAsString);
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

    private static Action<ScriptableSentryUnityOptions> AllOn() => o =>
    {
        o.StructuredLogOnDebugLog = true;
        o.StructuredLogOnDebugLogWarning = true;
        o.StructuredLogOnDebugLogAssertion = true;
        o.StructuredLogOnDebugLogError = true;
        o.StructuredLogOnDebugLogException = true;
    };

    // Writes an options asset as one saved before the per-type toggles stood on their own: with the
    // "Enable Structured Logging" switch in place of the migration marker. Then loads it fresh from disk.
    private ScriptableSentryUnityOptions LoadLegacyAsset(bool enableStructuredLogging, Action<ScriptableSentryUnityOptions> toggles)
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
