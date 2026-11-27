using System.Security.Cryptography;
using System.Text;

namespace Olympus.SyncService.Accounts;

/// <summary>
/// The server's secret for refresh-token chains (finding M09-5). Every refresh derives the next refresh token from the
/// one presented, <c>R(k+1) = HMAC-SHA256(key, R(k))</c>, and only the hash of the newest token is stored. A presented
/// token that matches nothing but whose successor matches a stored hash is therefore the token the last refresh replaced
/// (a reuse), while a made-up token matches nothing. The key is 32 random bytes in a file in the data folder, created on
/// first run (owner-only mode on Unix; on Windows the data folder's own access rights apply, so keep that folder private).
/// If the file is lost a new one is made: tokens issued before still refresh, but their replays are no longer detected.
/// </summary>
public sealed class RefreshKey
{
    private const int KeyBytes = 32;
    private readonly byte[] _key;

    public RefreshKey(string path) => _key = LoadOrCreate(path);

    /// <summary>The refresh token that follows <paramref name="token"/>, in the same URL-safe form as every other token.</summary>
    public string Next(string token) =>
        Convert.ToBase64String(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(token))).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static byte[] LoadOrCreate(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (File.Exists(path) && File.ReadAllBytes(path) is { Length: KeyBytes } existing) return existing;

            var created = RandomNumberGenerator.GetBytes(KeyBytes);
            try
            {
                var options = new FileStreamOptions { Mode = File.Exists(path) ? FileMode.Truncate : FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
                if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using var stream = new FileStream(path, options);
                stream.Write(created);
                return created;
            }
            catch (IOException) when (attempt < 2)
            {
                // Another process created it first; read theirs on the next pass.
            }
        }

        throw new IOException("Could not create the refresh key file " + path);
    }
}
