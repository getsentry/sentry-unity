using System;
using System.Collections;
using Sentry.Extensibility;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Scripting;

namespace Sentry.Unity.Android;

/// <summary>
/// Session replay's recorder: the Android SDK's replay drives it through its <c>Recorder</c> interface, and Unity
/// hands it each frame as RGBA pixels.
/// </summary>
/// <remarks>
/// The Android SDK calls the recorder on Android's UI thread, and gives it the frame size it works out from the app's
/// window. Those calls only update the state below; Unity's main thread reads it and captures the frames, and the
/// SDK's scope sync thread copies them out of Unity's memory and hands them over. No thread waits on another, but for
/// the copy: closing the SDK blocks Unity's main thread while the UI thread stops and closes the recorder.
/// </remarks>
internal sealed class UnityReplayRecorder
{
    private const string ReplayIntegrationClass = "io.sentry.android.replay.ReplayIntegration";

    private sealed class FrameConfig
    {
        public FrameConfig(int width, int height, int frameRate)
        {
            Width = width;
            Height = height;
            FrameRate = Math.Max(1, frameRate);
        }

        public int Width { get; }
        public int Height { get; }
        public int FrameRate { get; }
    }

    private readonly SentryJava _sentryJava;
    private readonly IDiagnosticLogger? _logger;
    private readonly Action _handOverFrame;
    private readonly RecorderProxy _recorder;
    private readonly RecorderFactory _factory;

    // Written on Android's UI thread.
    private volatile bool _recording;
    private volatile bool _resumed;
    private volatile bool _closed;
    private volatile FrameConfig? _config;

    // Set on Unity's main thread before the recorder starts.
    private volatile bool _installed;
    // The replay's frame receiver, which it hands the recorder factory when it registers.
    private volatile AndroidJavaObject? _frames;

    // The frame the scope sync thread hands over next. The GPU readback writes it into `_pixels`, which Unity's main
    // thread allocates and frees under `_pixelsLock`. No capture starts while a frame is queued, so at most one frame
    // waits and the readback never writes the pixels the scope sync thread is copying.
    private volatile bool _frameQueued;
    private readonly object _pixelsLock = new();
    private NativeArray<sbyte> _pixels;
    private int _pixelsWidth;
    private int _pixelsHeight;

    // The scope sync thread only: the frame's copy, and the receiver's `onFrame` looked up once.
    private sbyte[] _framePixels = Array.Empty<sbyte>();
    private AndroidJavaObject? _onFrameReceiver;
    private IntPtr _onFrame;
    private readonly jvalue[] _onFrameArgs = new jvalue[3];

    // Unity's main thread only.
    private RenderTexture? _screen;
    private RenderTexture? _frame;
    private bool _readbackPending;
    private float _nextCaptureTime;

    private UnityReplayRecorder(SentryJava sentryJava, IDiagnosticLogger? logger)
    {
        _sentryJava = sentryJava;
        _logger = logger;
        _handOverFrame = HandOverFrame;
        _recorder = new RecorderProxy(this);
        _factory = new RecorderFactory(this);
    }

    /// <summary>
    /// Sets up session replay with this recorder, in the options callback of the Android SDK's initialization,
    /// before the integrations register. Returns the recorder to start once the Android SDK is initialized, or null
    /// when replay stays off.
    /// </summary>
    /// <remarks>
    /// A failure can't skip the options Unity relies on. Unity captures the replay's frames: when it can't, the
    /// sample rates stay unset, so the Android SDK never starts a replay.
    /// </remarks>
    public static UnityReplayRecorder? Configure(AndroidJavaObject androidOptions, SessionReplayOptions replay,
        SentryJava sentryJava, IDiagnosticLogger? logger)
    {
        if (!replay.IsEnabled)
        {
            return null;
        }

        if (!SystemInfo.supportsAsyncGPUReadback)
        {
            logger?.LogError(
                "Session replay needs async GPU readback, which this device's graphics API doesn't support. " +
                "Session replay is off.");
            return null;
        }

        try
        {
            using var _ = new AndroidJavaClass(ReplayIntegrationClass);
        }
        catch (AndroidJavaException)
        {
            logger?.LogError(
                "Session replay is enabled but the Android replay library is missing from the build. " +
                "Set a Session Replay sample rate in the Advanced tab's Experimental section, " +
                "or in the options configuration used at build time, and rebuild.");
            return null;
        }

        UnityReplayRecorder recorder;
        try
        {
            recorder = new UnityReplayRecorder(sentryJava, logger);
            recorder.Install(androidOptions);
        }
        catch (Exception e)
        {
            logger?.LogError(e, "Failed to set up session replay capture by Unity. Session replay is off.");
            return null;
        }

        try
        {
            using var replayOptions = androidOptions.Call<AndroidJavaObject>("getSessionReplay");
            using var qualityClass = new AndroidJavaClass("io.sentry.SentryReplayOptions$SentryReplayQuality");
            using var quality = qualityClass.GetStatic<AndroidJavaObject>(GetReplayQualityString(replay.Quality));
            replayOptions.Call("setQuality", quality);
            using var sessionSampleRate = new AndroidJavaObject("java.lang.Double", replay.SessionSampleRate);
            replayOptions.Call("setSessionSampleRate", sessionSampleRate);
            using var onErrorSampleRate = new AndroidJavaObject("java.lang.Double", replay.OnErrorSampleRate);
            replayOptions.Call("setOnErrorSampleRate", onErrorSampleRate);

            logger?.LogDebug(
                "Session replay configured: session sample rate {0}, on-error sample rate {1}, quality {2}.",
                replay.SessionSampleRate, replay.OnErrorSampleRate, replay.Quality);
        }
        catch (Exception e)
        {
            logger?.LogError(e, "Failed to configure session replay.");
        }

        return recorder;
    }

    internal static string GetReplayQualityString(SessionReplayQuality quality) => quality switch
    {
        SessionReplayQuality.Low => "LOW",
        SessionReplayQuality.High => "HIGH",
        _ => "MEDIUM"
    };

    // Hands the Android SDK's replay this recorder, through its recorder factory.
    private void Install(AndroidJavaObject androidOptions)
    {
        using var replayIntegration = androidOptions.Call<AndroidJavaObject>("getReplayController");
        using var replayClass = new AndroidJavaClass(ReplayIntegrationClass);
        if (replayIntegration is null ||
            !AndroidJNI.IsInstanceOf(replayIntegration.GetRawObject(), replayClass.GetRawClass()))
        {
            throw new InvalidOperationException("The Android SDK's replay controller isn't its replay integration.");
        }

        replayIntegration.Call("setRecorderFactory", _factory);
        _installed = true;
        _logger?.LogDebug("Session replay records the frames Unity captures.");
    }

    /// <summary>
    /// Starts capturing on Unity's main thread, once the Android SDK is initialized.
    /// </summary>
    public void Start()
    {
        if (!_installed)
        {
            return;
        }

        try
        {
            SentryMonoBehaviour.Instance.StartCoroutine(Run());
        }
        catch (Exception e)
        {
            _logger?.LogError(e, "Failed to start session replay capture by Unity.");
        }
    }

    // The recorder's calls, on Android's UI thread.

    // A started recorder captures until it's paused: the replay only resumes a paused one. It captures nothing until
    // the replay gives it a frame config, once the window has a size, and again whenever that size changes.
    private void OnStart()
    {
        _config = null;
        _resumed = true;
        _recording = true;
    }

    private void OnConfigurationChanged(AndroidJavaObject config)
    {
        var frameConfig = new FrameConfig(
            config.Call<int>("getRecordingWidth"),
            config.Call<int>("getRecordingHeight"),
            config.Call<int>("getFrameRate"));
        _config = frameConfig;
        _logger?.LogDebug("Session replay records {0}x{1} at {2} fps.",
            frameConfig.Width, frameConfig.Height, frameConfig.FrameRate);
    }

    private void OnResume() => _resumed = true;

    private void OnPause() => _resumed = false;

    private void OnReset() => _config = null;

    private void OnStop()
    {
        _recording = false;
        _resumed = false;
        _config = null;
    }

    private void OnClose()
    {
        OnStop();
        _closed = true;
    }

    // Unity's main thread.

    private IEnumerator Run()
    {
        var endOfFrame = new WaitForEndOfFrame();
        while (!_closed)
        {
            yield return null;

            try
            {
                if (!_recording)
                {
                    ReleaseFrameBuffers();
                    continue;
                }

                if (!IsCaptureDue())
                {
                    continue;
                }
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "Session replay failed to prepare a frame.");
                continue;
            }

            yield return endOfFrame;

            try
            {
                Capture();
            }
            catch (Exception e)
            {
                _readbackPending = false;
                _logger?.LogError(e, "Session replay failed to capture a frame.");
            }
        }

        ReleaseFrameBuffers();
    }

    private bool IsCaptureDue()
    {
        if (!_resumed || _readbackPending || _frameQueued || _config is not { } config)
        {
            return false;
        }

        var now = Time.realtimeSinceStartup;
        if (now < _nextCaptureTime)
        {
            return false;
        }

        var interval = 1f / config.FrameRate;
        _nextCaptureTime += interval;
        if (_nextCaptureTime < now)
        {
            _nextCaptureTime = now + interval;
        }

        return true;
    }

    private void Capture()
    {
        if (_closed || !_recording || !_resumed || _config is not { } config)
        {
            return;
        }

        EnsureFrameBuffers(config);

        var previous = RenderTexture.active;
        try
        {
            ScreenCapture.CaptureScreenshotIntoRenderTexture(_screen);
            SentryScreenshot.BlitScreen(_screen!, _frame!, topDown: true);
        }
        finally
        {
            RenderTexture.active = previous;
        }

        _readbackPending = true;
        AsyncGPUReadback.RequestIntoNativeArray(ref _pixels, _frame, 0, OnReadback);
    }

    // Runs with no readback pending and no frame queued, so nothing else uses the textures or the pixels. The screen
    // texture follows Unity's render resolution, which can be lower than the window's, and the frame texture the
    // config's size: the blit scales one into the other.
    private void EnsureFrameBuffers(FrameConfig config)
    {
        if (_screen is null || _screen.width != Screen.width || _screen.height != Screen.height)
        {
            ReleaseTexture(ref _screen);
            _screen = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.Default);
            _screen.Create();
        }

        if (_frame is null || _frame.width != config.Width || _frame.height != config.Height)
        {
            ReleaseTexture(ref _frame);
            // RGBA bytes, as Android's ARGB_8888 bitmaps hold them. In a linear color space, sRGB keeps the colors.
            var format = QualitySettings.activeColorSpace == ColorSpace.Linear
                ? GraphicsFormat.R8G8B8A8_SRGB
                : GraphicsFormat.R8G8B8A8_UNorm;
            _frame = new RenderTexture(config.Width, config.Height, 0, format);
            _frame.Create();
        }

        var length = config.Width * config.Height * 4;
        if (!_pixels.IsCreated || _pixels.Length != length)
        {
            lock (_pixelsLock)
            {
                FreePixels();
                _pixels = new NativeArray<sbyte>(length, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            }
        }
    }

    private void OnReadback(AsyncGPUReadbackRequest readback)
    {
        _readbackPending = false;
        try
        {
            // Run has already ended and left the frame buffers to the readback that was still using them.
            if (_closed)
            {
                ReleaseFrameBuffers();
                return;
            }

            if (readback.hasError)
            {
                Drop("the GPU readback failed");
                return;
            }

            // The config can change while the frame is read back, e.g. on rotation. A frame read back after the replay
            // paused would land after the segment that ended at the pause, so it's dropped.
            if (_closed || !_recording || !_resumed || _config is not { } config)
            {
                return;
            }

            // The pixels were allocated for the frame texture, which has the readback's size.
            var width = config.Width;
            var height = config.Height;
            if (readback.width != width || readback.height != height)
            {
                Drop("its size doesn't match the replay's");
                return;
            }

            _pixelsWidth = width;
            _pixelsHeight = height;
            _frameQueued = true;
            _sentryJava.RunJniSafe(_handOverFrame, nameof(HandOverFrame), isMainThread: false);
        }
        catch (Exception e)
        {
            _logger?.LogError(e, "Session replay failed to read back a frame.");
        }
    }

    // On the scope sync thread, attached to the JVM: copying a frame out of Unity's memory and into Java takes
    // milliseconds, too long for Unity's main thread.
    private void HandOverFrame()
    {
        try
        {
            if (_closed || _frames is not { } frames)
            {
                return;
            }

            lock (_pixelsLock)
            {
                // Unity's main thread frees the pixels when the recorder stops or closes, even with a frame queued.
                if (!_pixels.IsCreated)
                {
                    return;
                }

                if (_framePixels.Length != _pixels.Length)
                {
                    _framePixels = new sbyte[_pixels.Length];
                }

                _pixels.CopyTo(_framePixels);
            }

            PushFrame(frames, _framePixels, _pixelsWidth, _pixelsHeight);
        }
        catch (Exception e)
        {
            _logger?.LogError(e, "Session replay failed to hand over a frame.");
        }
        finally
        {
            _frameQueued = false;
        }
    }

    // The replay takes the frame's time here and copies the pixels into its bitmap on its own thread. It drops a frame
    // that arrives after it paused. Unity copies the array into a new Java one, which the replay keeps; the local
    // reference to it is ours. `onFrame` is called through JNI directly, as `AndroidJavaObject.Call` looks the method
    // up on each call.
    private void PushFrame(AndroidJavaObject frames, sbyte[] pixels, int width, int height)
    {
        var receiver = frames.GetRawObject();
        if (!ReferenceEquals(frames, _onFrameReceiver))
        {
            // From the receiver's own class: on a thread Unity attached, `FindClass` doesn't see the app's classes.
            var receiverClass = AndroidJNI.GetObjectClass(receiver);
            try
            {
                _onFrame = AndroidJNI.GetMethodID(receiverClass, "onFrame", "([BII)V");
            }
            finally
            {
                AndroidJNI.DeleteLocalRef(receiverClass);
            }

            ThrowPendingJavaException("looking up onFrame");
            _onFrameReceiver = frames;
        }

        var array = AndroidJNI.ToSByteArray(pixels);
        try
        {
            // Allocating the Java array can fail, e.g. with an OutOfMemoryError, and no JNI call may run while
            // it's pending.
            ThrowPendingJavaException("ToSByteArray");
            if (array == IntPtr.Zero)
            {
                throw new InvalidOperationException("ToSByteArray returned no Java array.");
            }

            _onFrameArgs[0].l = array;
            _onFrameArgs[1].i = width;
            _onFrameArgs[2].i = height;
            AndroidJNI.CallVoidMethod(receiver, _onFrame, _onFrameArgs);
            ThrowPendingJavaException("onFrame");
        }
        finally
        {
            _onFrameArgs[0].l = IntPtr.Zero;
            AndroidJNI.DeleteLocalRef(array);
        }
    }

    // Raw JNI calls leave a Java exception pending, unlike `AndroidJavaObject`, which throws it.
    private static void ThrowPendingJavaException(string call)
    {
        var exception = AndroidJNI.ExceptionOccurred();
        if (exception == IntPtr.Zero)
        {
            return;
        }

        AndroidJNI.ExceptionClear();
        string message;
        try
        {
            var exceptionClass = AndroidJNI.GetObjectClass(exception);
            var toString = AndroidJNI.GetMethodID(exceptionClass, "toString", "()Ljava/lang/String;");
            AndroidJNI.DeleteLocalRef(exceptionClass);
            message = AndroidJNI.CallStringMethod(exception, toString, Array.Empty<jvalue>());
            // In case `toString` threw too.
            AndroidJNI.ExceptionClear();
        }
        finally
        {
            AndroidJNI.DeleteLocalRef(exception);
        }

        throw new InvalidOperationException($"Java threw in {call}: {message}");
    }

    private void Drop(string reason)
    {
        _logger?.LogDebug("Session replay dropped a frame: {0}.", reason);
    }

    private void ReleaseFrameBuffers()
    {
        // A pending readback still reads the frame texture and writes the pixels.
        if (_readbackPending)
        {
            return;
        }

        ReleaseTexture(ref _screen);
        ReleaseTexture(ref _frame);
        if (_pixels.IsCreated)
        {
            lock (_pixelsLock)
            {
                FreePixels();
            }
        }
    }

    private void FreePixels()
    {
        if (_pixels.IsCreated)
        {
            _pixels.Dispose();
        }

        _pixels = default;
    }

    private static void ReleaseTexture(ref RenderTexture? texture)
    {
        if (texture is null)
        {
            return;
        }

        texture.Release();
        UnityEngine.Object.Destroy(texture);
        texture = null;
    }

    /// <summary>
    /// Implements <c>io.sentry.android.replay.Recorder</c>. Called on Android's UI thread.
    /// </summary>
    /// <remarks>
    /// Unity's <see cref="AndroidJavaProxy"/> calls these methods by their Java names, through reflection:
    /// <see cref="PreserveAttribute"/> keeps code stripping from removing them. Unity hands an exception back to the
    /// replay on Android's UI thread, so each method logs its own. <c>equals</c>, <c>hashCode</c> and
    /// <c>toString</c> are <see cref="AndroidJavaProxy"/>'s own.
    /// </remarks>
    private sealed class RecorderProxy : AndroidJavaProxy
    {
        private readonly UnityReplayRecorder _owner;

        public RecorderProxy(UnityReplayRecorder owner) : base("io.sentry.android.replay.Recorder") => _owner = owner;

        [Preserve]
        public void start() => Run(nameof(start), _owner.OnStart);

        // Unity leaves an argument that isn't a string or a primitive to the method to dispose.
        [Preserve]
        public void onConfigurationChanged(AndroidJavaObject config)
        {
            using (config)
            {
                try
                {
                    _owner.OnConfigurationChanged(config);
                }
                catch (Exception e)
                {
                    LogFailure(nameof(onConfigurationChanged), e);
                }
            }
        }

        [Preserve]
        public void resume() => Run(nameof(resume), _owner.OnResume);

        [Preserve]
        public void pause() => Run(nameof(pause), _owner.OnPause);

        [Preserve]
        public void reset() => Run(nameof(reset), _owner.OnReset);

        [Preserve]
        public void stop() => Run(nameof(stop), _owner.OnStop);

        [Preserve]
        public void close() => Run(nameof(close), _owner.OnClose);

        private void Run(string method, Action action)
        {
            try
            {
                _owner._logger?.LogDebug("Session replay recorder: {0}.", method);
                action();
            }
            catch (Exception e)
            {
                LogFailure(method, e);
            }
        }

        private void LogFailure(string method, Exception e) =>
            _owner._logger?.LogError(e, "Session replay recorder failed in '{0}'.", method);
    }

    /// <summary>
    /// Implements <c>io.sentry.android.replay.ReplayRecorderFactory</c>. The replay calls it once, when it registers,
    /// on the thread that initializes the Android SDK.
    /// </summary>
    private sealed class RecorderFactory : AndroidJavaProxy
    {
        private readonly UnityReplayRecorder _owner;

        public RecorderFactory(UnityReplayRecorder owner) : base("io.sentry.android.replay.ReplayRecorderFactory") =>
            _owner = owner;

        // Called by its Java name, like the recorder's methods. Unity leaves the argument to the method to dispose: the
        // recorder keeps it. An exception isn't caught: Unity hands it to the replay, which then fails to register and
        // records nothing, rather than the app's views.
        [Preserve]
        public AndroidJavaObject create(AndroidJavaObject frames)
        {
            _owner._frames = frames;
            // Unity disposes the returned object, so it can't be the proxy itself. Passing the proxy through Java
            // gives the Java object behind it.
            using var objects = new AndroidJavaClass("java.util.Objects");
            return objects.CallStatic<AndroidJavaObject>("requireNonNull", _owner._recorder);
        }
    }
}
