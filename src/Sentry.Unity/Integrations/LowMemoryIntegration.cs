using System;
using System.Collections.Generic;
using Sentry.Integrations;

namespace Sentry.Unity.Integrations;

internal class LowMemoryIntegration : ISdkIntegration, IDisposable
{
    private static readonly Dictionary<string, string> lowMemoryData = new() { { "action", "LOW_MEMORY" } };

    private IHub _hub = null!;
    private IApplication _application;
    private Action? _onLowMemory;

    public LowMemoryIntegration(IApplication? application = null)
    {
        _application = application ?? ApplicationAdapter.Instance;
    }

    public void Register(IHub hub, SentryOptions options)
    {
        _hub = hub;

        _onLowMemory = () =>
        {
            if (!_hub.IsEnabled)
            {
                return;
            }

            hub.AddBreadcrumb(new Breadcrumb(
                message: "Low memory",
                type: "system",
                data: lowMemoryData,
                category: "device.event",
                level: BreadcrumbLevel.Warning));
        };
        _application.LowMemory += _onLowMemory;
    }

    public void Dispose()
    {
        if (_onLowMemory is not null)
        {
            _application.LowMemory -= _onLowMemory;
            _onLowMemory = null;
        }
    }
}
