using NUnit.Framework;
using UnityEditor;

namespace Sentry.Unity.Editor.Tests;

public class DevelopmentBuildFlagTests
{
    [TearDown]
    public void TearDown() => DevelopmentBuildFlag.Remember(null);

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
            DevelopmentBuildFlag.Remember(buildOptions);

            Assert.AreEqual(expected, DevelopmentBuildFlag.IsDevelopmentBuild);
        }
        finally
        {
            EditorUserBuildSettings.development = checkbox;
        }
    }
}
