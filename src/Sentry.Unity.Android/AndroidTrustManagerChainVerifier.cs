using System;
using System.Collections.Generic;
using Sentry.Extensibility;
using UnityEngine;

namespace Sentry.Unity.Android;

/// <summary>
/// Verifies a server's certificate chain, leaf first, in DER.
/// </summary>
internal interface IChainVerifier
{
    bool Verify(IReadOnlyList<byte[]> derChain);
}

/// <summary>
/// Verifies a chain with Android's own <c>X509TrustManager</c>, built on a key store that holds only the bundled
/// ISRG Root X1. It checks how the names chain, the RSA and ECDSA signatures, validity dates, CA flags and key usage.
/// </summary>
/// <remarks>
/// It calls JNI directly with exact signatures, since Unity's <c>AndroidJavaObject</c> can't pick overloads for
/// typed arrays and <c>null</c> arguments. It has to run on a thread attached to the JVM, and only ever on one
/// thread: <see cref="JniThreadChainVerifier"/> owns it. The Java objects it keeps are global references; every
/// call frees its local ones.
/// </remarks>
internal sealed class AndroidTrustManagerChainVerifier : IChainVerifier
{
    private const int LocalFrameCapacity = 64;

    private readonly byte[] _rootDer;
    private readonly IDiagnosticLogger? _logger;

    private bool _initialized;
    private string? _initializationError;
    private IntPtr _x509CertificateClass;
    private IntPtr _byteArrayInputStreamClass;
    private IntPtr _byteArrayInputStreamInit;
    private IntPtr _certificateFactory;
    private IntPtr _generateCertificate;
    private IntPtr _getPublicKey;
    private IntPtr _getAlgorithm;
    private IntPtr _trustManager;
    private IntPtr _checkServerTrusted;
    private IntPtr _toString;

    public AndroidTrustManagerChainVerifier(byte[] rootDer, IDiagnosticLogger? logger)
    {
        _rootDer = rootDer;
        _logger = logger;
    }

    public bool Verify(IReadOnlyList<byte[]> derChain)
    {
        if (derChain.Count == 0)
        {
            return false;
        }

        if (!_initialized)
        {
            // Setting up the trust manager is tried once: what fails there fails the same way the next time.
            if (_initializationError is not null)
            {
                throw new InvalidOperationException("Android's trust manager is unavailable: " + _initializationError);
            }

            try
            {
                Initialize();
            }
            catch (Exception e)
            {
                _initializationError = e.Message;
                throw;
            }
        }

        PushLocalFrame(LocalFrameCapacity + derChain.Count * 4);
        try
        {
            var chain = AndroidJNI.NewObjectArray(derChain.Count, _x509CertificateClass, IntPtr.Zero);
            Check("NewObjectArray");
            for (var i = 0; i < derChain.Count; i++)
            {
                AndroidJNI.SetObjectArrayElement(chain, i, GenerateCertificate(derChain[i]));
                Check("SetObjectArrayElement");
            }

            // Only checked to be non-empty: "RSA" or "EC", the leaf's key algorithm.
            var leafKey = AndroidJNI.CallObjectMethod(AndroidJNI.GetObjectArrayElement(chain, 0), _getPublicKey, Args());
            Check("getPublicKey");
            var keyAlgorithm = AndroidJNI.CallStringMethod(leafKey, _getAlgorithm, Args());
            Check("getAlgorithm");
            var authType = string.IsNullOrEmpty(keyAlgorithm) ? "RSA" : keyAlgorithm;

            AndroidJNI.CallVoidMethod(_trustManager, _checkServerTrusted, Args(chain, NewString(authType)));
            var exception = AndroidJNI.ExceptionOccurred();
            if (exception != IntPtr.Zero)
            {
                AndroidJNI.ExceptionClear();
                _logger?.LogWarning("Android's trust manager rejected the chain: {0}", Describe(exception));
                return false;
            }

            return true;
        }
        finally
        {
            AndroidJNI.PopLocalFrame(IntPtr.Zero);
        }
    }

    private void Initialize()
    {
        PushLocalFrame(LocalFrameCapacity);
        try
        {
            var objectClass = FindClass("java/lang/Object");
            _toString = GetMethod(objectClass, "toString", "()Ljava/lang/String;");

            _x509CertificateClass = Global(FindClass("java/security/cert/X509Certificate"));
            _getPublicKey = GetMethod(_x509CertificateClass, "getPublicKey", "()Ljava/security/PublicKey;");
            _getAlgorithm = GetMethod(FindClass("java/security/Key"), "getAlgorithm", "()Ljava/lang/String;");

            _byteArrayInputStreamClass = Global(FindClass("java/io/ByteArrayInputStream"));
            _byteArrayInputStreamInit = GetMethod(_byteArrayInputStreamClass, "<init>", "([B)V");

            var certificateFactoryClass = FindClass("java/security/cert/CertificateFactory");
            _certificateFactory = Global(CallStatic(certificateFactoryClass, "getInstance",
                "(Ljava/lang/String;)Ljava/security/cert/CertificateFactory;", NewString("X.509")));
            _generateCertificate = GetMethod(certificateFactoryClass, "generateCertificate",
                "(Ljava/io/InputStream;)Ljava/security/cert/Certificate;");

            var keyStoreClass = FindClass("java/security/KeyStore");
            var keyStoreType = CallStatic(keyStoreClass, "getDefaultType", "()Ljava/lang/String;");
            var keyStore = CallStatic(keyStoreClass, "getInstance", "(Ljava/lang/String;)Ljava/security/KeyStore;",
                keyStoreType);
            CallVoid(keyStore, keyStoreClass, "load", "(Ljava/security/KeyStore$LoadStoreParameter;)V", IntPtr.Zero);
            CallVoid(keyStore, keyStoreClass, "setCertificateEntry",
                "(Ljava/lang/String;Ljava/security/cert/Certificate;)V",
                NewString("isrg-root-x1"), GenerateCertificate(_rootDer));

            var trustManagerFactoryClass = FindClass("javax/net/ssl/TrustManagerFactory");
            var algorithm = CallStatic(trustManagerFactoryClass, "getDefaultAlgorithm", "()Ljava/lang/String;");
            var trustManagerFactory = CallStatic(trustManagerFactoryClass, "getInstance",
                "(Ljava/lang/String;)Ljavax/net/ssl/TrustManagerFactory;", algorithm);
            CallVoid(trustManagerFactory, trustManagerFactoryClass, "init", "(Ljava/security/KeyStore;)V", keyStore);

            var trustManagers = AndroidJNI.CallObjectMethod(trustManagerFactory,
                GetMethod(trustManagerFactoryClass, "getTrustManagers", "()[Ljavax/net/ssl/TrustManager;"), Args());
            Check("getTrustManagers");

            var x509TrustManagerClass = FindClass("javax/net/ssl/X509TrustManager");
            _checkServerTrusted = GetMethod(x509TrustManagerClass, "checkServerTrusted",
                "([Ljava/security/cert/X509Certificate;Ljava/lang/String;)V");

            var count = AndroidJNI.GetArrayLength(trustManagers);
            for (var i = 0; i < count && _trustManager == IntPtr.Zero; i++)
            {
                var trustManager = AndroidJNI.GetObjectArrayElement(trustManagers, i);
                if (AndroidJNI.IsInstanceOf(trustManager, x509TrustManagerClass))
                {
                    _trustManager = Global(trustManager);
                }
            }

            if (_trustManager == IntPtr.Zero)
            {
                throw new InvalidOperationException("Android has no X509TrustManager.");
            }

            _initialized = true;
        }
        finally
        {
            AndroidJNI.PopLocalFrame(IntPtr.Zero);
        }
    }

    private IntPtr GenerateCertificate(byte[] der)
    {
        var bytes = new sbyte[der.Length];
        Buffer.BlockCopy(der, 0, bytes, 0, der.Length);
        var javaBytes = AndroidJNI.ToSByteArray(bytes);
        Check("ToSByteArray");
        var stream = AndroidJNI.NewObject(_byteArrayInputStreamClass, _byteArrayInputStreamInit, Args(javaBytes));
        Check("ByteArrayInputStream");
        var certificate = AndroidJNI.CallObjectMethod(_certificateFactory, _generateCertificate, Args(stream));
        Check("generateCertificate");
        return certificate;
    }

    private static void PushLocalFrame(int capacity)
    {
        if (AndroidJNI.PushLocalFrame(capacity) != 0)
        {
            AndroidJNI.ExceptionClear();
            throw new InvalidOperationException("JNI is out of memory for local references.");
        }
    }

    private IntPtr FindClass(string name)
    {
        var clazz = AndroidJNI.FindClass(name);
        Check("FindClass " + name);
        return clazz;
    }

    private IntPtr GetMethod(IntPtr clazz, string name, string signature)
    {
        var method = AndroidJNI.GetMethodID(clazz, name, signature);
        Check(name);
        return method;
    }

    private IntPtr CallStatic(IntPtr clazz, string name, string signature, params IntPtr[] args)
    {
        var method = AndroidJNI.GetStaticMethodID(clazz, name, signature);
        Check(name);
        var result = AndroidJNI.CallStaticObjectMethod(clazz, method, Args(args));
        Check(name);
        return result;
    }

    private void CallVoid(IntPtr target, IntPtr clazz, string name, string signature, params IntPtr[] args)
    {
        var method = GetMethod(clazz, name, signature);
        AndroidJNI.CallVoidMethod(target, method, Args(args));
        Check(name);
    }

    private IntPtr NewString(string value)
    {
        var text = AndroidJNI.NewStringUTF(value);
        Check("NewStringUTF");
        return text;
    }

    private IntPtr Global(IntPtr local)
    {
        var global = AndroidJNI.NewGlobalRef(local);
        if (global == IntPtr.Zero)
        {
            throw new InvalidOperationException("JNI could not create a global reference.");
        }

        return global;
    }

    private void Check(string what)
    {
        var exception = AndroidJNI.ExceptionOccurred();
        if (exception == IntPtr.Zero)
        {
            return;
        }

        AndroidJNI.ExceptionClear();
        throw new InvalidOperationException($"JNI call '{what}' threw {Describe(exception)}");
    }

    private string Describe(IntPtr throwable)
    {
        if (_toString == IntPtr.Zero)
        {
            return "a Java exception";
        }

        var text = AndroidJNI.CallStringMethod(throwable, _toString, Args());
        if (AndroidJNI.ExceptionOccurred() != IntPtr.Zero)
        {
            AndroidJNI.ExceptionClear();
            return "a Java exception";
        }

        return text;
    }

    private static jvalue[] Args(params IntPtr[] objects)
    {
        var args = new jvalue[objects.Length];
        for (var i = 0; i < objects.Length; i++)
        {
            args[i].l = objects[i];
        }

        return args;
    }
}
