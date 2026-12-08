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
    /// <summary>How far the computer's clock may be from the service's for a resume.</summary>
    public const int MaxClockSkewSeconds = 300;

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

    /// <summary>The text a resume signs: the public key and the computer's time in Unix seconds.</summary>
    public static byte[] Message(string publicKey, long at) => Encoding.UTF8.GetBytes($"olympus-resume\n{publicKey}\n{at}");

    public static string Sign(byte[] privateKey, string publicKey, long at)
    {
        using var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(privateKey, out _);
        return Convert.ToBase64String(key.SignData(Message(publicKey, at), HashAlgorithmName.SHA256));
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

    public static bool Verify(string publicKey, long at, string signature)
    {
        if (!IsValidPublicKey(publicKey) || signature.Length > MaxPublicKeyChars) return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.VerifyData(Message(publicKey, at), Convert.FromBase64String(signature), HashAlgorithmName.SHA256);
        }
        catch (Exception e) when (e is FormatException or CryptographicException)
        {
            return false;
        }
    }
}
