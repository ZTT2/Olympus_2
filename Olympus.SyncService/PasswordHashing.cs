using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Olympus.SyncService;

/// <summary>
/// Verifies and creates the same PBKDF2 hashes as the desktop app's <c>PasswordHasher</c>:
/// <c>pbkdf2-sha256$&lt;iterations&gt;$&lt;salt&gt;$&lt;hash&gt;</c> (Base64). Temporary copy: Stage 1b moves the app's class
/// into <c>Olympus.Sync.Contracts</c> (design §10.1) and this file is then deleted.
/// </summary>
public static class PasswordHashing
{
    public const string Prefix = "pbkdf2-sha256$";
    public const int DefaultIterations = 600_000;

    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const int MinIterations = 1_000;
    private const int MaxIterations = 10_000_000;

    public static string Hash(string password, int iterations)
    {
        ArgumentNullException.ThrowIfNull(password);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Derive(password, salt, iterations, HashSize);
        return string.Concat(Prefix, iterations.ToString(CultureInfo.InvariantCulture), "$",
            Convert.ToBase64String(salt), "$", Convert.ToBase64String(hash));
    }

    public static bool Verify(string? password, string? stored)
    {
        if (password is null || !TryParse(stored, out var iterations, out var salt, out var expected)) return false;
        return CryptographicOperations.FixedTimeEquals(Derive(password, salt, iterations, expected.Length), expected);
    }

    private static byte[] Derive(string password, byte[] salt, int iterations, int length) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, length);

    private static bool TryParse(string? stored, out int iterations, out byte[] salt, out byte[] hash)
    {
        iterations = 0;
        salt = hash = Array.Empty<byte>();
        if (stored is null || !stored.StartsWith(Prefix, StringComparison.Ordinal)) return false;

        var parts = stored.Substring(Prefix.Length).Split('$');
        if (parts.Length != 3
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out iterations)
            || iterations is < MinIterations or > MaxIterations)
            return false;

        try
        {
            salt = Convert.FromBase64String(parts[1]);
            hash = Convert.FromBase64String(parts[2]);
        }
        catch (FormatException)
        {
            return false;
        }

        return salt.Length >= 8 && hash.Length >= 16;
    }
}
