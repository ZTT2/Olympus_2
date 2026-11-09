using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Tests;

public sealed class FileTests : IDisposable
{
    private readonly ServiceFixture _s = new(settings => settings["Sync:MaxBlobBytes"] = "1000");

    public void Dispose() => _s.Dispose();

    private static (byte[] Bytes, string Hash) Content(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return (bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    private Task<HttpResponseMessage> PutAsync(Session session, string hash, byte[] bytes) =>
        _s.SendAsync(HttpMethod.Put, "/files/" + hash, session, new ByteArrayContent(bytes));

    private async Task<string[]> MissingAsync(Session session, params string[] hashes)
    {
        var response = await _s.SendAsync(HttpMethod.Post, "/files/check", session, JsonContent.Create(new { hashes }));
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("missing").EnumerateArray().Select(e => e.GetString()!).ToArray();
    }

    [Fact]
    public async Task Upload_ThenCheck_ThenDownload_RoundTrips()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var (bytes, hash) = Content("image data");

        Assert.Equal(new[] { hash }, await MissingAsync(session, hash));
        Assert.Equal(HttpStatusCode.Created, (await PutAsync(session, hash, bytes)).StatusCode);
        Assert.Empty(await MissingAsync(session, hash));

        var download = await _s.GetAsync("/files/" + hash, session);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Upload_StoresTheFileUnderItsHashPath_AndASecondUploadChangesNothing()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var (bytes, hash) = Content("same content");

        await PutAsync(session, hash, bytes);
        var path = Path.Combine(_s.Folder, "blobs", hash[..2], hash.Substring(2, 2), hash);
        Assert.True(File.Exists(path));
        var written = File.GetLastWriteTimeUtc(path);

        Assert.Equal(HttpStatusCode.OK, (await PutAsync(session, hash, bytes)).StatusCode);
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(Path.Combine(_s.Folder, "blobs"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Upload_WithTheWrongHash_IsRefused_AndLeavesNothingBehind()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var (_, claimed) = Content("what I said");

        var response = await PutAsync(session, claimed, Encoding.UTF8.GetBytes("what I sent"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("hash_mismatch", await _s.ErrorOf(response));
        Assert.Equal(new[] { claimed }, await MissingAsync(session, claimed));
        Assert.Empty(Directory.GetFiles(Path.Combine(_s.Folder, "blobs"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Upload_AboveTheLimit_IsRefused_AndLeavesNothingBehind()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var (bytes, hash) = Content(new string('x', 1500));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await PutAsync(session, hash, bytes)).StatusCode);
        Assert.Empty(Directory.GetFiles(Path.Combine(_s.Folder, "blobs"), "*", SearchOption.AllDirectories));
    }

    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    [Fact]
    public async Task Upload_AboveTheLimit_WithoutAContentLength_IsRefused_AndLeavesNothingBehind()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var (bytes, hash) = Content(new string('x', 1500));

        var response = await _s.SendAsync(HttpMethod.Put, "/files/" + hash, session, new StreamContent(new ForwardOnlyStream(bytes)));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Empty(Directory.GetFiles(Path.Combine(_s.Folder, "blobs"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Check_RefusesMoreThanTenThousandHashes()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var hash = Content("one").Hash;

        var allowed = await _s.SendAsync(HttpMethod.Post, "/files/check", session, JsonContent.Create(new { hashes = Enumerable.Repeat(hash, 10_000).ToArray() }));
        var tooMany = await _s.SendAsync(HttpMethod.Post, "/files/check", session, JsonContent.Create(new { hashes = Enumerable.Repeat(hash, 10_001).ToArray() }));

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
    }

    [Theory]
    [InlineData("ABCDEF")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123x")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]
    public async Task BadHashes_AreRefusedBeforeTouchingTheDisk(string hash)
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");

        Assert.Equal(HttpStatusCode.BadRequest, (await _s.GetAsync("/files/" + hash, session)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutAsync(session, hash, new byte[] { 1 })).StatusCode);
    }

    [Fact]
    public async Task Check_RefusesBadHashes()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var response = await _s.SendAsync(HttpMethod.Post, "/files/check", session, JsonContent.Create(new { hashes = new[] { "../x" } }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ClientAccount_CannotUploadCheckOrDownload()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        _s.AddAccount("client", AccessLevel.Client);
        var staff = await _s.SignInAsync("phys");
        var client = await _s.SignInAsync("client");
        var (bytes, hash) = Content("site A file");
        await PutAsync(staff, hash, bytes);

        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(client, hash, bytes)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await _s.SendAsync(HttpMethod.Post, "/files/check", client, JsonContent.Create(new { hashes = new[] { hash } }))).StatusCode);
        // A stored file and a missing one look the same to a client.
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync("/files/" + hash, client)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync("/files/" + Content("not there").Hash, client)).StatusCode);
    }

    [Fact]
    public async Task Files_NeedASignedInAccount()
    {
        var (bytes, hash) = Content("anything");
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.SendAsync(HttpMethod.Put, "/files/" + hash, null, new ByteArrayContent(bytes))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/files/" + hash, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _s.SendAsync(HttpMethod.Post, "/files/check", null, JsonContent.Create(new { hashes = new[] { hash } }))).StatusCode);
    }

    [Fact]
    public async Task Download_OfAMissingFile_IsNotFound()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync("/files/" + Content("nothing").Hash, session)).StatusCode);
    }
}
