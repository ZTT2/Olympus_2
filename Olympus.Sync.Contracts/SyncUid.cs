using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The <c>Uid</c> of a synced record (design OLY-19 §4.1, §4.5): 32 lowercase hex characters, the format
/// <c>Guid.NewGuid().ToString("N")</c> already gives the image-series tables. Local row IDs never leave an
/// installation; the Uid is the record's name everywhere else.
/// </summary>
public static class SyncUid
{
    /// <summary>Length of a Uid in characters.</summary>
    public const int Length = 32;

    /// <summary>A new random Uid.</summary>
    public static string New() => Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);

    /// <summary>
    /// The Uid of a row every installation creates for itself (the default <c>Admin</c>, a seeded suite, a
    /// modality's test interval…): the first 32 hex characters of SHA-256 of <c>olympus:&lt;table&gt;:&lt;key&gt;</c>.
    /// Two installations that seed the same row compute the same Uid, so the rows are one record.
    /// </summary>
    public static string Deterministic(string table, string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        ArgumentNullException.ThrowIfNull(key);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"olympus:{table}:{key}"));
        return Convert.ToHexString(hash, 0, Length / 2).ToLowerInvariant();
    }

    /// <summary>True for 32 lowercase hex characters.</summary>
    public static bool IsValid(string? uid)
    {
        if (uid is not { Length: Length }) return false;
        foreach (var c in uid)
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f'))) return false;
        return true;
    }
}
