using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Sentry.Extensibility;

namespace Sentry.Unity.Android;

/// <summary>
/// The certificate callback of the SDK's own uploads on Android 7.1 and older. On top of what the platform accepts,
/// it accepts a chain the platform can't verify only because it lacks ISRG Root X1: the chain has to verify up to the
/// bundled root and its leaf certificate has to match the DSN host.
/// </summary>
internal sealed class IsrgRootX1CertificateValidator
{
    private readonly IChainVerifier _verifier;
    private readonly string _host;
    private readonly IDiagnosticLogger? _logger;

    public IsrgRootX1CertificateValidator(IChainVerifier verifier, string host, IDiagnosticLogger? logger)
    {
        _verifier = verifier;
        _host = host;
        _logger = logger;
    }

    // `HttpClientHandler.ServerCertificateCustomValidationCallback`. The request's URI is relative here, so the
    // DSN host stands in for it.
    public bool Validate(HttpRequestMessage request, X509Certificate2? certificate, X509Chain? chain, SslPolicyErrors errors)
    {
        if (errors == SslPolicyErrors.RemoteCertificateChainErrors && TrustsChain(certificate, chain))
        {
            return true;
        }

        // What the SDK's uploads got without this callback: the game's ServicePointManager callback decides when it
        // set one, else the platform's verdict.
        var gameCallback = ServicePointManager.ServerCertificateValidationCallback;
        if (gameCallback is not null)
        {
            try
            {
                return gameCallback(request, certificate!, chain!, errors);
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "The ServicePointManager certificate callback failed.");
                return false;
            }
        }

        return errors == SslPolicyErrors.None;
    }

    private bool TrustsChain(X509Certificate2? certificate, X509Chain? chain)
    {
        try
        {
            var certificates = Collect(certificate, chain);
            if (certificates.Count == 0)
            {
                _logger?.LogWarning("Rejecting the certificate of '{0}': the server sent no certificate.", _host);
                return false;
            }

            if (!CertificateHostMatcher.Matches(certificates[0], _host))
            {
                _logger?.LogWarning("Rejecting the certificate of '{0}': it doesn't name that host.", _host);
                return false;
            }

            if (!_verifier.Verify(certificates.Select(c => c.RawData).ToList()))
            {
                _logger?.LogWarning("Rejecting the certificate of '{0}': its chain doesn't verify to ISRG Root X1.", _host);
                return false;
            }

            _logger?.LogDebug("Accepting the certificate of '{0}': its chain verifies to the bundled ISRG Root X1.", _host);
            return true;
        }
        catch (Exception e)
        {
            _logger?.LogError(e, "Rejecting the certificate of '{0}': checking it against ISRG Root X1 failed.", _host);
            return false;
        }
    }

    // The leaf first, then the rest of the chain the platform handed over, without duplicates.
    internal static List<X509Certificate2> Collect(X509Certificate2? certificate, X509Chain? chain)
    {
        var certificates = new List<X509Certificate2>();
        var seen = new HashSet<string>();

        void Add(X509Certificate2? cert)
        {
            if (cert is not null && seen.Add(Convert.ToBase64String(cert.RawData)))
            {
                certificates.Add(cert);
            }
        }

        Add(certificate);
        if (chain is not null)
        {
            foreach (var element in chain.ChainElements)
            {
                Add(element.Certificate);
            }
        }

        return certificates;
    }
}
