using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Signatures;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// Q88: puts a certificate signature into a finished PDF (PDFsharp): a detached CMS signature with SHA-256 over the whole file, with the
/// certificate named in the signed attributes, as PAdES asks. It has no time stamp: the time is this computer's. It must be the last step,
/// because any later change to the file breaks it. It is not visible on a page; a PDF reader shows it in its signature panel.
/// </summary>
public static class PdfCertificateSignature
{
    /// <summary>The object identifier of the "signing certificate, version 2" attribute (RFC 5035).</summary>
    internal const string SigningCertificateV2 = "1.2.840.113549.1.9.16.2.47";

    public static async Task<byte[]> SignAsync(byte[] pdf, OpenCertificate certificate, string reason) =>
        (await SignAsync(pdf, certificate, reason, null)).Pdf;

    /// <summary>
    /// Signs and, when <paramref name="authority"/> is given, asks it for a trusted timestamp of the signature (B4.14, <see cref="PdfTimestamp"/>).
    /// An authority that fails never stops the signature: the file is signed without the token and the outcome says Pending.
    /// </summary>
    public static async Task<(byte[] Pdf, TimestampOutcome Timestamp)> SignAsync(byte[] pdf, OpenCertificate certificate, string reason, ITimestampAuthority? authority)
    {
        using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify);
        var signer = new Signer(certificate, authority);
        DigitalSignatureHandler.ForDocument(document, signer, new DigitalSignatureOptions { Reason = reason, AppName = "Olympus" });
        using var output = new MemoryStream();
        await document.SaveAsync(output);
        return (output.ToArray(), signer.Timestamp);
    }

    /// <summary>True when the PDF carries a certificate signature.</summary>
    public static bool IsIn(byte[] pdf) => Encoding.Latin1.GetString(pdf).Contains("/ByteRange", StringComparison.Ordinal);

    /// <summary>
    /// The PDF without its certificate signature. A step that has to change the file (a password lock) uses it first, so that the copy
    /// carries no signature instead of a broken one.
    /// </summary>
    public static byte[] Without(byte[] pdf)
    {
        if (!IsIn(pdf)) return pdf;
        try
        {
            using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify);
            if (document.Internals.Catalog.Elements.GetDictionary("/AcroForm") is { } form)
            {
                RemoveSignatures(form.Elements.GetArray("/Fields"));
                form.Elements.Remove("/SigFlags");
            }

            foreach (var page in document.Pages) RemoveSignatures(page.Elements.GetArray("/Annots"));
            using var output = new MemoryStream();
            document.Save(output);
            return output.ToArray();
        }
        catch (Exception e) when (e is not OutOfMemoryException)   // PDFsharp throws a plain Exception for a file it can't read
        {
            LogService.Warn("Could not take the certificate signature out of a PDF (" + e.GetType().Name + ")");
            throw new InvalidOperationException("Could not take the certificate signature out of the PDF.");
        }
    }

    private static void RemoveSignatures(PdfArray? items)
    {
        for (var i = (items?.Elements.Count ?? 0) - 1; i >= 0; i--)
            if (items!.Elements.GetDictionary(i)?.Elements.GetName("/FT") == "/Sig") items.Elements.RemoveAt(i);
    }

    private sealed class Signer(OpenCertificate certificate, ITimestampAuthority? authority = null) : IDigitalSigner
    {
        /// <summary>What became of the timestamp; read after the file is saved.</summary>
        public TimestampOutcome Timestamp { get; private set; } = TimestampOutcome.Off;

        private int _reserved;

        public string CertificateName => certificate.Certificate.GetNameInfo(X509NameType.SimpleName, false);

        // An ECDSA signature differs by a few bytes from one time to the next; the rest of the space is filled with zeros.
        public Task<int> GetSignatureSizeAsync() => Task.FromResult(_reserved = Sign([0]).Length + 32 + (authority is null ? 0 : PdfTimestamp.Reserve));

        public async Task<byte[]> GetSignatureAsync(Stream stream)
        {
            // PDFsharp gives a stream over the two signed ranges that stands just behind /ByteRange, so it must go back to the start first.
            // It can't seek (CopyTo asks for that), and only one read of the whole length is fast: this is how PDFsharp's own signer reads it.
            var content = new byte[stream.Length];
            stream.Position = 0;
            if (stream.Read(content, 0, content.Length) != content.Length) throw new InvalidOperationException("The PDF could not be read to its end.");
            var cms = Sign(content);
            if (authority is null) return cms;
            try
            {
                using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(15));
                var stamped = await PdfTimestamp.AddTokenAsync(cms, authority, timeout.Token).ConfigureAwait(false);
                if (stamped.Length > _reserved)
                {
                    Timestamp = new TimestampOutcome(TimestampState.Pending, "The timestamp did not fit in the signature.");
                    return cms;
                }
                Timestamp = PdfTimestamp.TimeOf(stamped) is { } at
                    ? new TimestampOutcome(TimestampState.Stamped, $"Trusted timestamp {at.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", System.Globalization.CultureInfo.InvariantCulture)} by {authority.Name}.", at)
                    : new TimestampOutcome(TimestampState.Pending, "The authority's answer had no time.");
                return stamped;
            }
            catch (Exception e) when (e is System.Net.Http.HttpRequestException or OperationCanceledException or CryptographicException or InvalidOperationException or IOException)
            {
                LogService.Warn("A report was signed without a trusted timestamp: " + e.GetType().Name);
                Timestamp = new TimestampOutcome(TimestampState.Pending, $"{authority.Name} could not be reached; the report is stamped when it is next saved online.");
                return cms;
            }
        }

        private byte[] Sign(byte[] content)
        {
            var cms = new SignedCms(new ContentInfo(content), detached: true);
            // Only the certificates of the file go in: building a chain could call outside services.
            var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, certificate.Certificate)
            {
                DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"),   // SHA-256
                IncludeOption = X509IncludeOption.EndCertOnly
            };
            foreach (var other in certificate.Others) signer.Certificates.Add(other);
            signer.SignedAttributes.Add(new AsnEncodedData(new Oid(SigningCertificateV2), CertificateAttribute(certificate.Certificate)));
            cms.ComputeSignature(signer, silent: true);
            return cms.Encode();
        }

        // SigningCertificateV2 ::= SEQUENCE { certs SEQUENCE OF ESSCertIDv2 }, ESSCertIDv2 ::= SEQUENCE { certHash OCTET STRING } (SHA-256 is the default).
        private static byte[] CertificateAttribute(X509Certificate2 certificate)
        {
            var writer = new System.Formats.Asn1.AsnWriter(System.Formats.Asn1.AsnEncodingRules.DER);
            using (writer.PushSequence())
            using (writer.PushSequence())
            using (writer.PushSequence())
                writer.WriteOctetString(SHA256.HashData(certificate.RawData));
            return writer.Encode();
        }
    }
}
