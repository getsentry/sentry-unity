using System;
using System.Collections;
using System.Threading;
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
/// The Android SDK calls the recorder on Android's UI thread. Those calls only update the state below; Unity's main
/// thread reads it and captures the frames, and the SDK's scope sync thread copies them out of Unity's memory and
/// hands them over. No thread waits on another, but for the copy: closing the SDK blocks Unity's main thread while
/// the UI thread stops and closes the recorder.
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
    // 1 when the replay needs a frame config: every (re)started replay starts without one.
    private int _configNeeded;
    // The window size of the current config. Android's UI thread only.
    private int _configuredWidth;
    private int _configuredHeight;

    // Set on Unity's main thread before the recorder starts.
    private volatile AndroidJavaObject? _replayIntegration;
    // The replay's frame receiver, which it hands the recorder factory when it registers.
    private volatile AndroidJavaObject? _frames;
    private AndroidJavaObject? _mainHandler;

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
    private int _screenWidth;
    private int _screenHeight;

    public UnityReplayRecorder(SentryJava sentryJava, IDiagnosticLogger? logger)
    {
        _sentryJava = sentryJava;
        _logger = logger;
        _handOverFrame = HandOverFrame;
        _recorder = new RecorderProxy(this);
        _factory = new RecorderFactory(this);
    }

    /// <summary>
    /// Hands the Android SDK's replay this recorder, through its recorder factory. Runs in the options callback of
    /// the Android SDK's initialization, before the integrations register.
    /// </summary>
    public void Install(AndroidJavaObject androidOptions)
    {
        var replayIntegration = androidOptions.Call<AndroidJavaObject>("getReplayController");
        using var replayClass = new AndroidJavaClass(ReplayIntegrationClass);
        if (replayIntegration is null ||
            !AndroidJNI.IsInstanceOf(replayIntegration.GetRawObject(), replayClass.GetRawClass()))
        {
            replayIntegration?.Dispose();
            throw new InvalidOperationException("The Android SDK's replay controller isn't its replay integration.");
        }

        replayIntegration.Call("setRecorderFactory", _factory);
        _replayIntegration = replayIntegration;
        _logger?.LogDebug("Session replay records the frames Unity captures.");
    }

    /// <summary>
    /// Starts capturing on Unity's main thread, once the Android SDK is initialized.
    /// </summary>
    public void Start()
    {
        if (_replayIntegration is null)
        {
            return;
        }

        using var looperClass = new AndroidJavaClass("android.os.Looper");
        using var mainLooper = looperClass.CallStatic<AndroidJavaObject>("getMainLooper");
        _mainHandler = new AndroidJavaObject("android.os.Handler", mainLooper);
        SentryMonoBehaviour.Instance.StartCoroutine(Run());
    }

    // The recorder's calls, on Android's UI thread.

    // A started recorder captures until it's paused: the replay only resumes a paused one.
    private void OnStart()
    {
        _config = null;
        _resumed = true;
        _recording = true;
        Interlocked.Exchange(ref _configNeeded, 1);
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

    private void OnReset()
    {
        _config = null;
        Interlocked.Exchange(ref _configNeeded, 1);
    }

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

                RequestConfig();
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

    // The replay computes the frame config from the window size. It doesn't send one to a recorder of its own.
    // A change of Unity's screen size, e.g. on rotation, asks for a new one.
    private void RequestConfig()
    {
        var width = Screen.width;
        var height = Screen.height;
        var needed = Interlocked.Exchange(ref _configNeeded, 0) == 1;
        if (!needed && width == _screenWidth && height == _screenHeight)
        {
            return;
        }

        _screenWidth = width;
        _screenHeight = height;
        _mainHandler?.Call<bool>("post", new AndroidJavaRunnable(() => OnWindowSizeChanged(width, height)));
    }

    // On Android's UI thread, where the replay's own recorder reports the window size. Unity's screen size can be a
    // lower render resolution than the window. The replay scales recorded touches, which are in window pixels, by the
    // config it computes from the window size, so it gets the window's.
    private void OnWindowSizeChanged(int screenWidth, int screenHeight)
    {
        try
        {
            var replayIntegration = _replayIntegration;
            if (replayIntegration is null || _closed)
            {
                return;
            }

            // Starting or resetting the replay clears the config on this thread, so a config for this size is current.
            if (_config is not null && screenWidth == _configuredWidth && screenHeight == _configuredHeight)
            {
                return;
            }

            if (replayIntegration.Call<bool>("isRecording"))
            {
                var windowSize = GetWindowSize();
                if (windowSize is null)
                {
                    // Before the window is laid out, Unity's screen size stands in, so recording can start. A later
                    // frame asks again for the window's. A new size starts a new segment, so it's sent only once.
                    _configuredWidth = 0;
                    _configuredHeight = 0;
                    Interlocked.Exchange(ref _configNeeded, 1);
                    if (_config is null)
                    {
                        replayIntegration.Call("onWindowSizeChanged", screenWidth, screenHeight);
                    }

                    return;
                }

                var (width, height) = windowSize.Value;
                _configuredWidth = screenWidth;
                _configuredHeight = screenHeight;
                replayIntegration.Call("onWindowSizeChanged", width, height);
            }
            else if (_recording)
            {
                Interlocked.Exchange(ref _configNeeded, 1);
            }
        }
        catch (Exception e)
        {
            _logger?.LogError(e, "Session replay failed to update the frame size.");
        }
    }

    // The size of the activity's window, in pixels. Null before it's laid out.
    private static (int Width, int Height)? GetWindowSize()
    {
        using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
        using var window = activity?.Call<AndroidJavaObject>("getWindow");
        using var decorView = window?.Call<AndroidJavaObject>("getDecorView");
        if (decorView is null)
        {
            return null;
        }

        var width = decorView.Call<int>("getWidth");
        var height = decorView.Call<int>("getHeight");
        return width > 0 && height > 0 ? (width, height) : null;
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

    // Runs with no readback pending and no frame queued, so nothing else uses the textures or the pixels.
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
