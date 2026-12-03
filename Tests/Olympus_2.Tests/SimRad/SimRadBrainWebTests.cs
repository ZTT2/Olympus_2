using System.Net;
using System.Security.Cryptography;
using System.Text;
using Olympus.Simulation.Physics.Mr;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>Sim Rad MR's brain (D183): BrainWeb subject 04's tissue files, downloaded from BrainWeb on first use and SHA-256 checked.</summary>
public sealed class SimRadBrainWebTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-simrad-brainweb-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private sealed class Server(IReadOnlyDictionary<string, byte[]> bodies) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests) Requests.Add(request.RequestUri!);
            return Task.FromResult(bodies.TryGetValue(request.RequestUri!.Query, out byte[]? body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private static SimRadPhantomFile FileFor(string tissueClass, byte[] body) =>
        new("t-" + tissueClass, 1, BrainWebModel.FileName("04", tissueClass), Convert.ToHexStringLower(SHA256.HashData(body)), body.Length,
            SimRadBrainWeb.UrlOf("subject04_" + tissueClass), "test");

    [Fact]
    public void Every_brainweb_class_of_subject_04_comes_from_brainweb_itself()
    {
        Assert.Equal(BrainWebModel.Classes.Select(c => BrainWebModel.FileName("04", c.Class)).Order(),
            SimRadBrainWeb.SubjectFiles.Select(f => f.FileName).Order());
        foreach (SimRadPhantomFile f in SimRadBrainWeb.SubjectFiles)
        {
            Assert.Equal("brainweb.bic.mni.mcgill.ca", f.Url.Host);
            Assert.Equal(Uri.UriSchemeHttps, f.Url.Scheme);
            Assert.Contains("do_download_alias=" + f.FileName[..^".rawb.gz".Length] + "&", f.Url.Query, StringComparison.Ordinal);
            Assert.Contains("format_value=raw_short&zip_value=gnuzip", f.Url.Query, StringComparison.Ordinal);
            Assert.Equal(64, f.Sha256.Length);
        }
    }

    [Fact]
    public async Task Missing_files_are_downloaded_and_checked()
    {
        byte[] a = Encoding.ASCII.GetBytes("grey"), b = Encoding.ASCII.GetBytes("white");
        SimRadPhantomFile[] files = [FileFor("gry", a), FileFor("wht", b)];
        var server = new Server(new Dictionary<string, byte[]> { [files[0].Url.Query] = a, [files[1].Url.Query] = b });
        var brain = new SimRadBrainWeb(_root, files, server);

        Assert.Equal(2, brain.Missing().Count);
        Assert.Null(brain.LoadOrStartDownload(TestContext.Current.CancellationToken)); // not here: no model, the download starts
        Assert.Null(await brain.StartDownload());

        Assert.Empty(brain.Missing());
        Assert.Equal(a, File.ReadAllBytes(Path.Combine(_root, files[0].FileName)));
        Assert.All(server.Requests, u => Assert.Equal("brainweb.bic.mni.mcgill.ca", u.Host));
    }

    [Fact]
    public async Task A_download_that_does_not_match_is_not_kept()
    {
        byte[] good = Encoding.ASCII.GetBytes("grey");
        SimRadPhantomFile file = FileFor("gry", good);
        var server = new Server(new Dictionary<string, byte[]> { [file.Url.Query] = Encoding.ASCII.GetBytes("gray") });
        var brain = new SimRadBrainWeb(_root, [file], server);

        string? error = await brain.DownloadAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(error);
        Assert.StartsWith(file.FileName, error, StringComparison.Ordinal);
        Assert.Single(brain.Missing());
        Assert.False(File.Exists(Path.Combine(_root, file.FileName)));
    }

    [Fact]
    public void A_damaged_file_counts_as_missing()
    {
        byte[] good = Encoding.ASCII.GetBytes("grey");
        SimRadPhantomFile file = FileFor("gry", good);
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(Path.Combine(_root, file.FileName), Encoding.ASCII.GetBytes("gray"));

        Assert.Single(new SimRadBrainWeb(_root, [file]).Missing());
        File.WriteAllBytes(Path.Combine(_root, file.FileName), good);
        Assert.Empty(new SimRadBrainWeb(_root, [file]).Missing());
    }
}
