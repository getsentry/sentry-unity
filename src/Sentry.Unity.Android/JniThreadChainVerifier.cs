using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Sentry.Extensibility;

namespace Sentry.Unity.Android;

/// <summary>
/// Runs an <see cref="IChainVerifier"/> that needs JNI on one SDK-owned background thread, attached to the JVM once
/// and kept attached for the life of the process. That thread also builds the verifier, so the SDK can set it up from
/// any thread. The TLS callback's thread hands the chain over and waits, so it never gets attached or detached itself.
/// </summary>
internal sealed class JniThreadChainVerifier : IChainVerifier
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly IAndroidJNI _androidJNI;
    private readonly TimeSpan _timeout;
    private readonly IDiagnosticLogger? _logger;
    private readonly BlockingCollection<WorkItem> _queue = new();

    /// <summary>
    /// Starts the thread, which attaches itself and builds the verifier with <paramref name="createInner"/>. Throws
    /// when attaching or building fails or takes longer than <paramref name="timeout"/>; the thread has ended then.
    /// </summary>
    public JniThreadChainVerifier(Func<IChainVerifier> createInner, IAndroidJNI androidJNI, TimeSpan timeout,
        IDiagnosticLogger? logger)
    {
        _androidJNI = androidJNI;
        _timeout = timeout;
        _logger = logger;

        var started = new TaskCompletionSource<IChainVerifier>();
        new Thread(() => Run(createInner, started)) { IsBackground = true, Name = "SentryCertificateVerifierThread" }
            .Start();
        if (Task.WaitAny(new Task[] { started.Task }, timeout) < 0)
        {
            Stop();
            throw new TimeoutException("Timed out setting up Android's trust manager.");
        }

        // Rethrows what failed on the thread.
        started.Task.GetAwaiter().GetResult();
    }

    public bool Verify(IReadOnlyList<byte[]> derChain)
    {
        var item = new WorkItem(derChain);
        _queue.Add(item);
        if (!item.Result.Task.Wait(_timeout))
        {
            item.Result.TrySetResult(false);
            _logger?.LogWarning("Timed out verifying the certificate chain with Android's trust manager.");
            return false;
        }

        return item.Result.Task.Result;
    }

    // Lets the thread finish, for tests and failed setups.
    internal void Stop() => _queue.CompleteAdding();

    // After setup, the thread lives as long as the process. It only detaches when it ends, after a failed setup or
    // in tests: a thread that ends while attached aborts the process.
    private void Run(Func<IChainVerifier> createInner, TaskCompletionSource<IChainVerifier> started)
    {
        try
        {
            _androidJNI.AttachCurrentThread();
        }
        catch (Exception e)
        {
            // JNI from a thread the JVM doesn't know aborts the process.
            started.TrySetException(e);
            return;
        }

        IChainVerifier inner;
        try
        {
            inner = createInner();
        }
        catch (Exception e)
        {
            _androidJNI.DetachCurrentThread();
            started.TrySetException(e);
            return;
        }

        if (started.TrySetResult(inner))
        {
            foreach (var item in _queue.GetConsumingEnumerable())
            {
                // Timed out before the thread got to it.
                if (item.Result.Task.IsCompleted)
                {
                    continue;
                }

                try
                {
                    item.Result.TrySetResult(inner.Verify(item.Chain));
                }
                catch (Exception e)
                {
                    _logger?.LogError(e, "Verifying the certificate chain with Android's trust manager failed.");
                    item.Result.TrySetResult(false);
                }
            }
        }

        _androidJNI.DetachCurrentThread();
    }

    private sealed class WorkItem
    {
        public WorkItem(IReadOnlyList<byte[]> chain) => Chain = chain;

        public IReadOnlyList<byte[]> Chain { get; }
        public TaskCompletionSource<bool> Result { get; } = new();
    }
}
