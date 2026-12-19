using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using Olympus_2.Data;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Imaging;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>A time-stamp authority made in memory (RFC 3161): never the network. Answers with a signed TSTInfo for the request's hash.</summary>
internal sealed class FakeTimestampAuthority : ITimestampAuthority
{
    private readonly X509Certificate2 _certificate;

    public FakeTimestampAuthority(DateTimeOffset? time = null)
    {
        Time = time ?? new DateTimeOffset(2026, 12, 19, 3, 30, 0, TimeSpan.Zero);
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Fake TSA", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.8")], true));
        _certificate = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(1));
    }

    public DateTimeOffset Time { get; set; }
    public bool Offline { get; set; }
    public int Calls { get; private set; }
    public byte[]? LastRequest { get; private set; }
    public string Name => "tsa.test";

    public Task<byte[]> RequestAsync(byte[] timeStampRequest, CancellationToken ct)
    {
        Calls++;
        LastRequest = timeStampRequest;
        if (Offline) throw new HttpRequestException("offline");
        Assert.True(Rfc3161TimestampRequest.TryDecode(timeStampRequest, out var request, out _));
        var info = new AsnWriter(AsnEncodingRules.DER);
        using (info.PushSequence())
        {
            info.WriteInteger(1);
            info.WriteObjectIdentifier("1.2.3.4");
            using (info.PushSequence())
            {
                using (info.PushSequence()) { info.WriteObjectIdentifier("2.16.840.1.101.3.4.2.1"); info.WriteNull(); }
                info.WriteOctetString(request.GetMessageHash().Span);
            }
            info.WriteInteger(42);
            info.WriteGeneralizedTime(Time, omitFractionalSeconds: true);
            if (request.GetNonce() is { } nonce) info.WriteIntegerUnsigned(nonce.Span);
        }
        var cms = new SignedCms(new ContentInfo(new Oid("1.2.840.113549.1.9.16.1.4"), info.Encode()));
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, _certificate) { IncludeOption = X509IncludeOption.EndCertOnly };
        var ess = new AsnWriter(AsnEncodingRules.DER);
        using (ess.PushSequence()) using (ess.PushSequence()) using (ess.PushSequence()) ess.WriteOctetString(SHA256.HashData(_certificate.RawData));
        signer.SignedAttributes.Add(new AsnEncodedData(new Oid(PdfCertificateSignature.SigningCertificateV2), ess.Encode()));
        cms.ComputeSignature(signer);
        var response = new AsnWriter(AsnEncodingRules.DER);
        using (response.PushSequence())
        {
            using (response.PushSequence()) response.WriteInteger(0);
            response.WriteEncodedValue(cms.Encode());
        }
        return Task.FromResult(response.Encode());
    }
}

/// <summary>The trusted timestamp of a report's certificate signature (B4.14).</summary>
public class TimestampTests
{
    private static byte[] Pdf() => CertificateSignatureTests.PdfForTests();

    private static OpenCertificate Open(out SigningCertificates store)
    {
        store = CertificateSignatureTests.NewStore();
        store.Save(CertificateSignatureTests.Pfx(), CertificateSignatureTests.PasswordForTests, DateTime.Now);
        return store.Open()!;
    }

    [Fact]
    public async Task A_stamped_signature_carries_the_token_and_the_request_holds_the_hash_of_the_signature_value()
    {
        using var certificate = Open(out _);
        var tsa = new FakeTimestampAuthority();

        var (signed, outcome) = await PdfCertificateSignature.SignAsync(Pdf(), certificate, "Signed test report", tsa);

        Assert.Equal(TimestampState.Stamped, outcome.State);
        Assert.Equal(1, tsa.Calls);
        Assert.Contains("2026-12-19 03:30 UTC", outcome.Text);
        var state = PdfTimestamp.StateOf(signed);
        Assert.Equal(TimestampState.Stamped, state.State);
        Assert.Equal(tsa.Time, state.At);
        // The token is of the SHA-256 of the CMS signature value, as PAdES B-T asks.
        Assert.True(Rfc3161TimestampRequest.TryDecode(tsa.LastRequest!, out var request, out _));
        Assert.Equal("2.16.840.1.101.3.4.2.1", request.HashAlgorithmId.Value);
        Assert.True(request.RequestSignerCertificate);
        Assert.NotNull(request.GetNonce());
    }

    [Fact]
    public async Task An_authority_that_is_offline_never_stops_the_signature_and_the_state_is_pending()
    {
        using var certificate = Open(out _);
        var tsa = new FakeTimestampAuthority { Offline = true };

        var (signed, outcome) = await PdfCertificateSignature.SignAsync(Pdf(), certificate, "Signed test report", tsa);

        Assert.Equal(TimestampState.Pending, outcome.State);
        Assert.Contains("tsa.test", outcome.Text);
        Assert.True(PdfCertificateSignature.IsIn(signed));
        Assert.Equal(TimestampState.Pending, PdfTimestamp.StateOf(signed).State);
    }

    [Fact]
    public async Task No_authority_means_off_and_no_reserved_space()
    {
        using var certificate = Open(out _);
        var plain = await PdfCertificateSignature.SignAsync(Pdf(), certificate, "Signed test report");
        var (_, outcome) = await PdfCertificateSignature.SignAsync(Pdf(), certificate, "Signed test report", null);
        Assert.Equal(TimestampState.Off, outcome.State);
        Assert.Equal(TimestampState.Pending, PdfTimestamp.StateOf(plain).State);   // a signature with no token
    }

    [Fact]
    public async Task A_pending_file_is_stamped_later_without_changing_the_signed_bytes()
    {
        using var certificate = Open(out _);
        var (signed, _) = await PdfCertificateSignature.SignAsync(Pdf(), certificate, "Signed test report", new FakeTimestampAuthority { Offline = true });
        var tsa = new FakeTimestampAuthority();

        var (later, outcome) = await PdfTimestamp.StampLaterAsync(signed, tsa, CancellationToken.None);

        Assert.Equal(TimestampState.Stamped, outcome.State);
        Assert.Equal(signed.Length, later.Length);
        var range = System.Text.RegularExpressions.Regex.Match(System.Text.Encoding.Latin1.GetString(later), @"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]");
        var a = int.Parse(range.Groups[2].Value);
        var b = int.Parse(range.Groups[3].Value);
        Assert.Equal(signed[..a], later[..a]);   // everything the signature covers is the same
        Assert.Equal(signed[b..], later[b..]);
        var (again, same) = await PdfTimestamp.StampLaterAsync(later, tsa, CancellationToken.None);
        Assert.Equal(1, tsa.Calls);   // already stamped: no second request
        Assert.Equal(TimestampState.Stamped, same.State);
        Assert.Equal(later, again);
    }

    [Fact]
    public void The_address_is_off_until_set_and_only_http_or_https()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        Assert.Null(TimestampSettings.Url);
        Assert.Null(TimestampSettings.Current());
        Assert.Throws<ArgumentException>(() => TimestampSettings.Save("ftp://tsa.example.org"));
        Assert.Throws<ArgumentException>(() => TimestampSettings.Save("not an address"));

        TimestampSettings.Save(" http://tsa.example.org/ts ");
        Assert.Equal("tsa.example.org", TimestampSettings.Url!.Host);
        Assert.Equal("tsa.example.org", TimestampSettings.Current()!.Name);
        TimestampSettings.Save("  ");
        Assert.Null(TimestampSettings.Url);
    }

    [Fact]
    public async Task Saved_files_that_wait_are_stamped_when_unchanged_and_dropped_when_changed()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var certificate = Open(out _);
        TimestampSettings.Save("http://tsa.example.org/ts");
        var (pending, _) = await PdfCertificateSignature.SignAsync(Pdf(), certificate, "Signed test report", new FakeTimestampAuthority { Offline = true });
        using var folder = new TempFolder();
        var kept = Path.Combine(folder.Path, "kept.pdf");
        var edited = Path.Combine(folder.Path, "edited.pdf");
        await File.WriteAllBytesAsync(kept, pending, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(edited, pending, TestContext.Current.CancellationToken);
        TimestampQueue.NoteSaved(kept, pending);
        TimestampQueue.NoteSaved(edited, pending);
        TimestampQueue.NoteSaved(Path.Combine(folder.Path, "note.txt"), pending);   // not a PDF
        Assert.Equal(2, TimestampQueue.Read().Count);
        await File.AppendAllTextAsync(edited, "x", TestContext.Current.CancellationToken);

        var offline = await TimestampQueue.StampPendingAsync(new FakeTimestampAuthority { Offline = true }, TestContext.Current.CancellationToken);
        Assert.Equal((0, 1), offline);   // the changed file is dropped; the other still waits

        var (stamped, waiting) = await TimestampQueue.StampPendingAsync(new FakeTimestampAuthority(), TestContext.Current.CancellationToken);
        Assert.Equal((1, 0), (stamped, waiting));
        Assert.Equal(TimestampState.Stamped, PdfTimestamp.StateOf(await File.ReadAllBytesAsync(kept, TestContext.Current.CancellationToken)).State);
        Assert.Empty(TimestampQueue.Read());
    }
}
