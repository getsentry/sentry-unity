using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using NUnit.Framework;
using Sentry.Protocol;
using Sentry.Unity.Tests.Stubs;

namespace Sentry.Unity.Tests;

public class DataCollectionTests
{
    [TearDown]
    public void TearDown()
    {
        if (SentrySdk.IsEnabled)
        {
            SentrySdk.Close();
        }
    }

    [Test]
    [TestCase(false, "https://[Filtered]:[Filtered]@example.com/path")]
    [TestCase(true, "https://user:pass@example.com/path")]
    public void UrlCredentials_InBreadcrumbs_RedactedUnlessUserInfo(bool collectUserInfo, string expectedMessage)
    {
        var options = new SentryUnityOptions(application: new TestApplication());
        options.ConfigureDataCollection(dataCollection => dataCollection.UserInfo = collectUserInfo);
        var sut = new UnityEventProcessor(options, new TestUnityInfo());
        var @event = new SentryEvent();
        @event.AddBreadcrumb(new Breadcrumb("https://user:pass@example.com/path", "http"));

        sut.Process(@event);

        Assert.AreEqual(expectedMessage, @event.Breadcrumbs.Single().Message);
    }

    [Test]
    public void StructuredLog_ServerNameSet_LogIncludesServerAddress()
    {
        var log = CaptureLog(options => options.ServerName = "my-server");

        Assert.IsTrue(log.TryGetAttribute("server.address", out var serverAddress));
        Assert.AreEqual("my-server", serverAddress);
    }

    [Test]
    public void StructuredLog_ServerNameNotSetWithUserInfo_LogDoesNotIncludeServerAddress()
    {
        var log = CaptureLog(options =>
            options.ConfigureDataCollection(dataCollection => dataCollection.UserInfo = true));

        Assert.IsFalse(log.TryGetAttribute("server.address", out _));
    }

    private static SentryLog CaptureLog(Action<SentryUnityOptions> configure)
    {
        SentryLog? captured = null;
        var options = new SentryUnityOptions(application: new TestApplication())
        {
            Dsn = SentryTests.TestDsn,
            CreateHttpMessageHandler = () => new TestHttpClientHandler(),
            AutoSessionTracking = false,
            CacheDirectoryPath = null,
        };
        options.SetBeforeSendLog(log =>
        {
            captured = log;
            return null;
        });
        configure(options);
        SentrySdk.Init(options);

        SentrySdk.Logger.LogInfo("a log");

        Assert.IsNotNull(captured);
        return captured!;
    }
}

public class FailedRequestDataCollectionTests
{
    [Test]
    public void FailedRequest_UnityDefaults_KeepsFilteredQueryStringOnly()
    {
        var @event = CaptureFailedRequest(new SentryUnityOptions(application: new TestApplication()));

        var request = @event.Request;
        StringAssert.Contains("page=2", request.QueryString);
        StringAssert.DoesNotContain("abc", request.QueryString);
        Assert.IsNull(request.Cookies);
        CollectionAssert.IsEmpty(request.Headers);
        var response = (Response)@event.Contexts[Response.Type];
        Assert.IsNull(response.Cookies);
        CollectionAssert.IsEmpty(response.Headers);
    }

    [Test]
    public void FailedRequest_CookiesAndHeadersConfigured_IncludesThem()
    {
        var options = new SentryUnityOptions(application: new TestApplication());
        options.ConfigureDataCollection(dataCollection =>
        {
            dataCollection.Cookies = KeyValueCollectionBehavior.DenyList();
            dataCollection.HttpHeaders.Request = KeyValueCollectionBehavior.DenyList();
            dataCollection.HttpHeaders.Response = KeyValueCollectionBehavior.DenyList();
        });

        var @event = CaptureFailedRequest(options);

        var request = @event.Request;
        StringAssert.Contains("theme=dark", request.Cookies);
        Assert.AreEqual("1.2", request.Headers["X-Game-Version"]);
        var response = (Response)@event.Contexts[Response.Type];
        StringAssert.Contains("theme=light", response.Cookies);
        Assert.AreEqual("eu", response.Headers["X-Region"]);
    }

    private static SentryEvent CaptureFailedRequest(SentryUnityOptions options)
    {
        options.Dsn = SentryTests.TestDsn;
        options.CaptureFailedRequests = true;
        var hub = new TestHub();
        var sut = new SentryHttpFailedRequestHandler(hub, options);

        var request = new HttpRequestMessage(HttpMethod.Get, "https://api.example.com/items?page=2&token=abc");
        request.Headers.Add("Cookie", "theme=dark");
        request.Headers.Add("X-Game-Version", "1.2");
        var response = new HttpResponseMessage(HttpStatusCode.InternalServerError) { RequestMessage = request };
        response.Headers.Add("Set-Cookie", "theme=light");
        response.Headers.Add("X-Region", "eu");

        sut.HandleResponse(response);

        return hub.CapturedEvents.Single();
    }
}
