using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Reporting;

/// <summary>What the settings show about the certificate: never the key.</summary>
public sealed record SigningCertificateInfo(string Subject, string Issuer, DateTime Starts, DateTime Ends)
{
    /// <summary>Days before the end at which the settings start to warn.</summary>
    public const int WarnDays = 30;

    public bool IsUsable(DateTime now) => now >= Starts && now <= Ends;

    /// <summary>Why the certificate cannot sign now, or that it ends soon; null when there is nothing to say.</summary>
    public string? Warning(DateTime now) =>
        now > Ends ? $"This certificate ended on {Ends.ToIsoDay()}. New reports have no certificate signature until you add a new one."
        : now < Starts ? $"This certificate starts on {Starts.ToIsoDay()}. Reports have no certificate signature before that day."
        : (Ends.Date - now.Date).Days is var days && days <= WarnDays ? $"This certificate ends on {Ends.ToIsoDay()} ({(days == 0 ? "today" : $"in {days.Plural("day")}")}). Ask for a new one in time."
        : null;
}

/// <summary>
/// One account's signing certificate on this computer (Q88): a PFX the person supplies, kept in the device secret store
/// (<see cref="IDeviceSecrets"/>: DPAPI for this Windows user, the login Keychain on macOS), one per account. It is never in the database,
/// AppSettings, a backup, the log or a sync. The file's own password is not kept: the key is packed again under a random one.
/// </summary>
public sealed class SigningCertificates(string installationId, IDeviceSecrets secrets, string username)
{
    /// <summary>The largest PFX file taken.</summary>
    public const int MaxFileBytes = 256 * 1024;

    private sealed record Kept(byte[] Pfx, string Password);

    /// <summary>This computer's store for the account, or null when no secret store is open or nobody is signed in.</summary>
    public static SigningCertificates? For(string? username) =>
        DatabaseEncryption.Device is { } device && !string.IsNullOrWhiteSpace(username)
            ? new SigningCertificates(device.InstallationId, device.Secrets, username)
            : null;

    private string Name => $"signing-certificate-{installationId}-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(username.Trim().ToUpperInvariant())))[..24]}";

    /// <summary>True when the account has put a certificate on this computer, also one that can no longer sign.</summary>
    public bool Exists => secrets.Read(Name) is { Length: > 0 };

    /// <summary>Checks the file and keeps the certificate with its key.</summary>
    /// <exception cref="InvalidOperationException">What is wrong with the file, for the person (never the password).</exception>
    public SigningCertificateInfo Save(byte[] pfx, string? password, DateTime now)
    {
        if (pfx.Length is 0 or > MaxFileBytes) throw new InvalidOperationException("This is not a certificate file (PFX or P12).");
        X509Certificate2Collection all;
        try
        {
            all = X509CertificateLoader.LoadPkcs12Collection(pfx, password, Storage | X509KeyStorageFlags.Exportable);
        }
        catch (CryptographicException e)
        {
            LogService.Info("Signing certificate: the file could not be opened (" + e.GetType().Name + ")");
            throw new InvalidOperationException("Could not open the certificate file. Check the password, and that it is a PFX or P12 file.");
        }

        try
        {
            var mine = Signer(all) ?? throw new InvalidOperationException("The file holds no private key, so it can't sign. Export the certificate again with its private key.");
            if (Problem(mine) is { } problem) throw new InvalidOperationException(problem);
            var info = Describe(mine);
            if (now > info.Ends) throw new InvalidOperationException($"This certificate ended on {info.Ends.ToIsoDay()}. Choose one that is still valid.");
            var own = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            var packed = all.Export(X509ContentType.Pfx, own) ?? throw new InvalidOperationException("Could not read the private key of this certificate.");
            secrets.Write(Name, JsonSerializer.SerializeToUtf8Bytes(new Kept(packed, own)));
            return info;
        }
        catch (CryptographicException e)
        {
            LogService.Info("Signing certificate: the key could not be packed (" + e.GetType().Name + ")");
            throw new InvalidOperationException("Could not read the private key of this certificate.");
        }
        finally
        {
            foreach (var certificate in all) certificate.Dispose();
        }
    }

    public void Remove() => secrets.Delete(Name);

    /// <summary>The certificate to show, or null when there is none or it can't be read.</summary>
    public SigningCertificateInfo? Info()
    {
        using var open = Open();
        return open is null ? null : Describe(open.Certificate);
    }

    /// <summary>The certificate with its key and the rest of its chain from the file; null when there is none or it can't be read.</summary>
    public OpenCertificate? Open()
    {
        try
        {
            if (secrets.Read(Name) is not { Length: > 0 } bytes || JsonSerializer.Deserialize<Kept>(bytes) is not { } kept) return null;
            var all = X509CertificateLoader.LoadPkcs12Collection(kept.Pfx, kept.Password, Storage);
            if (Signer(all) is { } mine) return new OpenCertificate(mine, all.Where(c => !ReferenceEquals(c, mine)).ToList());
            foreach (var certificate in all) certificate.Dispose();
            return null;
        }
        catch (Exception e) when (e is CryptographicException or JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            LogService.Warn("Signing certificate: it could not be read (" + e.GetType().Name + ")");
            return null;
        }
    }

    // The key stays in memory where the system can do that; macOS needs a temporary keychain.
    private static X509KeyStorageFlags Storage => OperatingSystem.IsMacOS() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet;

    private static X509Certificate2? Signer(X509Certificate2Collection all) => all.FirstOrDefault(c => c.HasPrivateKey);

    private static string? Problem(X509Certificate2 certificate)
    {
        using var rsa = certificate.GetRSAPublicKey();
        using var ec = certificate.GetECDsaPublicKey();
        if (rsa is null && ec is null) return "Olympus signs with an RSA or ECDSA certificate. This one has another kind of key.";
        if (rsa is { KeySize: < 2048 }) return "The key of this certificate is too short. It needs at least 2048 bits.";
        return certificate.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault() is { } usage
               && (usage.KeyUsages & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation)) == 0
            ? "This certificate may not be used for signatures (its key usage does not allow it)."
            : null;
    }

    private static SigningCertificateInfo Describe(X509Certificate2 certificate) =>
        new(NameOf(certificate, issuer: false), NameOf(certificate, issuer: true), certificate.NotBefore, certificate.NotAfter);

    private static string NameOf(X509Certificate2 certificate, bool issuer) =>
        certificate.GetNameInfo(X509NameType.SimpleName, issuer).NullIfBlank() ?? (issuer ? certificate.Issuer : certificate.Subject);
}

/// <summary>A certificate with its private key, open for one signature.</summary>
public sealed class OpenCertificate(X509Certificate2 certificate, IReadOnlyList<X509Certificate2> others) : IDisposable
{
    public X509Certificate2 Certificate => certificate;

    /// <summary>The other certificates of the file (its issuers), which go into the signature.</summary>
    public IReadOnlyList<X509Certificate2> Others => others;

    public void Dispose()
    {
        certificate.Dispose();
        foreach (var other in others) other.Dispose();
    }
}
