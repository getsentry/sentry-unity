using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Sentry.Unity.Editor.Tests;

public class BuildTimeApplicationTests
{
    [TearDown]
    public void TearDown() => BuildTimeApplication.Remember(null);

    [Test]
    [TestCase(BuildOptions.Development, true)]
    [TestCase(BuildOptions.Development | BuildOptions.AllowDebugging, true)]
    [TestCase(BuildOptions.None, false)]
    public void IsDevelopmentBuild_FollowsTheBuildsOptionsOverTheCheckbox(BuildOptions buildOptions, bool expected)
    {
        var checkbox = EditorUserBuildSettings.development;
        try
        {
            EditorUserBuildSettings.development = !expected;
            BuildTimeApplication.Remember(buildOptions);

            Assert.AreEqual(expected, BuildTimeApplication.Instance.IsDevelopmentBuild);
        }
        finally
        {
            EditorUserBuildSettings.development = checkbox;
        }
    }

    [Test]
    [TestCase(BuildOptions.Development, "debug")]
    [TestCase(BuildOptions.None, "production")]
    public void Options_Environment_FollowsTheBuild(BuildOptions buildOptions, string expectedEnvironment)
    {
        // In the Editor, every Debug.isDebugBuild is true: the build's own option must decide.
        Assert.True(Debug.isDebugBuild);
        BuildTimeApplication.Remember(buildOptions);

        var options = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>()
            .ToSentryUnityOptions(BuildTimeApplication.Instance);

        Assert.AreEqual(expectedEnvironment, options.Environment);
    }
}
