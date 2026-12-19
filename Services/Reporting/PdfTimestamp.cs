using System;
using System.Formats.Asn1;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Services.Reporting;

/// <summary>Where a report's certificate signature stands on its trusted timestamp.</summary>
public enum TimestampState
{
    /// <summary>No authority is set (the default), or the report has no certificate signature.</summary>
    Off,

    /// <summary>The signature carries a timestamp token.</summary>
    Stamped,

    /// <summary>An authority is set but could not stamp the signature (offline, refused, or the token did not fit); it is stamped later.</summary>
    Pending,
}

/// <summary>What happened to the timestamp of one report.</summary>
public sealed record TimestampOutcome(TimestampState State, string Text, DateTimeOffset? At = null)
{
    public static readonly TimestampOutcome Off = new(TimestampState.Off, "Trusted timestamp is off.");
}

/// <summary>
/// B4.14: the trusted timestamp of a report's certificate signature, RFC 3161 inside PAdES (ETSI EN 319 142, B-T level): the
/// TimeStampToken of the SHA-256 of the CMS signature value is the unsigned attribute <c>id-aa-signatureTimeStampToken</c>
/// (1.2.840.113549.1.9.16.2.14) of the SignerInfo. An unsigned attribute is outside the bytes the PDF signature covers, so a token can
/// also be added later by writing it into the signature's reserved space (<see cref="StampLaterAsync"/>) without touching the signed
/// bytes. The token carries the authority's certificates (certReq), so a reader can check it and keep the proofs (long-term validation).
/// </summary>
public static class PdfTimestamp
{
    public const string SignatureTimeStampToken = "1.2.840.113549.1.9.16.2.14";

    /// <summary>Space reserved in a signature for the token (hex doubles it in the file); a token with a long chain can need most of it.</summary>
    public const int Reserve = 12 * 1024;

    private static readonly Regex ByteRange = new(@"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]", RegexOptions.Compiled);

    /// <summary>The CMS with the authority's token added to its first signer. Throws when the authority fails or answers with a refusal.</summary>
    public static async Task<byte[]> AddTokenAsync(byte[] cms, ITimestampAuthority authority, CancellationToken ct)
    {
        var signed = new SignedCms();
        signed.Decode(cms);
        var signer = signed.SignerInfos[0];
        var request = Rfc3161TimestampRequest.CreateFromData(signer.GetSignature(), HashAlgorithmName.SHA256,
            requestSignerCertificates: true, nonce: RandomNumberGenerator.GetBytes(8));
        var response = await authority.RequestAsync(request.Encode(), ct).ConfigureAwait(false);
        var token = request.ProcessResponse(response, out _);
        signer.AddUnsignedAttribute(new AsnEncodedData(new Oid(SignatureTimeStampToken), token.AsSignedCms().Encode()));
        return signed.Encode();
    }

    /// <summary>The time in the token of a CMS signature, or null when it has none.</summary>
    public static DateTimeOffset? TimeOf(byte[] cms)
    {
        try
        {
            var signed = new SignedCms();
            signed.Decode(cms);
            foreach (var attribute in signed.SignerInfos[0].UnsignedAttributes)
                if (attribute.Oid?.Value == SignatureTimeStampToken && attribute.Values.Count > 0
                    && Rfc3161TimestampToken.TryDecode(attribute.Values[0].RawData, out var token, out _))
                    return token.TokenInfo.Timestamp;
        }
        catch (CryptographicException)
        {
            return null;
        }
        return null;
    }

    /// <summary>Where the signature's CMS sits in the file: its start, the hex digits it may use, and the CMS itself (without the zero padding).</summary>
    private static (int HexStart, int HexLength, byte[] Cms)? Locate(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        if (ByteRange.Match(text) is not { Success: true } m) return null;
        // /ByteRange [0 a b c]: the signature's <hex> lies in the gap from a to b.
        var gapStart = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        var gapEnd = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        if (gapStart < 0 || gapEnd > pdf.Length || gapEnd - gapStart < 4 || pdf[gapStart] != (byte)'<' || pdf[gapEnd - 1] != (byte)'>') return null;
        var hex = text.Substring(gapStart + 1, gapEnd - gapStart - 2);
        byte[] raw;
        try { raw = Convert.FromHexString(hex); }
        catch (FormatException) { return null; }
        try
        {
            AsnDecoder.ReadEncodedValue(raw, AsnEncodingRules.BER, out _, out _, out var length);
            return (gapStart + 1, hex.Length, raw[..length]);
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    /// <summary>The timestamp state of a finished PDF: no signature means Off; a signature with a token Stamped; one without Pending.</summary>
    public static TimestampOutcome StateOf(byte[] pdf)
    {
        if (Locate(pdf) is not { } found) return TimestampOutcome.Off;
        return TimeOf(found.Cms) is { } at
            ? new TimestampOutcome(TimestampState.Stamped, $"Trusted timestamp {at.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)}.", at)
            : new TimestampOutcome(TimestampState.Pending, "The certificate signature has no trusted timestamp yet.");
    }

    /// <summary>
    /// Adds a token to a PDF whose certificate signature has none, in the space the signature reserved; the signed bytes do not change.
    /// Returns the PDF as it is when it is already stamped, has no signature, or the token does not fit. Throws when the authority fails.
    /// </summary>
    public static async Task<(byte[] Pdf, TimestampOutcome Outcome)> StampLaterAsync(byte[] pdf, ITimestampAuthority authority, CancellationToken ct)
    {
        if (Locate(pdf) is not { } found) return (pdf, TimestampOutcome.Off);
        if (TimeOf(found.Cms) is not null) return (pdf, StateOf(pdf));
        var stamped = await AddTokenAsync(found.Cms, authority, ct).ConfigureAwait(false);
        if (stamped.Length * 2 > found.HexLength)
            return (pdf, new TimestampOutcome(TimestampState.Pending, "The timestamp does not fit in the signature of this file."));
        var hex = Convert.ToHexString(stamped).PadRight(found.HexLength, '0');
        var copy = (byte[])pdf.Clone();
        Encoding.ASCII.GetBytes(hex).CopyTo(copy, found.HexStart);
        return (copy, StateOf(copy));
    }
}
