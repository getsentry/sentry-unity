using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Sentry.Unity.Editor.Tests;

public class BuildTimeApplicationTests
{
    [TearDown]
    public void TearDown() => DevelopmentBuildFlag.Remember(null);

    [Test]
    [TestCase(BuildOptions.Development, "debug")]
    [TestCase(BuildOptions.None, "production")]
    public void Options_Environment_FollowsTheBuild(BuildOptions buildOptions, string expectedEnvironment)
    {
        // In the Editor, every Debug.isDebugBuild is true: the build's own option must decide.
        Assert.True(Debug.isDebugBuild);
        DevelopmentBuildFlag.Remember(buildOptions);

        var options = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>()
            .ToSentryUnityOptions(BuildTimeApplication.Instance);

        Assert.AreEqual(expectedEnvironment, options.Environment);
    }
}
