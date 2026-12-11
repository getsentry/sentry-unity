using System;
using UnityEngine;

namespace Sentry.Unity;

internal interface ISentryUnityInfo
{
    public bool IL2CPP { get; }
    public Il2CppMethods? Il2CppMethods { get; }
    public bool TryGetFrameThreadTimings(out double gameThreadTime, out double renderThreadTime);
}

internal class Il2CppMethods
{
    public Il2CppMethods(
        Il2CppGcHandleGetTarget il2CppGcHandleGetTarget,
        Il2CppNativeStackTrace il2CppNativeStackTrace,
        Il2CppFree il2CppFree)
    {
        Il2CppGcHandleGetTarget = il2CppGcHandleGetTarget;
        Il2CppNativeStackTrace = il2CppNativeStackTrace;
        Il2CppFree = il2CppFree;
    }

    public Il2CppGcHandleGetTarget Il2CppGcHandleGetTarget { get; }
    public Il2CppNativeStackTrace Il2CppNativeStackTrace { get; }
    public Il2CppFree Il2CppFree { get; }
}

internal delegate IntPtr Il2CppGcHandleGetTarget(IntPtr gchandle);
internal delegate void Il2CppNativeStackTrace(
    IntPtr exc,
    out IntPtr addresses,
    out int numFrames,
    out string? imageUUID,
    out string? imageName);
internal delegate void Il2CppFree(IntPtr ptr);
