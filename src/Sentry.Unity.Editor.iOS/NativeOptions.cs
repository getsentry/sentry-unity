using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Sentry.Unity.Editor.iOS;

internal static class NativeOptions
{
    public static void CreateFile(string path, SentryUnityOptions options) => File.WriteAllText(path, Generate(options));

    internal static string Generate(SentryUnityOptions options)
    {
        var failedRequestStatusCodesArray = GetFailedRequestStatusCodesArray(options.FailedRequestStatusCodes);
        var nativeOptions = $@"#import <Foundation/Foundation.h>
#import <SentryObjC/SentryObjC.h>

// IMPORTANT: Changes to this file will be lost!
// This file is generated during the Xcode project creation.

// To learn more please take a look at our docs at: https://docs.sentry.io/platforms/unity/native-support/

static SentryObjCOptions* getSentryOptions()
{{
    [SentryObjCSDK internal].sdk.name = @""sentry.cocoa.unity"";

    NSDictionary* optionsDictionary = @{{
        @""dsn"" : @""{options.Dsn}"",
        @""debug"" : @{ToObjCString(options.Debug)},
        @""diagnosticLevel"" : @""{ToNativeDiagnosticLevel(options.DiagnosticLevel)}"",
        @""maxBreadcrumbs"": @{options.MaxBreadcrumbs},
        @""maxCacheItems"": @{options.MaxCacheItems},
        @""enableAutoSessionTracking"": @NO,
        @""enableAppHangTracking"": @{ToObjCString(options.EnableAppHangTracking)},
        @""appHangTimeoutInterval"": @{options.AppHangTimeout.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)},
        @""enableCaptureFailedRequests"": @{ToObjCString(options.CaptureFailedRequests)},
        @""failedRequestStatusCodes"" : @[{failedRequestStatusCodesArray}],
        {GetSampleRateEntry(options.SampleRate)}
        @""sendDefaultPii"" : @{ToObjCString(options.CollectsUserInfo)},
        @""attachScreenshot"" : @{ToObjCString(options.AttachNativeCrashScreenshot)},
        // Screenshots for C# events come from the Unity SDK. sentry-cocoa attaches one only to native crashes,
        // as its crash-time screenshot doesn't call this block.
        @""beforeCaptureScreenshot"" : ^BOOL(id event) {{ return NO; }},
        @""release"" : @""{options.Release}"",
        @""environment"" : @""{options.Environment}"",
        @""enableNetworkBreadcrumbs"" : @NO,
        @""enableWatchdogTerminationTracking"" : @{ToObjCString(options.IosWatchdogTerminationIntegrationEnabled)},
    }};

    NSError *error = nil;
    SentryObjCOptions *sentryOptions = [[SentryObjCSDK internal] optionsFromDictionary:optionsDictionary error:&error];
    if (error != nil)
    {{
        NSLog(@""%@"",[error localizedDescription]);
        return nil;
    }}

    {(options.FilterBadGatewayExceptions ? @"sentryOptions.beforeSend = ^SentryObjCEvent * _Nullable(SentryObjCEvent * _Nonnull event) {
        if ([event.request.url containsString:@""operate-sdk-telemetry.unity3d.com""]) return nil;
        return event;
    };" : "")}

    return sentryOptions;
}}";

        return nativeOptions;
    }

    // SampleRate is null at a rate of 1.0. Leaving the key out keeps sentry-cocoa's default, which is also 1.0.
    private static string GetSampleRateEntry(float? sampleRate) => sampleRate.HasValue
        ? $"@\"sampleRate\" : @{sampleRate.Value.ToString(CultureInfo.InvariantCulture)},"
        : string.Empty;

    private static string ToObjCString(bool b) => b ? "YES" : "NO";

    private static string ToNativeDiagnosticLevel(SentryLevel sentryLevel)
    {
        return sentryLevel switch
        {
            SentryLevel.Debug => "debug",
            SentryLevel.Info => "info",
            SentryLevel.Warning => "warning",
            SentryLevel.Error => "error",
            SentryLevel.Fatal => "fatal",
            _ => "none"
        };
    }

    private static string GetFailedRequestStatusCodesArray(IList<HttpStatusCodeRange> httpStatusCodeRanges)
    {
        var codeRanges = string.Empty;
        for (var i = 0; i < httpStatusCodeRanges.Count; i++)
        {
            codeRanges += $"[[SentryObjCHttpStatusCodeRange alloc] initWithMin:{httpStatusCodeRanges[i].Start} max:{httpStatusCodeRanges[i].End}]";
            if (i < httpStatusCodeRanges.Count - 1)
            {
                codeRanges += ", ";
            }
        }

        return codeRanges;
    }
}
