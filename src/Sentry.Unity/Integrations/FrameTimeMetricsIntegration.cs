using System;
using Sentry.Extensibility;
using Sentry.Integrations;
using Sentry.Unity.Metrics;

namespace Sentry.Unity.Integrations;

internal class FrameTimeMetricsIntegration : ISdkIntegration, IDisposable
{
    private readonly SentryMonoBehaviour _monoBehaviour;

    public FrameTimeMetricsIntegration(SentryMonoBehaviour monoBehaviour)
    {
        _monoBehaviour = monoBehaviour;
    }

    private bool _started;

    public void Register(IHub hub, SentryOptions sentryOptions)
    {
        var options = sentryOptions as SentryUnityOptions
            ?? throw new ArgumentException("Options is not of type 'SentryUnityOptions'.");

        if (!options.AutoFrameMetrics)
        {
            return;
        }

        var monitor = new FrameTimeMonitor(options);
        var interval = options.FrameMetricsInterval < TimeSpan.FromSeconds(1)
            ? TimeSpan.FromSeconds(1)
            : options.FrameMetricsInterval;
        _monoBehaviour.StartMetricsMonitor(monitor, interval);
        _started = true;

        options.DiagnosticLogger?.LogInfo("Frame-time metrics enabled (sampling every {0}s).", interval.TotalSeconds);
    }

    public void Dispose()
    {
        if (_started)
        {
            _monoBehaviour.StopMetricsMonitor(typeof(FrameTimeMonitor));
            _started = false;
        }
    }
}
