using System.Security.Cryptography;
using System.Text;
using Olympus_2.Services.Sync;

namespace Olympus_2.Tests.Records;

/// <summary>B5.25: the password lock of a sync file (PBKDF2-SHA256, AES-256-GCM).</summary>
public class SyncFileCryptoTests
{
    private const int Fast = SyncFileCrypto.MinIterations;

    [Fact]
    public void A_file_opens_with_its_password_and_hides_its_content()
    {
        var plain = Encoding.UTF8.GetBytes("""{"hello":"north clinic CT-1"}""");
        var file = SyncFileCrypto.Seal(plain, "correct horse", Fast);

        Assert.DoesNotContain("north clinic", Encoding.UTF8.GetString(file));
        Assert.Equal(plain, SyncFileCrypto.Open(file, "correct horse"));
    }

    [Fact]
    public void The_same_content_never_seals_to_the_same_bytes()
    {
        var plain = new byte[] { 1, 2, 3 };
        Assert.NotEqual(SyncFileCrypto.Seal(plain, "correct horse", Fast), SyncFileCrypto.Seal(plain, "correct horse", Fast));
    }

    [Fact]
    public void A_wrong_password_is_refused()
    {
        var file = SyncFileCrypto.Seal([1, 2, 3], "correct horse", Fast);
        Assert.ThrowsAny<CryptographicException>(() => SyncFileCrypto.Open(file, "wrong horse"));
    }

    [Theory]
    [InlineData(5)]     // magic
    [InlineData(10)]    // rounds
    [InlineData(14)]    // salt
    [InlineData(30)]    // nonce
    [InlineData(37)]    // cipher text
    [InlineData(-1)]    // tag
    public void Any_changed_byte_is_refused(int position)
    {
        var file = SyncFileCrypto.Seal(Encoding.UTF8.GetBytes("a sync file of some length"), "correct horse", Fast);
        file[position < 0 ? file.Length + position : position] ^= 0x01;
        Assert.ThrowsAny<Exception>(() => SyncFileCrypto.Open(file, "correct horse"));
    }

    [Fact]
    public void A_file_cannot_ask_for_a_cheap_or_a_crushing_number_of_rounds()
    {
        var file = SyncFileCrypto.Seal([1], "correct horse", Fast);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(8, 4), 1);
        Assert.Throws<InvalidDataException>(() => SyncFileCrypto.Open(file, "correct horse"));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(8, 4), int.MaxValue);
        Assert.Throws<InvalidDataException>(() => SyncFileCrypto.Open(file, "correct horse"));
        Assert.Throws<InvalidDataException>(() => SyncFileCrypto.Open([1, 2, 3], "x"));
    }

    [Fact]
    public void A_short_password_is_refused_and_the_default_cost_is_high()
    {
        Assert.NotNull(SyncFileCrypto.PasswordProblem("short"));
        Assert.Throws<ArgumentException>(() => SyncFileCrypto.Seal([1], "short", Fast));
        Assert.True(SyncFileCrypto.DefaultIterations >= 600_000);
    }
}
