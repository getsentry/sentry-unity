using System;
using UnityEngine;

namespace Sentry.Unity.Android;

public interface IAndroidJNI
{
    public void AttachCurrentThread();
    public void DetachCurrentThread();
}

public class AndroidJNIAdapter : IAndroidJNI
{
    public static readonly AndroidJNIAdapter Instance = new();

    /// <summary>
    /// Attaches the current thread to the JVM; throws when that fails, since JNI from an unattached thread aborts the process.
    /// </summary>
    public void AttachCurrentThread() => ThrowIfAttachFailed(AndroidJNI.AttachCurrentThread());

    public void DetachCurrentThread() => AndroidJNI.DetachCurrentThread();

    // AndroidJNI.AttachCurrentThread returns a JNI error code instead of throwing: 0 is JNI_OK.
    internal static void ThrowIfAttachFailed(int result)
    {
        if (result != 0)
        {
            throw new InvalidOperationException($"Attaching the thread to the JVM failed with JNI error {result}.");
        }
    }
}
