using System;
using System.Collections;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Sentry.Unity.Integrations;
using Sentry.Unity.Tests.SharedClasses;
using Sentry.Unity.Tests.Stubs;
using Sentry.Unity.Tests.TestBehaviours;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Sentry.Unity.Tests;

public sealed class IntegrationTests
{
    private TestHttpClientHandler _testHttpClientHandler = null!; // Set in Setup
    private readonly TimeSpan _eventReceiveTimeout = TimeSpan.FromSeconds(1);

    private string _eventMessage = null!; // Set in setup
    private string _identifyingEventValueAttribute = null!; // Set in setup

    [SetUp]
    public void SetUp()
    {
        _testHttpClientHandler = new TestHttpClientHandler("SetupTestHttpClientHandler");
        _eventMessage = Guid.NewGuid() + " Test Event";
        _identifyingEventValueAttribute = CreateAttribute("value", _eventMessage);
    }

    [TearDown]
    public void TearDown()
    {
        if (SentrySdk.IsEnabled)
        {
            SentrySdk.Close();
        }
    }

    [UnityTest]
    public IEnumerator ThrowException_EventContainingMessageGetsCaptured()
    {
        yield return SetupSceneCoroutine("BugFarm");

        using var _ = InitSentrySdk();
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        // We don't want to call testBehaviour.TestException(); because it won't go via Sentry infra.
        // We don't have it in tests, but in scenes.
        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.ThrowException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute));
    }

    [UnityTest]
    public IEnumerator ThrowException_EventIncludesApplicationProductNameAtVersionAsRelease()
    {
        yield return SetupSceneCoroutine("BugFarm");

        var testApp = new TestApplication();
        var expectedAttribute = CreateAttribute("release", $"{testApp.ProductName}@{testApp.Version}");
        using var _ = InitSentrySdk(testApp);
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.ThrowException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute)); // sanity check
        Assert.That(triggeredEvent, Does.Contain(expectedAttribute));
    }

    [UnityTest]
    public IEnumerator ThrowException_CustomReleaseSet_EventIncludesCustomRelease()
    {
        yield return SetupSceneCoroutine("BugFarm");

        var customRelease = "CustomRelease";
        var expectedAttribute = CreateAttribute("release", customRelease);
        using var _ = InitSentrySdk(o => o.Release = customRelease);
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.ThrowException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute)); // sanity check
        Assert.That(triggeredEvent, Does.Contain(expectedAttribute));
    }

    [UnityTest]
    public IEnumerator ThrowException_ProductNameWhitespace_EventIncludesApplicationVersionAsRelease()
    {
        yield return SetupSceneCoroutine("BugFarm");

        // When productName is whitespace, release should be just the version
        var testApp = new TestApplication(productName: " ");
        var expectedAttribute = CreateAttribute("release", testApp.Version);
        using var _ = InitSentrySdk(testApp);
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.ThrowException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute)); // sanity check
        Assert.That(triggeredEvent, Does.Contain(expectedAttribute));
    }

    [UnityTest]
    public IEnumerator ThrowException_ProductNameEmpty_EventIncludesApplicationVersionAsRelease()
    {
        yield return SetupSceneCoroutine("BugFarm");

        // When productName is empty/null, release should be just the version
        var testApp = new TestApplication(productName: "");
        var expectedAttribute = CreateAttribute("release", testApp.Version);
        using var _ = InitSentrySdk(testApp);
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.ThrowException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute)); // sanity check
        Assert.That(triggeredEvent, Does.Contain(expectedAttribute));
    }

    [UnityTest]
    public IEnumerator ThrowException_EditorTest_EventIncludesEditorAsEnvironment()
    {
        yield return SetupSceneCoroutine("BugFarm");

        var expectedAttribute = CreateAttribute("environment", "editor");
        using var _ = InitSentrySdk();
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.ThrowException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute)); // sanity check
        Assert.That(triggeredEvent, Does.Contain(expectedAttribute));
    }

    [UnityTest]
    public IEnumerator ThrowException_UserInfoIsTrue_EventIncludesEnvironmentUserNameAsUserName()
    {
        yield return SetupSceneCoroutine("BugFarm");

        var expectedAttribute = CreateAttribute("username", Environment.UserName);
        using var _ = InitSentrySdk(o =>
        {
            o.ConfigureDataCollection(dataCollection => dataCollection.UserInfo = true);
            o.IsEnvironmentUser = true;
        });
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.ThrowException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute)); // sanity check
        Assert.That(triggeredEvent, Does.Contain(expectedAttribute));
    }

    [UnityTest]
    public IEnumerator ThrowException_UserInfoIsFalse_EventDoesNotIncludeEnvironmentUserNameAsUserName()
    {
        yield return SetupSceneCoroutine("BugFarm");

        var expectedAttribute = CreateAttribute("username", Environment.UserName);
        using var _ = InitSentrySdk();
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.ThrowException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute)); // sanity check
        Assert.That(triggeredEvent, Does.Not.Contain(expectedAttribute));
    }

    [UnityTest]
    public IEnumerator ThrowException_ServerNameSet_EventIncludesServerName()
    {
        yield return SetupSceneCoroutine("BugFarm");

        var expectedAttribute = CreateAttribute("server_name", "my-server");
        using var _ = InitSentrySdk(o => o.ServerName = "my-server");
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.ThrowException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute)); // sanity check
        Assert.That(triggeredEvent, Does.Contain(expectedAttribute));
    }

    [UnityTest]
    public IEnumerator ThrowException_ServerNameNotSetWithUserInfo_EventDoesNotIncludeServerName()
    {
        yield return SetupSceneCoroutine("BugFarm");

        using var _ = InitSentrySdk(o => o.ConfigureDataCollection(dataCollection => dataCollection.UserInfo = true));
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.ThrowException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute)); // sanity check
        Assert.That(triggeredEvent, Does.Not.Contain("\"server_name\""));
    }

    [UnityTest]
    public IEnumerator ThrowException_AttachServerNameIsTrue_EventIncludesMachineNameAsServerName()
    {
        yield return SetupSceneCoroutine("BugFarm");

        var expectedAttribute = CreateAttribute("server_name", Environment.MachineName);
        using var _ = InitSentrySdk(o => o.AttachServerName = true);
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.ThrowException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute)); // sanity check
        Assert.That(triggeredEvent, Does.Contain(expectedAttribute));
    }

    [UnityTest]
    public IEnumerator BugFarmScene_MultipleSentryInit_SendEventForTheLatest()
    {
        yield return SetupSceneCoroutine("BugFarm");

        // Uses the default test DSN and HTTP handler
        using var firstDisposable = InitSentrySdk();

        var secondHttpClientHandler = new TestHttpClientHandler("SecondInit_TestHttpClientHandler");
        using var secondDisposable = InitSentrySdk(o =>
        {
            o.Dsn = "http://publickey@localhost:8000/12345";
            o.CreateHttpMessageHandler = () => secondHttpClientHandler;
        });

        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();
        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.ThrowException), _eventMessage);

        Assert.AreNotEqual(string.Empty, secondHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout));
        Assert.AreEqual(string.Empty, _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout));
    }

    [UnityTest]
    public IEnumerator DebugLogException_IsMarkedUnhandled()
    {
        yield return SetupSceneCoroutine("BugFarm");

        var expectedMechanism = "\"mechanism\":{\"type\":\"Unity.LogException\",\"handled\":false";
        using var _ = InitSentrySdk();
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.DebugLogException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute)); // sanity check
        Assert.That(triggeredEvent, Does.Contain(expectedMechanism));
    }

    [UnityTest]
    public IEnumerator DebugLogError_OnMainThread_IsCapturedAndIsMainThreadIsTrue()
    {
        yield return SetupSceneCoroutine("BugFarm");

        // 'Debug.LogError' is getting captured as message
        _identifyingEventValueAttribute = CreateAttribute("message", _eventMessage);

        using var _ = InitSentrySdk();
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.DebugLogError), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute));
        Assert.That(triggeredEvent, Does.Contain("is_main_thread\":true"));
    }

    [UnityTest]
    public IEnumerator DebugLogError_InTask_IsCapturedAndIsMainThreadIsFalse()
    {
        if (TestEnvironment.IsGitHubActions)
        {
            Assert.Inconclusive("Flaky"); // Ignoring because of flakiness
        }

        yield return SetupSceneCoroutine("BugFarm");

        // 'Debug.LogError' is getting captured as message
        _identifyingEventValueAttribute = CreateAttribute("message", _eventMessage);

        using var _ = InitSentrySdk();
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.DebugLogErrorInTask), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute));
        Assert.That(triggeredEvent, Does.Contain("is_main_thread\":false"));
    }

    [UnityTest]
    public IEnumerator DebugLogException_OnMainThread_IsCapturedAndIsMainThreadIsTrue()
    {
        yield return SetupSceneCoroutine("BugFarm");

        using var _ = InitSentrySdk();
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.DebugLogException), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute));
        Assert.That(triggeredEvent, Does.Contain("is_main_thread\":true"));
    }

    [UnityTest]
    public IEnumerator DebugLogException_InTask_IsCapturedAndIsMainThreadIsFalse()
    {
        if (TestEnvironment.IsGitHubActions)
        {
            Assert.Inconclusive("Flaky"); // Ignoring because of flakiness
        }

        yield return SetupSceneCoroutine("BugFarm");

        using var _ = InitSentrySdk();
        var testBehaviour = new GameObject("TestHolder").AddComponent<TestMonoBehaviour>();

        testBehaviour.gameObject.SendMessage(nameof(testBehaviour.DebugLogExceptionInTask), _eventMessage);

        var triggeredEvent = _testHttpClientHandler.GetEvent(_identifyingEventValueAttribute, _eventReceiveTimeout);
        Assert.That(triggeredEvent, Does.Contain(_identifyingEventValueAttribute));
        Assert.That(triggeredEvent, Does.Contain("is_main_thread\":false"));
    }

    [UnityTest]
    public IEnumerator Init_OptionsAreDefaulted()
    {
        yield return null;

        var expectedOptions = new SentryUnityOptions(application: new TestApplication())
        {
            Dsn = string.Empty // The SentrySDK tries to resolve the DSN from the environment when it's null
        };

        SentryUnityOptions? actualOptions = null;
        using var _ = InitSentrySdk(o =>
        {
            o.Dsn = string.Empty; // InitSentrySDK already sets a test dsn
            actualOptions = o;
        });

        Assert.NotNull(actualOptions);
        ScriptableSentryUnityOptionsTests.AssertOptions(expectedOptions, actualOptions!);
    }

    private static string CreateAttribute(string name, string value) => $"\"{name}\":\"{value}\"";

    internal static IEnumerator SetupSceneCoroutine(string sceneName, [CallerMemberName] string callerName = "")
    {
        Debug.Log($"=== Running: '{callerName}' ===\n");

        // don't fail test if exception is thrown via 'SendMessage', we want to continue
        LogAssert.ignoreFailingMessages = true;

        // load scene with initialized Sentry, SceneManager.LoadSceneAsync(sceneName);
        SceneManager.LoadScene(sceneName);

        // skip a frame for a Unity to properly load a scene
        yield return null;
    }

    private IDisposable InitSentrySdk(Action<SentryUnityOptions>? configure = null)
        => InitSentrySdk(new TestApplication(), configure);

    private IDisposable InitSentrySdk(TestApplication application, Action<SentryUnityOptions>? configure = null)
    {
        var options = new SentryUnityOptions(application: application)
        {
            Dsn = SentryTests.TestDsn,
            CreateHttpMessageHandler = () => _testHttpClientHandler
        };
        configure?.Invoke(options);
        SentrySdk.Init(options);
        return new SentryDisposable();
    }

    private sealed class SentryDisposable : IDisposable
    {
        public void Dispose() => SentrySdk.Close();
    }
}
