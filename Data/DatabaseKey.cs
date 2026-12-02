using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Olympus_2.Data;

/// <summary>
/// The device key (glossary): the random 256-bit key the installation's database is encrypted with (rev. 2 §4.2, D148).
/// It is made once, at first run or at the upgrade, never derived from a password (several accounts share one database),
/// and kept in this computer's secret store (<see cref="IDeviceSecrets"/>). Its text form for people is the
/// <see cref="ToRecoveryKey">recovery key</see>.
/// </summary>
public sealed class DatabaseKey : IEquatable<DatabaseKey>
{
    /// <summary>Key length in bytes (256 bits).</summary>
    public const int Length = 32;

    // Crockford base 32: no I, L, O or U, so the key reads aloud and copies by hand without mix-ups.
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int ChecksumLength = 2;
    private const int GroupSize = 5;

    private readonly byte[] bytes;

    private DatabaseKey(byte[] bytes) => this.bytes = bytes;

    /// <summary>A new random key.</summary>
    public static DatabaseKey Create() => new(RandomNumberGenerator.GetBytes(Length));

    /// <summary>A key from its 32 bytes (the secret store's form).</summary>
    public static DatabaseKey FromBytes(ReadOnlySpan<byte> value)
    {
        if (value.Length != Length) throw new ArgumentException($"A device key is {Length} bytes.", nameof(value));
        return new DatabaseKey(value.ToArray());
    }

    /// <summary>A copy of the key's bytes, for the secret store.</summary>
    public byte[] ToBytes() => (byte[])bytes.Clone();

    /// <summary>
    /// The key as SQLCipher's raw-key literal (<c>x'…'</c>): used as is, without the key derivation SQLCipher runs for a
    /// passphrase, which would cost about 20 ms on every new connection.
    /// </summary>
    public string ToRawKey() => $"x'{Convert.ToHexString(bytes)}'";

    /// <summary>
    /// The recovery key (glossary): the key and a two-byte checksum in Crockford base 32, in groups of five
    /// ("7K3QD-…", 11 groups). Shown once to an administrator and saved to a file; typing it on another computer opens
    /// this installation's database or backups.
    /// </summary>
    public string ToRecoveryKey()
    {
        var data = bytes.Concat(Checksum(bytes)).ToArray();
        var text = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                text.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0) text.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return string.Join("-", Enumerable.Range(0, (text.Length + GroupSize - 1) / GroupSize)
            .Select(i => text.ToString(i * GroupSize, Math.Min(GroupSize, text.Length - i * GroupSize))));
    }

    /// <summary>
    /// Reads a recovery key as typed or pasted: case, spaces and dashes don't matter, and O, I and L are read as 0, 1
    /// and 1. Returns null with the sentence to show when it is not a recovery key.
    /// </summary>
    public static DatabaseKey? ParseRecoveryKey(string? text, out string? problem)
    {
        problem = null;
        var symbols = new string((text ?? string.Empty).ToUpperInvariant()
            .Where(c => !char.IsWhiteSpace(c) && c != '-')
            .Select(c => c switch { 'O' => '0', 'I' or 'L' => '1', _ => c })
            .ToArray());
        if (symbols.Length == 0) { problem = "Enter the recovery key."; return null; }

        var expected = ((Length + ChecksumLength) * 8 + 4) / 5;
        if (symbols.Length != expected || symbols.Any(c => Alphabet.IndexOf(c) < 0))
        {
            problem = $"A recovery key has {expected} letters and digits in groups of five. Check what you typed.";
            return null;
        }

        var data = new byte[Length + ChecksumLength];
        int buffer = 0, bits = 0, index = 0;
        foreach (var c in symbols)
        {
            buffer = (buffer << 5) | Alphabet.IndexOf(c);
            bits += 5;
            if (bits >= 8 && index < data.Length)
            {
                data[index++] = (byte)(buffer >> (bits - 8));
                bits -= 8;
            }
        }

        var key = data.AsSpan(0, Length);
        if (!Checksum(key).AsSpan().SequenceEqual(data.AsSpan(Length)))
        {
            problem = "That recovery key has a typing mistake in it. Check each group.";
            return null;
        }
        return FromBytes(key);
    }

    private static byte[] Checksum(ReadOnlySpan<byte> key) => SHA256.HashData(key)[..ChecksumLength];

    public bool Equals(DatabaseKey? other) => other is not null && CryptographicOperations.FixedTimeEquals(bytes, other.bytes);

    public override bool Equals(object? obj) => Equals(obj as DatabaseKey);

    public override int GetHashCode() => BitConverter.ToInt32(bytes, 0);

    /// <summary>Never the key: logs and exception messages may print a key by accident.</summary>
    public override string ToString() => "DatabaseKey";
}
