using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Sentry.Extensibility;

namespace Sentry.Unity.Android;

/// <summary>
/// Runs an <see cref="IChainVerifier"/> that needs JNI on one SDK-owned background thread, attached to the JVM once
/// and kept attached for the life of the process. The TLS callback's thread hands the chain over and waits, so it
/// never gets attached or detached itself.
/// </summary>
internal sealed class JniThreadChainVerifier : IChainVerifier
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly IChainVerifier _inner;
    private readonly IAndroidJNI _androidJNI;
    private readonly TimeSpan _timeout;
    private readonly IDiagnosticLogger? _logger;
    private readonly BlockingCollection<WorkItem> _queue = new();
    private readonly object _startLock = new();
    private Thread? _thread;
    private volatile bool _attachFailed;

    public JniThreadChainVerifier(IChainVerifier inner, IAndroidJNI androidJNI, TimeSpan timeout, IDiagnosticLogger? logger)
    {
        _inner = inner;
        _androidJNI = androidJNI;
        _timeout = timeout;
        _logger = logger;
    }

    public bool Verify(IReadOnlyList<byte[]> derChain)
    {
        EnsureStarted();
        if (_attachFailed)
        {
            return false;
        }

        var item = new WorkItem(derChain);
        _queue.Add(item);
        if (!item.Done.Wait(_timeout))
        {
            _logger?.LogWarning("Timed out verifying the certificate chain with Android's trust manager.");
            return false;
        }

        return item.Result;
    }

    private void EnsureStarted()
    {
        lock (_startLock)
        {
            if (_thread is not null)
            {
                return;
            }

            _thread = new Thread(Run) { IsBackground = true, Name = "SentryCertificateVerifierThread" };
            _thread.Start();
        }
    }

    // Lets the thread finish, for tests only.
    internal void Stop() => _queue.CompleteAdding();

    // The thread lives as long as the process, so it never needs detaching.
    private void Run()
    {
        try
        {
            _androidJNI.AttachCurrentThread();
        }
        catch (Exception e)
        {
            // JNI from a thread the JVM doesn't know aborts the process: from now on, every chain is rejected.
            _logger?.LogError(e, "Failed to attach the certificate verifier thread to the JVM.");
            _attachFailed = true;
        }

        foreach (var item in _queue.GetConsumingEnumerable())
        {
            try
            {
                item.Result = !_attachFailed && _inner.Verify(item.Chain);
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "Verifying the certificate chain with Android's trust manager failed.");
                item.Result = false;
            }
            finally
            {
                item.Done.Set();
            }
        }
    }

    private sealed class WorkItem
    {
        public WorkItem(IReadOnlyList<byte[]> chain) => Chain = chain;

        public IReadOnlyList<byte[]> Chain { get; }
        public ManualResetEventSlim Done { get; } = new(false);
        public bool Result { get; set; }
    }
}
