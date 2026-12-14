using NUnit.Framework;
using Sentry.Unity.Editor.ConfigurationWindow;
using UnityEngine;

namespace Sentry.Unity.Editor.Tests;

public class EnrichmentTabTests
{
    [Test]
    [TestCase("", "", false, false)]
    [TestCase(" ", "\t", false, false)]
    [TestCase("my-game@1.0", "", true, false)]
    [TestCase("", "staging", false, true)]
    [TestCase("my-game@1.0", "staging", true, true)]
    public void OverrideBoxes_ShowOnlySavedOverrides(string release, string environment,
        bool showsRelease, bool showsEnvironment)
    {
        var options = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>();
        options.ReleaseOverride = release;
        options.EnvironmentOverride = environment;

        var boxes = EnrichmentTab.OverrideBoxes.ForSaved(options);

        Assert.AreEqual(showsRelease, boxes.Release);
        Assert.AreEqual(showsEnvironment, boxes.Environment);
    }
}
