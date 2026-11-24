using System;
using System.Collections.Generic;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Sentry.Unity.Android;

/// <summary>
/// Matches a server certificate against a host name through the certificate's subjectAltName DNS names (RFC 6125):
/// case-insensitive, trailing dot ignored, a wildcard only as the whole leftmost label, standing for exactly one label.
/// The subject's common name is not used.
/// </summary>
internal static class CertificateHostMatcher
{
    private const string SubjectAltNameOid = "2.5.29.17";
    private const byte SequenceTag = 0x30;
    private const byte OctetStringTag = 0x04;
    private const byte DnsNameTag = 0x82; // [2] IMPLICIT IA5String

    public static bool Matches(X509Certificate2 certificate, string host)
    {
        foreach (var name in GetDnsNames(certificate))
        {
            if (NameMatches(name, host))
            {
                return true;
            }
        }

        return false;
    }

    internal static List<string> GetDnsNames(X509Certificate2 certificate)
    {
        var names = new List<string>();
        foreach (var extension in certificate.Extensions)
        {
            if (extension.Oid?.Value == SubjectAltNameOid)
            {
                ReadDnsNames(extension.RawData, names);
            }
        }

        return names;
    }

    internal static bool NameMatches(string pattern, string host)
    {
        pattern = Normalize(pattern);
        host = Normalize(host);
        if (pattern.Length == 0 || host.Length == 0)
        {
            return false;
        }

        if (!pattern.StartsWith("*.", StringComparison.Ordinal))
        {
            return pattern.IndexOf('*') < 0 && pattern == host;
        }

        var suffix = pattern.Substring(1); // ".example.com"
        if (suffix.IndexOf('*') >= 0 || !host.EndsWith(suffix, StringComparison.Ordinal))
        {
            return false;
        }

        var label = host.Substring(0, host.Length - suffix.Length);
        return label.Length > 0 && label.IndexOf('.') < 0;
    }

    private static string Normalize(string name)
    {
        name = name.ToLowerInvariant();
        return name.EndsWith(".", StringComparison.Ordinal) ? name.Substring(0, name.Length - 1) : name;
    }

    // SubjectAltName ::= GeneralNames ::= SEQUENCE OF GeneralName; dNSName is [2] IMPLICIT IA5String.
    private static void ReadDnsNames(byte[] der, List<string> names)
    {
        var offset = 0;
        var tag = ReadHeader(der, ref offset, out var length);

        // Some platforms hand over the extension value still wrapped in its OCTET STRING.
        if (tag == OctetStringTag)
        {
            tag = ReadHeader(der, ref offset, out length);
        }

        if (tag != SequenceTag)
        {
            throw new FormatException("The subjectAltName extension is not a SEQUENCE.");
        }

        var end = offset + length;
        while (offset < end)
        {
            var nameTag = ReadHeader(der, ref offset, out var nameLength);
            if (nameTag == DnsNameTag)
            {
                names.Add(Encoding.ASCII.GetString(der, offset, nameLength));
            }

            offset += nameLength;
        }
    }

    private static byte ReadHeader(byte[] der, ref int offset, out int length)
    {
        if (offset + 2 > der.Length)
        {
            throw new FormatException("Truncated DER.");
        }

        var tag = der[offset++];
        int first = der[offset++];
        if (first < 0x80)
        {
            length = first;
        }
        else
        {
            var count = first & 0x7F;
            if (count is 0 or > 3 || offset + count > der.Length)
            {
                throw new FormatException("Unsupported DER length.");
            }

            length = 0;
            for (var i = 0; i < count; i++)
            {
                length = (length << 8) | der[offset++];
            }
        }

        if (length > der.Length - offset)
        {
            throw new FormatException("Truncated DER.");
        }

        return tag;
    }
}
