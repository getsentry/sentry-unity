using NUnit.Framework;
using Sentry.Unity.Tests.SharedClasses;
using UnityEngine;

namespace Sentry.Unity.Editor.Tests;

public class SendDefaultPiiBuildPreProcessTests
{
    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public void Warn_SendDefaultPii_WarnsOnlyWhenSet(bool sendDefaultPii)
    {
#pragma warning disable CS0618
        var options = new SentryUnityOptions { SendDefaultPii = sendDefaultPii };
#pragma warning restore CS0618
        var logger = new UnityTestLogger();

        Assert.AreEqual(sendDefaultPii, SendDefaultPiiBuildPreProcess.Warn(options, logger));

        Assert.AreEqual(sendDefaultPii ? 1 : 0, logger.Logs.Count);
        if (sendDefaultPii)
        {
            Assert.AreEqual(LogType.Warning, logger.Logs[0].Item1);
            StringAssert.Contains("ConfigureDataCollection", logger.Logs[0].Item3);
        }
    }
}
