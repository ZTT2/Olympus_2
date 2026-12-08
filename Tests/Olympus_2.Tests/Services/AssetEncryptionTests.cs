using System.Security.Cryptography;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Services;

/// <summary>Sealed asset copies and the drive check on Admin › Backups (D300).</summary>
public class AssetEncryptionTests
{
    private static AssetEncryption.Keyring NewKeyring() =>
        AssetEncryption.Keyring.Parse(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)))!;

    [Fact]
    public void A_sealed_file_opens_to_the_same_bytes_and_hides_them()
    {
        var keyring = NewKeyring();
        var plain = "a verification photo of the console"u8.ToArray();

        var sealedData = AssetEncryption.Seal(keyring, plain, "photos/a.jpg");

        Assert.True(AssetEncryption.IsSealed(sealedData));
        Assert.False(AssetEncryption.IsFirstForm(sealedData));
        Assert.Equal(plain.Length + AssetEncryption.Overhead, sealedData.Length);
        Assert.Equal(-1, sealedData.AsSpan().IndexOf("verification"u8));
        Assert.Equal(plain, AssetEncryption.Open(keyring, sealedData, "photos/a.jpg"));
        Assert.NotEqual(sealedData, AssetEncryption.Seal(keyring, plain, "photos/a.jpg"));   // a fresh nonce every time
    }

    [Fact]
    public void A_changed_file_another_installations_file_or_a_plain_file_is_refused()
    {
        var keyring = NewKeyring();
        var sealedData = AssetEncryption.Seal(keyring, "photo"u8, "a");
        var changed = (byte[])sealedData.Clone();
        changed[^1] ^= 1;

        Assert.Throws<InvalidDataException>(() => AssetEncryption.Open(keyring, changed, "a"));
        Assert.Throws<InvalidDataException>(() => AssetEncryption.Open(NewKeyring(), sealedData, "a"));
        Assert.Throws<InvalidDataException>(() => AssetEncryption.Open(keyring, "plain photo bytes, not sealed"u8, "a"));
    }

    [Fact]
    public void A_sealed_file_moved_to_another_place_is_refused()
    {
        var keyring = NewKeyring();
        var photo = AssetEncryption.Seal(keyring, "photo of room 1"u8, AssetEncryption.PathContext(@"Photos\Room1.jpg"));

        Assert.Equal("photo of room 1"u8.ToArray(), AssetEncryption.Open(keyring, photo, AssetEncryption.PathContext("photos/room1.JPG")));
        Assert.Throws<InvalidDataException>(() => AssetEncryption.Open(keyring, photo, AssetEncryption.PathContext("Photos/Room2.jpg")));
    }

    [Fact]
    public void A_file_sealed_in_the_first_form_still_opens_wherever_it_is()
    {
        var keyring = NewKeyring();
        var firstForm = SealFirstForm(keyring.Newest, "an older sealed copy"u8.ToArray());

        Assert.True(AssetEncryption.IsSealed(firstForm));
        Assert.True(AssetEncryption.IsFirstForm(firstForm));
        Assert.Equal("an older sealed copy"u8.ToArray(), AssetEncryption.Open(keyring, firstForm, "any/place.jpg"));
    }

    /// <summary>The 2.53.1 form: OLYA1, key id, nonce, tag, cipher text; only the magic and key id are associated data.</summary>
    private static byte[] SealFirstForm(byte[] key, byte[] plain)
    {
        var output = new byte[AssetEncryption.Overhead + plain.Length];
        "OLYA1"u8.CopyTo(output);
        SHA256.HashData(key).AsSpan(0, 4).CopyTo(output.AsSpan(5));
        var nonce = output.AsSpan(9, 12);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, plain, output.AsSpan(AssetEncryption.Overhead), output.AsSpan(21, 16), output.AsSpan(0, 9));
        return output;
    }

    [Fact]
    public void The_key_is_made_once_and_kept_in_the_database()
    {
        using var db = TestDatabase.Create();
        Assert.Null(AssetEncryption.Stored());

        var first = AssetEncryption.Current();

        Assert.Single(first.Keys);
        Assert.Equal(first.Newest, AssetEncryption.Current().Newest);
        Assert.Equal(first.Newest, AssetEncryption.Stored()!.Newest);
    }

    [Fact]
    public void A_database_restore_keeps_the_keys_of_the_database_it_replaced()
    {
        using var db = TestDatabase.Create();
        var before = AssetEncryption.Current();
        var sealedSinceTheBackup = AssetEncryption.Seal(before, "photo taken after the backup"u8, "p.jpg");
        // The restored database holds a different key (as a backup from before the key was made, then used, would).
        var restored = NewKeyring();
        using (var connection = Db.Open())
            AppSettings.Set(connection, AssetEncryption.KeyringSetting, restored.ToText());

        AssetEncryption.KeepKeys(before);

        var keys = AssetEncryption.Stored()!;
        Assert.Equal(2, keys.Keys.Count);
        Assert.Equal(restored.Newest, keys.Newest);
        Assert.Equal("photo taken after the backup"u8.ToArray(), AssetEncryption.Open(keys, sealedSinceTheBackup, "p.jpg"));

        AssetEncryption.KeepKeys(before);
        Assert.Equal(2, AssetEncryption.Stored()!.Keys.Count);   // merging again adds nothing
    }

    [Theory]
    [InlineData(1, DriveEncryption.On)]
    [InlineData(3, DriveEncryption.On)]
    [InlineData(6, DriveEncryption.On)]
    [InlineData(2, DriveEncryption.Off)]
    [InlineData(4, DriveEncryption.Off)]
    [InlineData(5, DriveEncryption.Off)]
    [InlineData(0, DriveEncryption.Unknown)]
    public void BitLocker_values_are_read(int value, DriveEncryption expected) =>
        Assert.Equal(expected, DriveEncryptionCheck.FromBitLockerValue(value));

    [Theory]
    [InlineData("FileVault is On.\n", DriveEncryption.On)]
    [InlineData("FileVault is Off.\n", DriveEncryption.Off)]
    [InlineData("", DriveEncryption.Unknown)]
    public void FileVault_status_is_read(string output, DriveEncryption expected) =>
        Assert.Equal(expected, DriveEncryptionCheck.FromFileVaultStatus(output));
}
