using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Sentry.Unity.Tests.SharedClasses;
using Sentry.Unity.Tests.Stubs;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// TODO do we need a real (working) DSN in these tests?
namespace Sentry.Unity.Tests;

public sealed class UnityEventProcessorThreadingTests
{
    private GameObject _gameObject = null!;
    private TestLogger _testLogger = null!;
    private SentryMonoBehaviour _sentryMonoBehaviour = null!;
    private TestApplication _testApplication = null!;

    [SetUp]
    public void SetUp()
    {
        _gameObject = new GameObject("ScopeTest");
        _testLogger = new TestLogger();
        _sentryMonoBehaviour = _gameObject.AddComponent<SentryMonoBehaviour>();
        _testApplication = new();
    }

    [TearDown]
    public void TearDown()
    {
        Object.Destroy(_gameObject);

        if (SentrySdk.IsEnabled)
        {
            SentrySdk.Close();
        }
    }

    public string FormatLogs(List<(SentryLevel, string, Exception?)> logs)
    {
        var sb = new StringBuilder()
            .AppendLine("Logs found:");
        int counter = 1;
        foreach (var log in logs)
        {
            sb = sb.AppendLine($"[{counter}] - Level: {log.Item1} - Message: {log.Item2} - Exception: {log.Item3}");
            counter++;
        }
        return sb.AppendLine(" === END ===").ToString();
    }

    [Test]
    public void SentrySdkCaptureEvent_OnNotUIThread_Succeeds()
    {
        // arrange
        var options = new SentryUnityOptions(application: _testApplication)
        {
            Dsn = SentryTests.TestDsn,
            Enabled = true,
            AttachStacktrace = true,
            Debug = true,
            DiagnosticLogger = _testLogger,
            // Disable caching to avoid file system race conditions between test runs.
            // The cache directory lock mechanism only applies to Windows Player runtime,
            // so parallel tests or residual cache files can cause sharing violations.
            CacheDirectoryPath = null
        };
        SentrySdk.Init(options);

        var sentryEvent = new SentryEvent
        {
            Message = new SentryMessage
            {
                Message = NUnit.Framework.TestContext.CurrentContext.Test.Name
            }
        };

        // act
        Task.Run(() => SentrySdk.CaptureEvent(sentryEvent)).Wait();

        SentrySdk.FlushAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();

        // assert
        var logsFound = _testLogger.Logs.Where(log =>
            log.logLevel >= SentryLevel.Warning &&
                // Ignore expected or harmless warnings
                log.message != "Cache directory is empty." &&
                log.message != "The SDK's Platform Services have not been set up. Native support will be limited.").ToList();

        Assert.Zero(logsFound.Count, FormatLogs(logsFound));

        // Sanity check: At least some logs must have been printed
        Assert.NotZero(_testLogger.Logs.Count(log => log.logLevel <= SentryLevel.Info));
    }

    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public void SentrySdkCaptureEvent(bool captureOnUiThread)
    {
        // arrange
        var systemInfo = new TestSentrySystemInfo
        {
            GraphicsDeviceVendorId = new Lazy<string>(() => "VendorId"),
            GraphicsMultiThreaded = new Lazy<bool>(() => true),
            DeviceType = new Lazy<string>(() => "Android"),
            DeviceModel = new Lazy<string>(() => "DeviceModel"),
            DeviceUniqueIdentifier = new Lazy<string>(() => "83fdd6d4-50b1-4735-a4d1-d4f7de64aff0"),
            IsDebugBuild = new Lazy<bool>(() => true),
            TargetFrameRate = new Lazy<string>(() => "-1"),
            CopyTextureSupport = new Lazy<string>(() => "Basic, Copy3D, DifferentTypes, TextureToRT, RTToTexture"),
            RenderingThreadingMode = new Lazy<string>(() => "MultiThreaded"),
            StartTime = new(() => DateTimeOffset.UtcNow),
        };
        var options = new SentryUnityOptions(_testApplication, _sentryMonoBehaviour, new TestUnityInfo { IL2CPP = true })
        {
            Dsn = "https://b8fd848b31444e80aa102e96d2a6a648@o510466.ingest.sentry.io/5606182",
            Enabled = true,
            AttachStacktrace = true,
            SendDefaultPii = true, // for Device.DeviceUniqueIdentifier
            Debug = true,
            DiagnosticLogger = _testLogger
        };

        // In an actual build, the collection is automatically triggered before the SDK initializes
        MainThreadData.SentrySystemInfo = systemInfo;
        MainThreadData.CollectData();

        SentrySdk.Init(options);

        // Act
        var @event = new SentryEvent
        {
            Message = TestContext.CurrentContext.Test.Name
        };

        // Events should have the same context, regardless of the thread they were issued on.
        if (captureOnUiThread)
        {
            SentrySdk.CaptureEvent(@event);
        }
        else
        {
            var task = Task.Run(() => SentrySdk.CaptureEvent(@event));
            Thread.Sleep(10);
            task.Wait();
        }

        SentrySdk.FlushAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();

        // Assert
        Assert.AreEqual(systemInfo.GraphicsDeviceVendorId!.Value, @event.Contexts.Gpu.VendorId);
        Assert.AreEqual(systemInfo.GraphicsMultiThreaded!.Value, @event.Contexts.Gpu.MultiThreadedRendering);
        Assert.AreEqual(systemInfo.DeviceType!.Value, @event.Contexts.Device.DeviceType);
        Assert.AreEqual(systemInfo.DeviceModel!.Value, @event.Contexts.Device.Model);
        Assert.AreEqual(systemInfo.DeviceUniqueIdentifier!.Value, @event.Contexts.Device.DeviceUniqueIdentifier);
        Assert.AreEqual(systemInfo.IsDebugBuild!.Value ? "debug" : "release", @event.Contexts.App.BuildType);
        if (captureOnUiThread)
        {
            Assert.IsNotNull(@event.Contexts.App.Memory);
        }

        @event.Contexts.TryGetValue(Unity.Protocol.Unity.Type, out var unityProtocolObject);
        var unityContext = unityProtocolObject as Unity.Protocol.Unity;
        Assert.IsNotNull(unityContext);
        Assert.AreEqual(systemInfo.TargetFrameRate!.Value, unityContext!.TargetFrameRate);
        Assert.AreEqual(systemInfo.CopyTextureSupport!.Value, unityContext.CopyTextureSupport);
        Assert.AreEqual(systemInfo.RenderingThreadingMode!.Value, unityContext.RenderingThreadingMode);
        Assert.AreEqual(captureOnUiThread ? SceneManager.GetActiveScene().name : null, unityContext.ActiveSceneName);

        Assert.IsNull(@event.ServerName);
    }
}

public sealed class UnityEventProcessorTests
{
    private GameObject _gameObject = null!;
    private SentryMonoBehaviour _sentryMonoBehaviour = null!;
    private SentryUnityOptions _sentryOptions = null!;
    private TestApplication _testApplication = null!;

    [SetUp]
    public void SetUp()
    {
        _gameObject = new GameObject("ProcessorTest");
        _sentryMonoBehaviour = _gameObject.AddComponent<SentryMonoBehaviour>();
        _testApplication = new TestApplication();
        _sentryOptions = new SentryUnityOptions(application: _testApplication)
        {
            Debug = true,
            DiagnosticLogger = new TestLogger()
        };
    }

    [TearDown]
    public void TearDown()
    {
        Object.Destroy(_gameObject);
    }

    [Test]
    public void SdkInfo_Correct()
    {
        // arrange
        var sut = new UnityScopeUpdater(_sentryOptions, _testApplication);
        var scope = new Scope(_sentryOptions);

        // act
        sut.ConfigureScope(scope);

        // assert
        Assert.AreEqual(UnitySdkInfo.Name, scope.Sdk.Name);
        Assert.AreEqual(UnitySdkInfo.Version, scope.Sdk.Version);

        var package = scope.Sdk.Packages.FirstOrDefault();
        Assert.IsNotNull(package);
        Assert.AreEqual(UnitySdkInfo.PackageName, package!.Name);
        Assert.AreEqual(UnitySdkInfo.Version, package!.Version);
    }

    [TestCaseSource(nameof(EditorSimulatorValues))]
    public void EventDeviceSimulator_SetCorrectly(bool isEditor, bool? isSimulator)
    {
        // arrange
        var testApplication = new TestApplication(isEditor);
        var sut = new UnityScopeUpdater(_sentryOptions, testApplication);
        var scope = new Scope(_sentryOptions);

        // act
        sut.ConfigureScope(scope);

        // assert
        Assert.AreEqual(scope.Contexts.Device.Simulator, isSimulator);
    }

    private static readonly object[] EditorSimulatorValues =
    {
        new object[] { true, true },
        new object[] { false, null! }
    };

    [Test]
    public void DeviceUniqueIdentifierWithSendDefaultPii_IsNotNull()
    {
        // arrange
        MainThreadData.SentrySystemInfo = new TestSentrySystemInfo
        {
            DeviceUniqueIdentifier = new Lazy<string>(() => "83fdd6d4-50b1-4735-a4d1-d4f7de64aff0")
        };
        MainThreadData.CollectData();

        var sentryOptions = new SentryUnityOptions(application: _testApplication) { SendDefaultPii = true };
        var sut = new UnityScopeUpdater(sentryOptions, _testApplication);
        var scope = new Scope(sentryOptions);

        // act
        sut.ConfigureScope(scope);

        // act

        // assert
        Assert.IsNotNull(scope.Contexts.Device.DeviceUniqueIdentifier);
    }

    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public void DeviceName_SetOnlyWithSendDefaultPii(bool sendDefaultPii)
    {
        // arrange
        MainThreadData.SentrySystemInfo = new TestSentrySystemInfo { DeviceName = "Jane's iPhone" };
        MainThreadData.CollectData();

        var sentryOptions = new SentryUnityOptions(application: _testApplication) { SendDefaultPii = sendDefaultPii };
        var sut = new UnityScopeUpdater(sentryOptions, _testApplication);
        var scope = new Scope(sentryOptions);

        // act
        sut.ConfigureScope(scope);

        // assert
        Assert.AreEqual(sendDefaultPii ? "Jane's iPhone" : null, scope.Contexts.Device.Name);
    }

    [Test]
    public void AppProtocol_Assigned()
    {
        // arrange
        MainThreadData.SentrySystemInfo = new TestSentrySystemInfo
        {
            StartTime = new Lazy<DateTimeOffset>(() => DateTimeOffset.UtcNow),
            IsDebugBuild = new Lazy<bool>(() => true)
        };
        MainThreadData.CollectData();

        _testApplication = new TestApplication(productName: "TestGame");
        var sut = new UnityScopeUpdater(_sentryOptions, _testApplication);
        var scope = new Scope(_sentryOptions);

        // act
        sut.ConfigureScope(scope);

        // assert
        Assert.IsNotNull(scope.Contexts.App.Name);
        Assert.IsNotNull(scope.Contexts.App.StartTime);
        Assert.IsNotNull(scope.Contexts.App.BuildType);
    }

    [Test]
    public void AppMemory_SetByEventProcessor()
    {
        // arrange
        var unityEventProcessor = new UnityEventProcessor(_sentryOptions, new TestUnityInfo());
        var sentryEvent = new SentryEvent();

        // act
        unityEventProcessor.Process(sentryEvent);

        // assert
        Assert.IsNotNull(sentryEvent.Contexts.App.Memory);
    }

    [Test]
    public void Process_NativeConnectionSet_SetsDeviceConnection()
    {
        _sentryOptions.NativeConnection = () => ("cellular", "5g");
        var sut = new UnityEventProcessor(_sentryOptions, new TestUnityInfo());
        var sentryEvent = new SentryEvent();

        sut.Process(sentryEvent);

        Assert.AreEqual("cellular", sentryEvent.Contexts.Device.ConnectionType);
        Assert.AreEqual("5g", sentryEvent.Contexts.Device.ConnectionEffectiveType);
    }

    [Test]
    public void Process_NativeConnectionNotSet_LeavesDeviceConnectionEmpty()
    {
        var sut = new UnityEventProcessor(_sentryOptions, new TestUnityInfo());
        var sentryEvent = new SentryEvent();

        sut.Process(sentryEvent);

        Assert.IsNull(sentryEvent.Contexts.Device.ConnectionType);
        Assert.IsNull(sentryEvent.Contexts.Device.ConnectionEffectiveType);
    }

    [Test]
    public void Process_OffMainThread_DoesNotCallNativeConnection()
    {
        var called = false;
        _sentryOptions.NativeConnection = () =>
        {
            called = true;
            return ("wifi", null);
        };
        var sut = new UnityEventProcessor(_sentryOptions, new TestUnityInfo());
        var sentryEvent = new SentryEvent();

        Task.Run(() => sut.Process(sentryEvent)).Wait();

        Assert.IsFalse(called);
        Assert.IsNull(sentryEvent.Contexts.Device.ConnectionType);
    }

    [Test]
    public void AppMemory_SetByEventProcessorForTransactions()
    {
        // arrange
        var unityEventProcessor = new UnityEventProcessor(_sentryOptions, new TestUnityInfo());
        var transaction = new SentryTransaction("test-transaction", "test-operation");

        // act
        unityEventProcessor.Process(transaction);

        // assert
        Assert.IsNotNull(transaction.Contexts.App.Memory);
    }

    [Test]
    public void AppProtocol_AppNameIsApplicationName()
    {
        // arrange
        _testApplication = new TestApplication(productName: "TestGame");
        var sut = new UnityScopeUpdater(_sentryOptions, _testApplication);
        var scope = new Scope(_sentryOptions);

        // act
        sut.ConfigureScope(scope);

        // assert
        Assert.AreEqual(scope.Contexts.App.Name, _testApplication.ProductName);
    }

    [Test]
    public void UserId_SetIfEmpty()
    {
        // arrange
        var options = new SentryUnityOptions(application: _testApplication) { DefaultUserId = "foo" };
        var sut = new UnityScopeUpdater(options, _testApplication);
        var scope = new Scope(options);

        // act
        sut.ConfigureScope(scope);

        // assert
        Assert.AreEqual(scope.User.Id, options.DefaultUserId);
    }

    [Test]
    public void UserId_DefaultUserIdOverwritesPreExisting()
    {
        // arrange - simulates the .NET SDK's GlobalRootScopeIntegration pre-setting User.Id
        // before UnityScopeIntegration runs. Unity's native installation id (DefaultUserId)
        // must win so managed events and native crashes share the same User.Id.
        var options = new SentryUnityOptions(application: _testApplication) { DefaultUserId = "native-id" };
        var sut = new UnityScopeUpdater(options, _testApplication);
        var scope = new Scope(options);
        scope.User.Id = "dotnet-installation-id";

        // act
        sut.ConfigureScope(scope);

        // assert
        Assert.AreEqual("native-id", scope.User.Id);
    }

    [Test]
    public void UserId_DefaultUserIdIsSet()
    {
        // arrange
        var options = new SentryUnityOptions(application: _testApplication) { DefaultUserId = "native-id" };

        var sut = new UnityScopeUpdater(options, _testApplication);
        var scope = new Scope(options);

        // act
        sut.ConfigureScope(scope);

        // assert
        Assert.AreEqual("native-id", scope.User.Id);
    }

    [Test]
    public void UserId_ScopeSync_TriggeredWhenUserIdSet()
    {
        // arrange - enable scope sync with a tracking observer
        var options = new SentryUnityOptions(application: _testApplication) { DefaultUserId = "sync-test-id" };
        var observer = new TestScopeObserver(options);
        options.ScopeObserver = observer;
        options.EnableScopeSync = true;

        var sut = new UnityScopeUpdater(options, _testApplication);
        var scope = new Scope(options);

        // act
        sut.ConfigureScope(scope);

        // assert - the observer should have received the SetUser call via PropertyChanged
        Assert.IsNotNull(observer.LastUser, "ScopeObserver.SetUser should have been called");
        Assert.AreEqual("sync-test-id", observer.LastUser!.Id);
    }

    [Test]
    public void UserId_ScopeSync_TriggeredEvenWhenUserAlreadySet()
    {
        // arrange - simulates the .NET SDK pre-setting User.Id before UnityScopeIntegration runs.
        // PopulateUser must still overwrite with DefaultUserId so the native SDK receives the
        // native installation id via the scope observer.
        var options = new SentryUnityOptions(application: _testApplication) { DefaultUserId = "native-id" };
        var observer = new TestScopeObserver(options);
        options.ScopeObserver = observer;
        options.EnableScopeSync = true;

        var sut = new UnityScopeUpdater(options, _testApplication);
        var scope = new Scope(options);
        scope.User.Id = "dotnet-installation-id";

        // Reset observer after the initial scope.User.Id set above triggered it
        observer.LastUser = null;

        // act
        sut.ConfigureScope(scope);

        // assert - PopulateUser overwrote and synced the native id
        Assert.IsNotNull(observer.LastUser, "ScopeObserver.SetUser should be called when DefaultUserId is set");
        Assert.AreEqual("native-id", observer.LastUser!.Id);
    }

    [Test]
    public void Environment_ScopeSync_ForwardedToObserver()
    {
        // arrange - enable scope sync with a tracking observer
        var options = new SentryUnityOptions(application: _testApplication);
        var observer = new TestScopeObserver(options);
        options.ScopeObserver = observer;
        options.EnableScopeSync = true;

        var scope = new Scope(options);

        // act
        scope.Environment = "the-environment";

        // assert
        Assert.AreEqual("the-environment", observer.LastEnvironment);
    }

    [Test]
    public void Environment_ScopeSyncDisabled_NotForwardedToObserver()
    {
        // arrange
        var options = new SentryUnityOptions(application: _testApplication);
        var observer = new TestScopeObserver(options);
        options.ScopeObserver = observer;
        options.EnableScopeSync = false;

        var scope = new Scope(options);

        // act
        scope.Environment = "the-environment";

        // assert
        Assert.IsNull(observer.LastEnvironment);
    }

    [Test]
    public void SetEnvironment_DelegatesToImpl()
    {
        // arrange
        var options = new SentryUnityOptions(application: _testApplication);
        var observer = new TestScopeObserver(options);

        // act
        observer.SetEnvironment("the-environment");

        // assert
        Assert.AreEqual("the-environment", observer.LastEnvironment);
    }

    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public void Reset_DropsWhatThisInitializationSynced(bool clearBreadcrumbs)
    {
        // arrange
        var options = new SentryUnityOptions(application: _testApplication);
        var observer = new TestScopeObserver(options);
        observer.Tags["set-by-the-app"] = "kept";
        observer.SetTag("game-tag", "value");
        observer.SetTag("unset-tag", "value");
        observer.UnsetTag("unset-tag");
        observer.SetExtra("game-extra", "value");
        observer.SetUser(new SentryUser { Id = "game-user" });
        observer.AddAttachment(new SentryAttachment(AttachmentType.Default,
            new ByteAttachmentContent(new byte[] { 1 }), "file.bin", null));

        // act
        observer.Reset(clearBreadcrumbs);

        // assert
        CollectionAssert.AreEquivalent(new[] { "set-by-the-app" }, observer.Tags.Keys);
        Assert.IsEmpty(observer.Extras);
        Assert.IsNull(observer.LastUser);
        Assert.IsTrue(observer.AttachmentsCleared);
        Assert.AreEqual(clearBreadcrumbs, observer.BreadcrumbsCleared);
    }

    [Test]
    public void OperatingSystemProtocol_Assigned()
    {
        // arrange
        var systemInfo = new TestSentrySystemInfo { OperatingSystem = "Windows" };
        MainThreadData.SentrySystemInfo = systemInfo;
        MainThreadData.CollectData();

        var sut = new UnityScopeUpdater(_sentryOptions, _testApplication);
        var scope = new Scope(_sentryOptions);

        // act
        sut.ConfigureScope(scope);

        // assert
        Assert.AreEqual(systemInfo.OperatingSystem, scope.Contexts.OperatingSystem.RawDescription);
    }

    [Test]
    public void DeviceProtocol_Assigned()
    {
        const long toByte = 1048576L; // in `UnityEventProcessor.PopulateDevice`
        var systemInfo = new TestSentrySystemInfo
        {
            ProcessorCount = 1,
            DeviceType = new Lazy<string>(() => "Console"),
            CpuDescription = "Intel(R) Core(TM)2 Quad CPU Q6600 @ 2.40GHz",
            SupportsVibration = true,
            DeviceName = "hostname",
            DeviceModel = new Lazy<string>(() => "Samsung Galaxy S3"),
            SystemMemorySize = 16000
        };
        MainThreadData.SentrySystemInfo = systemInfo;
        MainThreadData.CollectData();

        _sentryOptions.SendDefaultPii = true; // for Device.Name
        var sut = new UnityScopeUpdater(_sentryOptions, _testApplication);
        var scope = new Scope(_sentryOptions);

        // act
        sut.ConfigureScope(scope);

        // assert
        var device = scope.Contexts.Device;
        Assert.AreEqual(systemInfo.ProcessorCount, device.ProcessorCount);
        Assert.AreEqual(systemInfo.DeviceType!.Value, device.DeviceType);
        Assert.AreEqual(systemInfo.CpuDescription, device.CpuDescription);
        Assert.AreEqual(systemInfo.SupportsVibration, device.SupportsVibration);
        Assert.AreEqual(systemInfo.DeviceName, device.Name);
        Assert.AreEqual(systemInfo.DeviceModel!.Value, device.Model);
        Assert.AreEqual(systemInfo.SystemMemorySize * toByte, device.MemorySize);
    }

    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public void UnityProtocol_Assigned(bool isIL2CPP)
    {
        var systemInfo = new TestSentrySystemInfo
        {
            EditorVersion = "TestEditorVersion2022.3.2f1",
            InstallMode = "Editor",
            TargetFrameRate = new Lazy<string>(() => "-1"),
            CopyTextureSupport = new Lazy<string>(() => "Basic, Copy3D, DifferentTypes, TextureToRT, RTToTexture"),
            RenderingThreadingMode = new Lazy<string>(() => "MultiThreaded")
        };
        MainThreadData.SentrySystemInfo = systemInfo;
        MainThreadData.CollectData();

        var sut = new UnityScopeUpdater(_sentryOptions, _testApplication);
        var scope = new Scope(_sentryOptions);

        // act
        sut.ConfigureScope(scope);

        // assert
        scope.Contexts.TryGetValue(Unity.Protocol.Unity.Type, out var unityProtocolObject);
        var unityProtocol = unityProtocolObject as Unity.Protocol.Unity;
        Assert.IsNotNull(unityProtocol);
        Assert.AreEqual(systemInfo.EditorVersion, unityProtocol!.EditorVersion);
        Assert.AreEqual(systemInfo.InstallMode, unityProtocol.InstallMode);
        Assert.AreEqual(systemInfo.TargetFrameRate!.Value, unityProtocol.TargetFrameRate);
        Assert.AreEqual(systemInfo.CopyTextureSupport!.Value, unityProtocol.CopyTextureSupport);
        Assert.AreEqual(systemInfo.RenderingThreadingMode!.Value, unityProtocol.RenderingThreadingMode);
    }

    [Test]
    public void GpuProtocol_Assigned()
    {
        var systemInfo = new TestSentrySystemInfo
        {
            GraphicsDeviceId = 1,
            GraphicsDeviceName = "GeForce RTX 3090",
            GraphicsDeviceVendorId = new Lazy<string>(() => "25"),
            GraphicsDeviceVendor = "NVIDIA",
            GraphicsMemorySize = 24000,
            GraphicsMultiThreaded = new Lazy<bool>(() => true),
            NpotSupport = "true",
            GraphicsDeviceVersion = "version212134",
            GraphicsDeviceType = "devicetype",
            MaxTextureSize = 1680,
            SupportsDrawCallInstancing = true,
            SupportsRayTracing = true,
            SupportsComputeShaders = true,
            SupportsGeometryShaders = true
        };
        MainThreadData.SentrySystemInfo = systemInfo;
        MainThreadData.CollectData();

        var sut = new UnityScopeUpdater(_sentryOptions, _testApplication);
        var scope = new Scope(_sentryOptions);

        // act
        sut.ConfigureScope(scope);

        // assert
        var gpu = scope.Contexts.Gpu;
        Assert.AreEqual(systemInfo.GraphicsDeviceId, gpu.Id);
        Assert.AreEqual(systemInfo.GraphicsDeviceName, gpu.Name);
        Assert.AreEqual(systemInfo.GraphicsDeviceVendorId!.Value, gpu.VendorId);
        Assert.AreEqual(systemInfo.GraphicsDeviceVendor, gpu.VendorName);
        Assert.AreEqual(systemInfo.GraphicsMemorySize, gpu.MemorySize);
        Assert.AreEqual(systemInfo.GraphicsMultiThreaded!.Value, gpu.MultiThreadedRendering);
        Assert.AreEqual(systemInfo.NpotSupport, gpu.NpotSupport);
        Assert.AreEqual(systemInfo.GraphicsDeviceVersion, gpu.Version);
        Assert.AreEqual(systemInfo.GraphicsDeviceType, gpu.ApiType);
        Assert.AreEqual(systemInfo.MaxTextureSize, gpu.MaxTextureSize);
        Assert.AreEqual(systemInfo.SupportsDrawCallInstancing, gpu.SupportsDrawCallInstancing);
        Assert.AreEqual(systemInfo.SupportsRayTracing, gpu.SupportsRayTracing);
        Assert.AreEqual(systemInfo.SupportsComputeShaders, gpu.SupportsComputeShaders);
        Assert.AreEqual(systemInfo.SupportsGeometryShaders, gpu.SupportsGeometryShaders);
    }

    [Test]
    public void GpuProtocolGraphicsShaderLevel_Assigned(
        [ValueSource(nameof(ShaderLevels))] (int, string) shaderValue)
    {
        var (shaderLevel, shaderDescription) = shaderValue;
        MainThreadData.SentrySystemInfo = new TestSentrySystemInfo { GraphicsShaderLevel = shaderLevel };
        MainThreadData.CollectData();

        var sut = new UnityScopeUpdater(_sentryOptions, _testApplication);
        var scope = new Scope(_sentryOptions);

        // act
        sut.ConfigureScope(scope);

        // assert
        Assert.AreEqual(shaderDescription, scope.Contexts.Gpu.GraphicsShaderLevel);
    }

    private static readonly (int shaderLevel, string shaderDescription)[] ShaderLevels =
    {
        (20, "Shader Model 2.0"),
        (25, "Shader Model 2.5"),
        (30, "Shader Model 3.0"),
        (35, "OpenGL ES 3.0"),
        (40, "Shader Model 4.0"),
        (45, "Metal / OpenGL ES 3.1"),
        (46, "OpenGL 4.1"),
        (50, "Shader Model 5.0"),
        (21, "21")
    };

    [Test]
    public void GpuProtocolGraphicsShaderLevelMinusOne_Ignored()
    {
        var systemInfo = new TestSentrySystemInfo
        {
            GraphicsShaderLevel = -1
        };

        var sut = new UnityScopeUpdater(_sentryOptions, _testApplication);
        var scope = new Scope(_sentryOptions);

        // act
        MainThreadData.SentrySystemInfo = systemInfo;
        MainThreadData.CollectData();
        sut.ConfigureScope(scope);

        // assert
        Assert.IsNull(scope.Contexts.Gpu.GraphicsShaderLevel);
    }

    [Test]
    [TestCase(true, true)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(false, false)]
    public void Process_SetsActiveSceneName(bool isEditor, bool isIL2CPP)
    {
        var application = new TestApplication { IsEditor = isEditor };
        var sentryOptions = new SentryUnityOptions(application: application);
        var unityInfo = new TestUnityInfo { IL2CPP = isIL2CPP };
        var sceneManager = new SceneManagerIntegrationTests.FakeSceneManager { ActiveSceneName = "TestScene" };
        var sut = new UnityEventProcessor(sentryOptions, unityInfo, application, sceneManager);
        var sentryEvent = new SentryEvent();

        sut.Process(sentryEvent);

        sentryEvent.Contexts.TryGetValue(Unity.Protocol.Unity.Type, out var unityProtocolObject);
        var unityProtocol = unityProtocolObject as Unity.Protocol.Unity;
        Assert.NotNull(unityProtocol);
        Assert.AreEqual(isEditor || isIL2CPP ? sceneManager.GetActiveScene().Name : null, unityProtocol!.ActiveSceneName);
    }
}

internal sealed class TestSentrySystemInfo : ISentrySystemInfo
{
    public int? MainThreadId { get; set; } = Thread.CurrentThread.ManagedThreadId;
    public string? OperatingSystem { get; set; }
    public int? ProcessorCount { get; set; }
    public bool? SupportsVibration { get; set; }
    public Lazy<string>? DeviceType { get; set; }
    public string? CpuDescription { get; set; }
    public string? DeviceName { get; set; }
    public Lazy<string>? DeviceUniqueIdentifier { get; set; }
    public Lazy<string>? DeviceModel { get; set; }
    public int? SystemMemorySize { get; set; }
    public int? GraphicsDeviceId { get; set; }
    public string? GraphicsDeviceName { get; set; }
    public Lazy<string>? GraphicsDeviceVendorId { get; set; }
    public string? GraphicsDeviceVendor { get; set; }
    public int? GraphicsMemorySize { get; set; }
    public Lazy<bool>? GraphicsMultiThreaded { get; set; }
    public string? NpotSupport { get; set; }
    public string? GraphicsDeviceVersion { get; set; }
    public string? GraphicsDeviceType { get; set; }
    public int? MaxTextureSize { get; set; }
    public bool? SupportsDrawCallInstancing { get; set; }
    public bool? SupportsRayTracing { get; set; }
    public bool? SupportsComputeShaders { get; set; }
    public bool? SupportsGeometryShaders { get; set; }
    public int? GraphicsShaderLevel { get; set; }
    public bool? GraphicsUVStartsAtTop { get; }
    public Lazy<bool>? IsDebugBuild { get; set; }
    public string? EditorVersion { get; set; }
    public string? InstallMode { get; set; }
    public Lazy<string>? TargetFrameRate { get; set; }
    public Lazy<string>? CopyTextureSupport { get; set; }
    public Lazy<string>? RenderingThreadingMode { get; set; }
    public Lazy<DateTimeOffset>? StartTime { get; set; }
}

internal sealed class TestScopeObserver : ScopeObserver
{
    public SentryUser? LastUser { get; set; }
    public string? LastEnvironment { get; set; }
    public Dictionary<string, string> Tags { get; } = new();
    public Dictionary<string, string> Extras { get; } = new();
    public bool AttachmentsCleared { get; private set; }
    public bool BreadcrumbsCleared { get; private set; }

    public TestScopeObserver(SentryOptions options) : base("Test", options) { }

    public override void AddBreadcrumbImpl(Breadcrumb breadcrumb) { }
    public override void SetExtraImpl(string key, string? value)
    {
        if (value is null)
        {
            Extras.Remove(key);
        }
        else
        {
            Extras[key] = value;
        }
    }
    public override void SetTagImpl(string key, string value) => Tags[key] = value;
    public override void UnsetTagImpl(string key) => Tags.Remove(key);
    public override void ClearBreadcrumbsImpl() => BreadcrumbsCleared = true;
    public override void SetUserImpl(SentryUser user) => LastUser = user;
    public override void UnsetUserImpl() => LastUser = null;
    public override void SetTraceImpl(SentryId traceId, SpanId spanId) { }
    public override void SetEnvironmentImpl(string? environment) => LastEnvironment = environment;
    public override void AddFileAttachmentImpl(string filePath, string fileName, string? contentType) { }
    public override void AddByteAttachmentImpl(byte[] data, string fileName, string? contentType) { }
    public override void ClearAttachmentsImpl() => AttachmentsCleared = true;
}
