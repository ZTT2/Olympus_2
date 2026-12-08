using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// Encryption of the asset copies that leave the asset folder (D300): the assets ZIP beside each database backup and the
/// asset backup. Each file is sealed with AES-256-GCM under the installation's <b>asset key</b>, a random key kept in the
/// database (<c>AppSettings</c> key <see cref="KeyringSetting"/>, local only, never synced), so it is as safe as the
/// database itself (SQLCipher, device key) and travels with every database backup: a computer that restores this
/// installation's database backup, with its recovery key if it is another computer, can open the asset copies too. Every
/// key the installation has used stays in the keyring, and a restore keeps the keys of the database it replaces, so a
/// restore of an older backup can still open newer asset copies. The asset folder's own files stay plain (owner decision of
/// 8 Dec 2026): BitLocker or FileVault covers them, and Admin › Backups warns when the drive has neither.
/// <para>Sealed form: <c>OLYA1</c>, the key id (4 bytes), nonce (12), tag (16), cipher text.</para>
/// </summary>
public static class AssetEncryption
{
    /// <summary>The local <c>AppSettings</c> key that holds the keyring (not in the sync catalogue's synced keys).</summary>
    public const string KeyringSetting = "AssetEncryptionKeys";

    /// <summary>The file-name ending of an encrypted copy in the asset backup.</summary>
    public const string EncryptedSuffix = ".olyenc";

    private static ReadOnlySpan<byte> Magic => "OLYA1"u8;
    private const int IdLength = 4, NonceLength = 12, TagLength = 16, KeyLength = 32;
    private static readonly int HeaderLength = Magic.Length + IdLength + NonceLength + TagLength;

    /// <summary>How many bytes sealing adds to a file.</summary>
    public static int Overhead => HeaderLength;

    /// <summary>True when the bytes start like a sealed file.</summary>
    public static bool IsSealed(ReadOnlySpan<byte> data) => data.Length >= HeaderLength && data[..Magic.Length].SequenceEqual(Magic);

    /// <summary>Seals <paramref name="plain"/> with the newest key of <paramref name="keyring"/>.</summary>
    public static byte[] Seal(Keyring keyring, ReadOnlySpan<byte> plain)
    {
        var key = keyring.Newest;
        var output = new byte[HeaderLength + plain.Length];
        var span = output.AsSpan();
        Magic.CopyTo(span);
        IdOf(key).CopyTo(span[Magic.Length..]);
        var nonce = span.Slice(Magic.Length + IdLength, NonceLength);
        RandomNumberGenerator.Fill(nonce);
        var tag = span.Slice(Magic.Length + IdLength + NonceLength, TagLength);
        using var aes = new AesGcm(key, TagLength);
        aes.Encrypt(nonce, plain, span[HeaderLength..], tag, span[..(Magic.Length + IdLength)]);
        return output;
    }

    /// <summary>Opens a sealed file with whichever key of <paramref name="keyring"/> sealed it.</summary>
    /// <exception cref="InvalidDataException">Not a sealed file, sealed by a key this keyring doesn't hold, or changed since.</exception>
    public static byte[] Open(Keyring keyring, ReadOnlySpan<byte> sealedData)
    {
        if (!IsSealed(sealedData)) throw new InvalidDataException("This file is not an encrypted Olympus asset.");
        var id = sealedData.Slice(Magic.Length, IdLength).ToArray();
        var key = keyring.Keys.FirstOrDefault(k => IdOf(k).AsSpan().SequenceEqual(id))
                  ?? throw new InvalidDataException("This file was encrypted by another Olympus installation; restore that installation's database backup first.");
        var plain = new byte[sealedData.Length - HeaderLength];
        try
        {
            using var aes = new AesGcm(key, TagLength);
            aes.Decrypt(sealedData.Slice(Magic.Length + IdLength, NonceLength), sealedData[HeaderLength..],
                sealedData.Slice(Magic.Length + IdLength + NonceLength, TagLength), plain, sealedData[..(Magic.Length + IdLength)]);
        }
        catch (AuthenticationTagMismatchException e)
        {
            throw new InvalidDataException("This encrypted file is damaged or was changed.", e);
        }

        return plain;
    }

    private static byte[] IdOf(byte[] key) => SHA256.HashData(key)[..IdLength];

    // ------------------------------------------------------------------ the keyring

    /// <summary>The installation's asset keys, newest last.</summary>
    public sealed class Keyring
    {
        internal Keyring(IReadOnlyList<byte[]> keys) => Keys = keys;

        public IReadOnlyList<byte[]> Keys { get; }

        public byte[] Newest => Keys[^1];

        internal string ToText() => string.Join(";", Keys.Select(Convert.ToBase64String));

        internal static Keyring? Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var keys = new List<byte[]>();
            foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try
                {
                    var key = Convert.FromBase64String(part);
                    if (key.Length == KeyLength) keys.Add(key);
                }
                catch (FormatException)
                {
                    // a damaged entry is skipped; the others still open their files
                }
            }

            return keys.Count == 0 ? null : new Keyring(keys);
        }

        /// <summary>This keyring with the keys of <paramref name="other"/> it lacks added before its own (its newest stays newest).</summary>
        internal Keyring With(Keyring? other)
        {
            if (other is null) return this;
            var missing = other.Keys.Where(k => !Keys.Any(own => own.AsSpan().SequenceEqual(k))).ToList();
            return missing.Count == 0 ? this : new Keyring(missing.Concat(Keys).ToList());
        }
    }

    /// <summary>The keyring of the database Olympus uses, made (one new key) the first time it is needed.</summary>
    public static Keyring Current()
    {
        using var connection = Db.Open();
        EnsureTable(connection);
        using var transaction = Db.BeginWrite(connection);
        var keyring = Keyring.Parse(AppSettings.Get(transaction, KeyringSetting));
        if (keyring is null)
        {
            keyring = new Keyring(new[] { RandomNumberGenerator.GetBytes(KeyLength) });
            AppSettings.Set(transaction, KeyringSetting, keyring.ToText());
            LogService.Info("Asset encryption: a new asset key was made");
        }

        transaction.Commit();
        return keyring;
    }

    // The settings table exists once the suite steps of the schema have run (always, in the app); a test database may lack it.
    // Its Uid column is the one SyncStore adds.
    private static void EnsureTable(SqliteConnection connection)
    {
        Db.Execute(connection, AppSettings.TableSql);
        if (!Db.HasColumn(connection, "AppSettings", "Uid")) Db.Execute(connection, "ALTER TABLE AppSettings ADD COLUMN Uid TEXT");
    }

    /// <summary>The keyring stored in the database Olympus uses, or null when it has none yet (no new key is made).</summary>
    public static Keyring? Stored()
    {
        try
        {
            return Keyring.Parse(AppSettings.Get(KeyringSetting));
        }
        catch (SqliteException e)
        {
            LogService.Warn("Could not read the asset keys", e);
            return null;
        }
    }

    /// <summary>
    /// After a database restore: adds the keys of the database it replaced (<paramref name="before"/>) to the restored one, so
    /// asset copies sealed since the restored backup was taken still open.
    /// </summary>
    public static void KeepKeys(Keyring? before)
    {
        if (before is null) return;
        using var connection = Db.Open();
        EnsureTable(connection);
        using var transaction = Db.BeginWrite(connection);
        var restored = Keyring.Parse(AppSettings.Get(transaction, KeyringSetting));
        var merged = restored?.With(before) ?? before;
        AppSettings.Set(transaction, KeyringSetting, merged.ToText());
        transaction.Commit();
    }
}
