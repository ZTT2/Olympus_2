using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Olympus_2.Services.Sync;

/// <summary>
/// B5.25: the password lock of a sync file. A key is derived from the password with PBKDF2-SHA256 (a random 16-byte salt and
/// <see cref="DefaultIterations"/> rounds, the OWASP 2023 figure), and the content is sealed with AES-256-GCM (a random 12-byte nonce,
/// a 16-byte tag). The header (magic, rounds, salt) is authenticated too, so none of it can be changed without the tag failing.
/// Layout: magic "OLYSYNC1" | rounds (4, big-endian) | salt (16) | nonce (12) | cipher text | tag (16).
/// </summary>
public static class SyncFileCrypto
{
    public const int DefaultIterations = 600_000;
    public const int MinIterations = 100_000;
    public const int MaxIterations = 5_000_000;   // a file can't ask for hours of work
    public const int MinPasswordLength = 8;

    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("OLYSYNC1");
    private const int SaltSize = 16, NonceSize = 12, TagSize = 16, HeaderSize = 8 + 4 + SaltSize;

    /// <summary>Why a password is refused for a new file, or null.</summary>
    public static string? PasswordProblem(string? password) =>
        string.IsNullOrEmpty(password) || password.Length < MinPasswordLength
            ? $"Use a password of at least {MinPasswordLength} characters."
            : null;

    /// <param name="iterations">Only tests lower it, to a value <see cref="Open"/> still accepts when it is at least <see cref="MinIterations"/>.</param>
    public static byte[] Seal(byte[] plain, string password, int iterations = DefaultIterations)
    {
        if (PasswordProblem(password) is { } problem) throw new ArgumentException(problem, nameof(password));
        if (iterations is < MinIterations or > MaxIterations) throw new ArgumentOutOfRangeException(nameof(iterations));
        var output = new byte[HeaderSize + NonceSize + plain.Length + TagSize];
        Magic.CopyTo(output, 0);
        BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(8, 4), iterations);
        RandomNumberGenerator.Fill(output.AsSpan(12, SaltSize));
        RandomNumberGenerator.Fill(output.AsSpan(HeaderSize, NonceSize));
        var key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), output.AsSpan(12, SaltSize).ToArray(), iterations, HashAlgorithmName.SHA256, 32);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(output.AsSpan(HeaderSize, NonceSize), plain, output.AsSpan(HeaderSize + NonceSize, plain.Length),
                output.AsSpan(HeaderSize + NonceSize + plain.Length, TagSize), output.AsSpan(0, HeaderSize));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        return output;
    }

    /// <exception cref="InvalidDataException">The file is not a sync file, or its settings are out of range.</exception>
    /// <exception cref="CryptographicException">The password is wrong or the file was changed.</exception>
    public static byte[] Open(byte[] file, string password)
    {
        if (file.Length < HeaderSize + NonceSize + TagSize || !file.AsSpan(0, 8).SequenceEqual(Magic))
            throw new InvalidDataException("This is not an Olympus sync file.");
        var iterations = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(8, 4));
        if (iterations is < MinIterations or > MaxIterations) throw new InvalidDataException("This sync file has unusable lock settings.");
        var cipherLength = file.Length - HeaderSize - NonceSize - TagSize;
        var key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password ?? string.Empty), file.AsSpan(12, SaltSize).ToArray(), iterations, HashAlgorithmName.SHA256, 32);
        try
        {
            var plain = new byte[cipherLength];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(file.AsSpan(HeaderSize, NonceSize), file.AsSpan(HeaderSize + NonceSize, cipherLength),
                file.AsSpan(HeaderSize + NonceSize + cipherLength, TagSize), plain, file.AsSpan(0, HeaderSize));
            return plain;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
