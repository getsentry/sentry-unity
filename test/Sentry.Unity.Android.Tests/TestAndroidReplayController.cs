using System.Collections.Generic;

namespace Sentry.Unity.Android.Tests;

internal class TestAndroidReplayController : IAndroidReplayController
{
    public string? ReplayId { get; set; }
    public string? CapturedReplayId { get; set; }
    public int CaptureReplayCalls { get; private set; }
    public List<string> LifecycleCalls { get; } = new();

    public string? GetReplayId() => ReplayId;

    public string? CaptureReplay()
    {
        CaptureReplayCalls++;
        return CapturedReplayId;
    }

    public void PauseReplay() => LifecycleCalls.Add("pause");

    public void ResumeReplay(bool startNewSession) => LifecycleCalls.Add($"resume:{startNewSession}");
}
