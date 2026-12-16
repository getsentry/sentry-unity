using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using NUnit.Framework;
using Sentry.Extensibility;
using Sentry.Unity.Tests.SharedClasses;

namespace Sentry.Unity.Android.Tests;

public class IsrgRootX1FallbackTests
{
    private const string SaasDsn = "https://key@o1.ingest.sentry.io/1";
    private const string DsnHost = "o1.ingest.sentry.io";

    // Self-signed, valid until 2126. SAN: IP:127.0.0.1, DNS:*.ingest.sentry.io, DNS:sentry.io. CN=o1.ingest.sentry.io
    private const string SanCertificatePem =
        "-----BEGIN CERTIFICATE-----\n" +
        "MIIBojCCAUigAwIBAgIUFXC1Lpv2VHULiqieZPHB7pRi/ZIwCgYIKoZIzj0EAwIw\n" +
        "HjEcMBoGA1UEAwwTbzEuaW5nZXN0LnNlbnRyeS5pbzAgFw0yNjExMjQxMTU2NDda\n" +
        "GA8yMTI2MTAzMTExNTY0N1owHjEcMBoGA1UEAwwTbzEuaW5nZXN0LnNlbnRyeS5p\n" +
        "bzBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABIU7GP1+jYv5kASKL/lLzw5BwUnp\n" +
        "nvqYAGO/tc/olpLcmL5Shb64HVk9lenrAWEG7suXUvdxmRBTWknVQJLyv6CjYjBg\n" +
        "MB0GA1UdDgQWBBQGe4nMuKVRCr9Ki837Fe5IvHrfJzAPBgNVHRMBAf8EBTADAQH/\n" +
        "MC4GA1UdEQQnMCWHBH8AAAGCEiouaW5nZXN0LnNlbnRyeS5pb4IJc2VudHJ5Lmlv\n" +
        "MAoGCCqGSM49BAMCA0gAMEUCIQCaFmFhHlepECVWtgBbIobfz+MjJ1zSpNfBDuDH\n" +
        "3UFhcQIgYCLQhydyNkUFrpdGl5UPf9O8DR/btWIqcVThBLyx530=\n" +
        "-----END CERTIFICATE-----\n";

    // Self-signed, valid until 2126, no SAN. CN=o1.ingest.sentry.io
    private const string NoSanCertificatePem =
        "-----BEGIN CERTIFICATE-----\n" +
        "MIIBcjCCARigAwIBAgIUXfxBXVT0Bct8pKkzP62ixScM9i8wCgYIKoZIzj0EAwIw\n" +
        "HjEcMBoGA1UEAwwTbzEuaW5nZXN0LnNlbnRyeS5pbzAgFw0yNjExMjQxMTU2NDda\n" +
        "GA8yMTI2MTAzMTExNTY0N1owHjEcMBoGA1UEAwwTbzEuaW5nZXN0LnNlbnRyeS5p\n" +
        "bzBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABOCEEMNG5WXkSX794H1izG1a9M5D\n" +
        "0BNQv/CLEeOmA8Fgd2fU1+bTR6GhsjCJuQAiyMfmwrkEkJy2K9EeeN/Z8FijMjAw\n" +
        "MB0GA1UdDgQWBBSrsyfK1hxwWtZVcbhKc7ZWKaPwqDAPBgNVHRMBAf8EBTADAQH/\n" +
        "MAoGCCqGSM49BAMCA0gAMEUCIGlwBsqeNSi6czU2vZSMQNvyivfdPAHc1tVP1R02\n" +
        "OtugAiEA0SzTirumi/53Y/EpGeDH+deF2VoaPQUiueiWr3qY3GE=\n" +
        "-----END CERTIFICATE-----\n";

    private Func<int?> _originalSdkIntReader = null!;
    private Func<byte[], IDiagnosticLogger?, IChainVerifier> _originalVerifierFactory = null!;
    private IChainVerifier? _originalSharedVerifier;
    private IAndroidJNI _originalJni = null!;
    private TestLogger _logger = null!;

    [SetUp]
    public void SetUp()
    {
        _originalSdkIntReader = IsrgRootX1Fallback.SdkIntReader;
        _originalVerifierFactory = IsrgRootX1Fallback.TrustManagerVerifierFactory;
        _originalSharedVerifier = IsrgRootX1Fallback.SharedVerifier;
        _originalJni = IsrgRootX1Fallback.Jni;
        IsrgRootX1Fallback.TrustManagerVerifierFactory = (_, _) => new StubVerifier();
        IsrgRootX1Fallback.SharedVerifier = null;
        IsrgRootX1Fallback.Jni = new ThreadRecordingJNI();
        _logger = new TestLogger();
    }

    [TearDown]
    public void TearDown()
    {
        IsrgRootX1Fallback.SdkIntReader = _originalSdkIntReader;
        IsrgRootX1Fallback.TrustManagerVerifierFactory = _originalVerifierFactory;
        (IsrgRootX1Fallback.SharedVerifier as JniThreadChainVerifier)?.Stop();
        IsrgRootX1Fallback.SharedVerifier = _originalSharedVerifier;
        IsrgRootX1Fallback.Jni = _originalJni;
    }

    private static X509Certificate2 Certificate(string pem) => new(IsrgRootX1Fallback.DecodePem(pem));

    private SentryUnityOptions Options(string? dsn = SaasDsn) => new() { Dsn = dsn, Debug = true, DiagnosticLogger = _logger };

    // When it applies

    [Test]
    [TestCase(24, true)]
    [TestCase(25, true)]
    [TestCase(26, false)]
    [TestCase(34, false)]
    public void ShouldApply_DependsOnSdkInt(int sdkInt, bool expected)
        => Assert.AreEqual(expected, IsrgRootX1Fallback.ShouldApply(Options(), () => sdkInt));

    [Test]
    [TestCase("https://key@sentry.io/1")]
    [TestCase("https://key@SENTRY.IO/1")]
    [TestCase("https://key@o1.ingest.us.sentry.io./1")]
    [TestCase("https://key@O1.Ingest.Sentry.Io/1")]
    public void ShouldApply_SentryIoHost_Applies(string dsn)
        => Assert.True(IsrgRootX1Fallback.ShouldApply(Options(dsn), () => 24));

    [Test]
    [TestCase("https://key@notsentry.io/1")]
    [TestCase("https://key@sentry.io.evil.com/1")]
    [TestCase("https://key@example.com/1")]
    [TestCase("https://key@sentry.io../1")]
    [TestCase("")]
    [TestCase(null)]
    public void ShouldApply_OtherHost_DoesNotApply(string? dsn)
        => Assert.False(IsrgRootX1Fallback.ShouldApply(Options(dsn), () => 24));

    [Test]
    public void ShouldApply_UnknownSdkInt_DoesNotApply()
        => Assert.False(IsrgRootX1Fallback.ShouldApply(Options(), () => null));

    [Test]
    public void ShouldApply_GameSetsHandler_DoesNotApply()
    {
        var options = Options();
        options.CreateHttpMessageHandler = () => new HttpClientHandler();

        Assert.False(IsrgRootX1Fallback.ShouldApply(options, () => 24));
    }

    [Test]
    public void Apply_Applies_SetsHandlerWithCertificateCallback()
    {
        IsrgRootX1Fallback.SdkIntReader = () => 24;
        var options = Options();

        IsrgRootX1Fallback.Apply(options);

        Assert.NotNull(options.CreateHttpMessageHandler);
        var handler = options.CreateHttpMessageHandler!();
        Assert.IsInstanceOf<HttpClientHandler>(handler);
        Assert.NotNull(((HttpClientHandler)handler).ServerCertificateCustomValidationCallback);
    }

    [Test]
    public void Apply_NewerAndroid_LeavesHandlerUnset()
    {
        IsrgRootX1Fallback.SdkIntReader = () => 26;
        var options = Options();

        IsrgRootX1Fallback.Apply(options);

        Assert.Null(options.CreateHttpMessageHandler);
    }

    [Test]
    public void Apply_GameSetsHandler_KeepsGamesHandler()
    {
        IsrgRootX1Fallback.SdkIntReader = () => 24;
        var options = Options();
        Func<HttpMessageHandler> gamesHandler = () => new HttpClientHandler();
        options.CreateHttpMessageHandler = gamesHandler;

        IsrgRootX1Fallback.Apply(options);

        Assert.AreSame(gamesHandler, options.CreateHttpMessageHandler);
    }

    [Test]
    public void Apply_SdkIntReaderReturnsNull_LeavesHandlerUnsetAndWarns()
    {
        IsrgRootX1Fallback.SdkIntReader = () => null;
        var options = Options();

        IsrgRootX1Fallback.Apply(options);

        Assert.Null(options.CreateHttpMessageHandler);
        Assert.True(_logger.Logs.Any(log =>
            log.logLevel == SentryLevel.Warning && log.message.StartsWith("Couldn't read the Android version")));
    }

    [Test]
    public void Apply_SdkIntKnown_DoesNotWarnAboutAndroidVersion()
    {
        IsrgRootX1Fallback.SdkIntReader = () => 26;

        IsrgRootX1Fallback.Apply(Options());

        Assert.False(_logger.Logs.Any(log => log.message.StartsWith("Couldn't read the Android version")));
    }

    [Test]
    public void Apply_AgainWithNewLogger_SharedVerifierLogsToNewLogger()
    {
        IsrgRootX1Fallback.SdkIntReader = () => 24;
        var firstLogger = new TestLogger();
        var secondLogger = new TestLogger();

        IsrgRootX1Fallback.Apply(new SentryUnityOptions { Dsn = SaasDsn, Debug = true, DiagnosticLogger = firstLogger });
        IsrgRootX1Fallback.Apply(new SentryUnityOptions { Dsn = SaasDsn, Debug = true, DiagnosticLogger = secondLogger });
        IsrgRootX1Fallback.SharedVerifierLogger.Log(SentryLevel.Warning, "from the verifier thread");

        Assert.True(secondLogger.Logs.Any(log => log.message == "from the verifier thread"));
        Assert.False(firstLogger.Logs.Any(log => log.message == "from the verifier thread"));
    }

    [Test]
    public void Apply_TrustManagerSetupFails_LeavesHandlerUnsetAndLogsError()
    {
        IsrgRootX1Fallback.SdkIntReader = () => 24;
        IsrgRootX1Fallback.TrustManagerVerifierFactory = (_, _) => throw new InvalidOperationException("No X509TrustManager");
        var options = Options();

        IsrgRootX1Fallback.Apply(options);

        Assert.Null(options.CreateHttpMessageHandler);
        Assert.True(_logger.Logs.Any(log =>
            log.logLevel == SentryLevel.Error && log.exception?.Message == "No X509TrustManager"));
    }

    [Test]
    public void Apply_AfterTrustManagerSetupFailed_TriesSetupAgain()
    {
        IsrgRootX1Fallback.SdkIntReader = () => 24;
        IsrgRootX1Fallback.TrustManagerVerifierFactory = (_, _) => throw new InvalidOperationException("No X509TrustManager");
        IsrgRootX1Fallback.Apply(Options());
        IsrgRootX1Fallback.TrustManagerVerifierFactory = (_, _) => new StubVerifier();
        var options = Options();

        IsrgRootX1Fallback.Apply(options);

        Assert.NotNull(options.CreateHttpMessageHandler);
    }

    [Test]
    public void Apply_SdkIntReaderThrows_LeavesHandlerUnset()
    {
        IsrgRootX1Fallback.SdkIntReader = () => throw new InvalidOperationException("No JNI");
        var options = Options();

        IsrgRootX1Fallback.Apply(options);

        Assert.Null(options.CreateHttpMessageHandler);
    }

    [Test]
    public void Apply_AgainWithSameOptionsAndOtherHost_DecidesForNewHost()
    {
        IsrgRootX1Fallback.SdkIntReader = () => 24;
        var options = Options();
        IsrgRootX1Fallback.Apply(options);

        options.Dsn = "https://key@example.com/1";
        IsrgRootX1Fallback.Apply(options);

        Assert.Null(options.CreateHttpMessageHandler);
    }

    [Test]
    [TestCase("Android OS 7.0 / API-24 (NYC/8695085)", 24)]
    [TestCase("Android OS 7.1.1 / API-25 (NOF26V/4565141)", 25)]
    [TestCase("Android OS 14 / API-34 (UE1A.230829.036.A2/11596452)", 34)]
    [TestCase("Mac OS X 14.5.0", null)]
    [TestCase("Android OS 7.0 / API- (NYC)", null)]
    [TestCase("", null)]
    [TestCase(null, null)]
    public void ParseSdkInt_ReadsApiLevel(string? operatingSystem, int? expected)
        => Assert.AreEqual(expected, IsrgRootX1Fallback.ParseSdkInt(operatingSystem));

    // The bundled root

    [Test]
    public void BundledRoot_IsIsrgRootX1()
    {
        // From https://letsencrypt.org/certificates/
        const string expectedFingerprint =
            "96:BC:EC:06:26:49:76:F3:74:60:77:9A:CF:28:C5:A7:CF:E8:A3:C0:AA:E1:1A:8F:FC:EE:05:C0:BD:DF:08:C6";

        var der = IsrgRootX1Fallback.DecodePem(IsrgRootX1Fallback.RootPem);
        var root = new X509Certificate2(der);

        Assert.AreEqual(expectedFingerprint.Replace(":", ""), IsrgRootX1Fallback.Sha256Hex(der));
        Assert.AreEqual(expectedFingerprint.Replace(":", ""), IsrgRootX1Fallback.RootSha256);
        Assert.AreEqual("CN=ISRG Root X1, O=Internet Security Research Group, C=US", root.Subject);
        Assert.AreEqual(der, IsrgRootX1Fallback.GetRootDer(_logger));
    }

    // The callback's decisions

    private sealed class StubVerifier : IChainVerifier
    {
        public Func<IReadOnlyList<byte[]>, bool> Result { get; set; } = _ => true;
        public int Calls { get; private set; }
        public IReadOnlyList<byte[]>? LastChain { get; private set; }

        public bool Verify(IReadOnlyList<byte[]> derChain)
        {
            Calls++;
            LastChain = derChain;
            return Result(derChain);
        }
    }

    private IsrgRootX1CertificateValidator Validator(StubVerifier verifier, string host = DsnHost)
        => new(verifier, host, _logger);

    private static bool Validate(IsrgRootX1CertificateValidator validator, SslPolicyErrors errors,
        string pem = SanCertificatePem)
        => validator.Validate(new HttpRequestMessage(), Certificate(pem), null, errors);

    [Test]
    public void Validate_NoErrors_AcceptsWithoutVerifying()
    {
        var verifier = new StubVerifier();

        Assert.True(Validate(Validator(verifier), SslPolicyErrors.None));
        Assert.AreEqual(0, verifier.Calls);
    }

    [Test]
    public void Validate_ChainErrors_VerifiesToRootAndHostMatches_Accepts()
    {
        var verifier = new StubVerifier();
        var certificate = Certificate(SanCertificatePem);

        Assert.True(Validator(verifier).Validate(new HttpRequestMessage(), certificate, null,
            SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.AreEqual(1, verifier.Calls);
        Assert.AreEqual(certificate.RawData, verifier.LastChain![0]);
    }

    [Test]
    public void Validate_ChainErrors_DoesNotVerifyToRoot_Rejects()
    {
        // Self-signed certificates and chains to other roots: Android's trust manager on ISRG Root X1 rejects them.
        var verifier = new StubVerifier { Result = _ => false };

        Assert.False(Validate(Validator(verifier), SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.AreEqual(1, verifier.Calls);
    }

    [Test]
    [TestCase(SslPolicyErrors.RemoteCertificateNameMismatch)]
    [TestCase(SslPolicyErrors.RemoteCertificateNotAvailable)]
    [TestCase(SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch)]
    public void Validate_OtherErrors_RejectsWithoutVerifying(SslPolicyErrors errors)
    {
        var verifier = new StubVerifier();

        Assert.False(Validate(Validator(verifier), errors));
        Assert.AreEqual(0, verifier.Calls);
    }

    [Test]
    public void Validate_ChainErrors_HostMismatch_RejectsWithoutVerifying()
    {
        var verifier = new StubVerifier();

        Assert.False(Validate(Validator(verifier, "o1.ingest.example.com"), SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.AreEqual(0, verifier.Calls);
    }

    [Test]
    public void Validate_ChainErrors_NoCertificate_Rejects()
    {
        var verifier = new StubVerifier();

        Assert.False(Validator(verifier).Validate(new HttpRequestMessage(), null, null,
            SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.AreEqual(0, verifier.Calls);
    }

    [Test]
    public void Validate_VerifierThrows_Rejects()
    {
        var verifier = new StubVerifier { Result = _ => throw new InvalidOperationException("JNI failed") };

        Assert.False(Validate(Validator(verifier), SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.True(_logger.Logs.Any(log => log.logLevel == SentryLevel.Error));
    }

    // Host match

    [Test]
    public void GetDnsNames_ReadsOnlyDnsNames()
        => CollectionAssert.AreEqual(new[] { "*.ingest.sentry.io", "sentry.io" },
            CertificateHostMatcher.GetDnsNames(Certificate(SanCertificatePem)));

    [Test]
    [TestCase("sentry.io", true)] // exact
    [TestCase("o1.ingest.sentry.io", true)] // wildcard, one label
    [TestCase("O1.INGEST.Sentry.IO.", true)] // case and trailing dot
    [TestCase("a.o1.ingest.sentry.io", false)] // wildcard doesn't span two labels
    [TestCase("ingest.sentry.io", false)] // wildcard doesn't match the apex
    [TestCase("o1.sentry.io", false)]
    [TestCase("example.com", false)]
    [TestCase("127.0.0.1", false)] // IP SANs are not DNS names
    public void Matches_SubjectAltNames(string host, bool expected)
        => Assert.AreEqual(expected, CertificateHostMatcher.Matches(Certificate(SanCertificatePem), host));

    [Test]
    public void Matches_NoSubjectAltName_DoesNotFallBackToCommonName()
        => Assert.False(CertificateHostMatcher.Matches(Certificate(NoSanCertificatePem), DsnHost));

    [Test]
    [TestCase("f*.example.com", "foo.example.com")]
    [TestCase("*.*.example.com", "a.b.example.com")]
    [TestCase("a.*.example.com", "a.b.example.com")]
    [TestCase("*", "example")]
    public void NameMatches_WildcardOnlyAsWholeLeftmostLabel(string pattern, string host)
        => Assert.False(CertificateHostMatcher.NameMatches(pattern, host));

    // The JNI thread

    private sealed class ThreadRecordingJNI : IAndroidJNI
    {
        public readonly ConcurrentBag<int> AttachThreads = new();
        public readonly ConcurrentBag<int> DetachThreads = new();

        public void AttachCurrentThread() => AttachThreads.Add(Thread.CurrentThread.ManagedThreadId);

        public void DetachCurrentThread() => DetachThreads.Add(Thread.CurrentThread.ManagedThreadId);
    }

    [Test]
    public void JniThread_RunsVerifierOnOneAttachedWorkerThread()
    {
        var jni = new ThreadRecordingJNI();
        var verifierThreads = new ConcurrentBag<int>();
        var setupThread = 0;
        var inner = new StubVerifier
        {
            Result = _ =>
            {
                verifierThreads.Add(Thread.CurrentThread.ManagedThreadId);
                return true;
            }
        };
        var sut = new JniThreadChainVerifier(() =>
        {
            setupThread = Thread.CurrentThread.ManagedThreadId;
            return inner;
        }, jni, TimeSpan.FromSeconds(10), _logger);
        var caller = Thread.CurrentThread.ManagedThreadId;

        try
        {
            Assert.True(sut.Verify(new[] { new byte[] { 1 } }));
            Assert.True(sut.Verify(new[] { new byte[] { 2 } }));
        }
        finally
        {
            sut.Stop();
        }

        Assert.AreEqual(2, verifierThreads.Count);
        Assert.AreEqual(1, verifierThreads.Distinct().Count());
        Assert.AreNotEqual(caller, verifierThreads.First());
        Assert.AreEqual(verifierThreads.First(), setupThread);
        CollectionAssert.AreEqual(new[] { verifierThreads.First() }, jni.AttachThreads.ToArray());
        CollectionAssert.DoesNotContain(jni.DetachThreads, caller);
    }

    private sealed class FailingAttachJNI : IAndroidJNI
    {
        public bool DetachCalled { get; private set; }

        public void AttachCurrentThread() => throw new InvalidOperationException("No JVM");

        public void DetachCurrentThread() => DetachCalled = true;
    }

    [Test]
    public void AndroidJNIAdapter_AttachResult_NonZeroThrows()
    {
        Assert.DoesNotThrow(() => AndroidJNIAdapter.ThrowIfAttachFailed(0));
        Assert.Throws<InvalidOperationException>(() => AndroidJNIAdapter.ThrowIfAttachFailed(-1));
        Assert.Throws<InvalidOperationException>(() => AndroidJNIAdapter.ThrowIfAttachFailed(-4));
    }

    [Test]
    public void JniThread_AttachFails_ThrowsWithoutSettingUpVerifier()
    {
        var setups = 0;
        var jni = new FailingAttachJNI();

        var e = Assert.Throws<InvalidOperationException>(() => new JniThreadChainVerifier(() =>
        {
            Interlocked.Increment(ref setups);
            return new StubVerifier();
        }, jni, TimeSpan.FromSeconds(10), _logger));

        Assert.AreEqual("No JVM", e.Message);
        Assert.AreEqual(0, setups);
        Assert.False(jni.DetachCalled);
    }

    [Test]
    public void JniThread_SetupFails_ThrowsAndDetaches()
    {
        var jni = new ThreadRecordingJNI();

        var e = Assert.Throws<InvalidOperationException>(() => new JniThreadChainVerifier(
            () => throw new InvalidOperationException("No X509TrustManager"), jni, TimeSpan.FromSeconds(10), _logger));

        Assert.AreEqual("No X509TrustManager", e.Message);
        CollectionAssert.AreEquivalent(jni.AttachThreads, jni.DetachThreads);
    }

    [Test]
    public void JniThread_SetupBlocks_ThrowsAfterTimeout()
    {
        var release = new ManualResetEventSlim(false);
        try
        {
            Assert.Throws<TimeoutException>(() => new JniThreadChainVerifier(() =>
            {
                release.Wait();
                return new StubVerifier();
            }, new ThreadRecordingJNI(), TimeSpan.FromMilliseconds(50), _logger));
        }
        finally
        {
            release.Set();
        }
    }

    [Test]
    public void JniThread_InnerVerifierFails_ReturnsFalse()
    {
        var inner = new StubVerifier { Result = _ => throw new InvalidOperationException("JNI failed") };
        var sut = new JniThreadChainVerifier(() => inner, new ThreadRecordingJNI(), TimeSpan.FromSeconds(10), _logger);

        try
        {
            Assert.False(sut.Verify(new[] { new byte[] { 1 } }));
        }
        finally
        {
            sut.Stop();
        }
    }

    [Test]
    public void JniThread_InnerVerifierBlocks_ReturnsFalseAfterTimeout()
    {
        var release = new ManualResetEventSlim(false);
        var inner = new StubVerifier
        {
            Result = _ =>
            {
                release.Wait();
                return true;
            }
        };
        var sut = new JniThreadChainVerifier(() => inner, new ThreadRecordingJNI(), TimeSpan.FromMilliseconds(50), _logger);

        try
        {
            Assert.False(sut.Verify(new[] { new byte[] { 1 } }));
        }
        finally
        {
            release.Set();
            sut.Stop();
        }
    }

    [Test]
    public void JniThread_TimedOutChainStillQueued_IsSkipped()
    {
        var release = new ManualResetEventSlim(false);
        var verified = new ConcurrentQueue<byte>();
        var inner = new StubVerifier
        {
            Result = chain =>
            {
                verified.Enqueue(chain[0][0]);
                release.Wait();
                return true;
            }
        };
        var sut = new JniThreadChainVerifier(() => inner, new ThreadRecordingJNI(), TimeSpan.FromMilliseconds(200), _logger);

        try
        {
            Assert.False(sut.Verify(new[] { new byte[] { 1 } })); // blocks the thread
            Assert.False(sut.Verify(new[] { new byte[] { 2 } })); // times out while still queued
            release.Set();
            Assert.True(sut.Verify(new[] { new byte[] { 3 } }));
        }
        finally
        {
            release.Set();
            sut.Stop();
        }

        CollectionAssert.AreEqual(new byte[] { 1, 3 }, verified.ToArray());
    }
}
