using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Sentry.Unity.Editor.Tests;

public class BuildTimeApplicationTests
{
    [TearDown]
    public void TearDown() => BuildTimeApplication.CurrentBuildIsDevelopment = null;

    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public void IsDevelopmentBuild_FollowsTheBuildOverTheCheckbox(bool buildIsDevelopment)
    {
        var checkbox = EditorUserBuildSettings.development;
        try
        {
            EditorUserBuildSettings.development = !buildIsDevelopment;
            BuildTimeApplication.CurrentBuildIsDevelopment = buildIsDevelopment;

            Assert.AreEqual(buildIsDevelopment, BuildTimeApplication.Instance.IsDevelopmentBuild);
        }
        finally
        {
            EditorUserBuildSettings.development = checkbox;
        }
    }

    [Test]
    [TestCase(true, "debug")]
    [TestCase(false, "production")]
    public void Options_Environment_FollowsTheBuild(bool buildIsDevelopment, string expectedEnvironment)
    {
        // In the Editor, every Debug.isDebugBuild is true: the build's own option must decide.
        Assert.True(Debug.isDebugBuild);
        BuildTimeApplication.CurrentBuildIsDevelopment = buildIsDevelopment;

        var options = ScriptableObject.CreateInstance<ScriptableSentryUnityOptions>()
            .ToSentryUnityOptions(BuildTimeApplication.Instance);

        Assert.AreEqual(expectedEnvironment, options.Environment);
    }
}
