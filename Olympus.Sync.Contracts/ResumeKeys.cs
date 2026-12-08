using System.Security.Cryptography;
using System.Text;

namespace Olympus.Sync.Contracts;

/// <summary>
/// A computer's resume key for resuming after a service restore (D299). At sign-in the computer makes an ECDSA P-256 key
/// pair, keeps the private half in its device secret store beside the refresh token, and sends the public half
/// (SubjectPublicKeyInfo, base64). After a restore it signs <see cref="Message"/> with the private half to get a new refresh
/// chain without a password (<c>/auth/resume</c>). Both sides use this class, so the signed text can't drift.
/// </summary>
public static class ResumeKeys
{
    /// <summary>How long a resume challenge's nonce stays usable.</summary>
    public const int ChallengeSeconds = 300;

    private const int MaxPublicKeyChars = 512;

    /// <summary>A new key pair: the public half to send, the private half (PKCS#8) to keep secret.</summary>
    public static (string PublicKey, byte[] PrivateKey) Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()), key.ExportPkcs8PrivateKey());
    }

    /// <summary>The public half of a stored private key.</summary>
    public static string PublicKeyOf(byte[] privateKey)
    {
        using var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(privateKey, out _);
        return Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
    }

    /// <summary>
    /// The text a resume signs: the public key, the service's identity, its restore marker and a one-time nonce from
    /// <c>/auth/resume/challenge</c>. A signature therefore works once, on one service, after one restore.
    /// </summary>
    public static byte[] Message(string publicKey, string serviceId, string restoreId, string nonce) =>
        Encoding.UTF8.GetBytes($"olympus-resume-2\n{publicKey}\n{serviceId}\n{restoreId}\n{nonce}");

    /// <summary>
    /// The text a sign-in signs to prove it holds the private half of the key it registers (proof of possession), so
    /// nobody can register another computer's public key under their own account.
    /// </summary>
    public static byte[] RegistrationMessage(string publicKey, string username) =>
        Encoding.UTF8.GetBytes($"olympus-resume-key\n{publicKey}\n{username.Trim().ToLowerInvariant()}");

    public static string Sign(byte[] privateKey, byte[] message)
    {
        using var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(privateKey, out _);
        return Convert.ToBase64String(key.SignData(message, HashAlgorithmName.SHA256));
    }

    /// <summary>True for an ECDSA P-256 public key in the form <see cref="Create"/> gives.</summary>
    public static bool IsValidPublicKey(string? publicKey)
    {
        if (publicKey is null || publicKey.Length > MaxPublicKeyChars) return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.ExportParameters(false).Curve.Oid.Value == ECCurve.NamedCurves.nistP256.Oid.Value;
        }
        catch (Exception e) when (e is FormatException or CryptographicException)
        {
            return false;
        }
    }

    public static bool Verify(string publicKey, byte[] message, string signature)
    {
        if (!IsValidPublicKey(publicKey) || signature.Length > MaxPublicKeyChars) return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.VerifyData(message, Convert.FromBase64String(signature), HashAlgorithmName.SHA256);
        }
        catch (Exception e) when (e is FormatException or CryptographicException)
        {
            return false;
        }
    }
}
