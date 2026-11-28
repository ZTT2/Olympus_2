using Olympus.Sync.Contracts;
using Olympus.SyncService.Files;

namespace Olympus.SyncService.Tests;

public sealed class HashTests
{
    [Theory]
    [InlineData("..", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789", false)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", true)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\n", false)]
    public void IsValidHash_AcceptsOnlyLowercaseSha256Hex(string? hash, bool expected) =>
        Assert.Equal(expected, BlobStore.IsValidHash(hash));

    [Fact]
    public void PasswordHashing_VerifiesTheAppsHashFormat()
    {
        // Made with the app's PasswordHasher format: salt bytes 0..15, 1,000 iterations, password "correct horse".
        const string appHash = "pbkdf2-sha256$1000$AAECAwQFBgcICQoLDA0ODw==$yRTMTwbMbo9G0VfjobWqerzuuxe7BETNTErBbKKumGQ=";
        Assert.True(PasswordHasher.Verify("correct horse", appHash));
        Assert.False(PasswordHasher.Verify("wrong", appHash));
        Assert.False(PasswordHasher.Verify("correct horse", "plain text"));
        Assert.True(PasswordHasher.Verify("x", PasswordHasher.Hash("x", 1000)));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(0)]
    [InlineData(10_000_001)]
    public void Hash_RefusesAnIterationCountThatVerifyWouldRejectAsCorrupt(int iterations) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PasswordHasher.Hash("x", iterations));
}
