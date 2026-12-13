using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Olympus.Sync.Contracts;

/// <summary>
/// Salted, slow password hashes for the Users table: PBKDF2 with HMAC-SHA256 (built into .NET, no packages).
/// <para>
/// Stored as <c>pbkdf2-sha256$&lt;iterations&gt;$&lt;salt&gt;$&lt;hash&gt;</c> (salt and hash in Base64). Each value carries
/// its own iteration count, so the work factor can be raised later and older hashes still verify (they are
/// re-hashed at the next successful sign-in). Passwords themselves are never stored or logged.
/// </para>
/// </summary>
public static class PasswordHasher
{
    public const string Prefix = "pbkdf2-sha256$";

    /// <summary>The sync service's shortest password (set-up and password change); the app checks it before it sends one.</summary>
    public const int MinSyncPasswordLength = 8;

    /// <summary>OWASP's recommended work factor for PBKDF2-HMAC-SHA256.</summary>
    public const int DefaultIterations = 600_000;

    private const int SaltSize = 16;
    private const int HashSize = 32;

    // Values outside this range are treated as corrupt rather than run (a huge count would hang sign-in).
    private const int MinIterations = 1_000;
    private const int MaxIterations = 10_000_000;

    /// <summary>
    /// A stored value that no password matches: hash-shaped (so <see cref="IsHash"/> is true and a start-up upgrade of
    /// plain-text passwords leaves it alone), with a zero salt and a zero hash that PBKDF2 does not produce in practice.
    /// It has the <see cref="DefaultIterations"/> work factor, so checking a password against it takes as long as against a
    /// real hash (no timing tells a pulled account apart) and it never needs a rehash. The sync applier writes it as the
    /// local password of an account pulled to an installation, because password hashes never sync (Q20): signing in there
    /// needs the server.
    /// </summary>
    public const string Unusable = Prefix + "600000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";

    /// <summary>Work factor for new hashes. The test suite lowers it to keep tests fast.</summary>
    public static int Iterations { get; set; } = DefaultIterations;

    /// <summary>A new salted hash of <paramref name="password"/> with the current <see cref="Iterations"/>.</summary>
    public static string Hash(string password) => Hash(password, Iterations);

    /// <summary>A new salted hash of <paramref name="password"/> with an explicit work factor (the sync service sets its own).</summary>
    public static string Hash(string password, int iterations)
    {
        ArgumentNullException.ThrowIfNull(password);
        // A count that Verify would reject as corrupt would make every hash made with it unverifiable.
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, MinIterations);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(iterations, MaxIterations);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Derive(password, salt, iterations, HashSize);
        return string.Concat(Prefix, iterations.ToString(CultureInfo.InvariantCulture), "$",
            Convert.ToBase64String(salt), "$", Convert.ToBase64String(hash));
    }

    /// <summary>True when the stored value is a hash made by this class (not an old plain-text password).</summary>
    public static bool IsHash(string? stored) => TryParse(stored, out _, out _, out _);

    /// <summary>Checks a password against a stored hash in constant time. Plain-text values never match.</summary>
    public static bool Verify(string? password, string? stored)
    {
        if (password is null || !TryParse(stored, out var iterations, out var salt, out var expected)) return false;
        var actual = Derive(password, salt, iterations, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>True when the hash was made with a lower work factor than new hashes use.</summary>
    public static bool NeedsRehash(string? stored) =>
        !TryParse(stored, out var iterations, out _, out _) || iterations < Iterations;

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
