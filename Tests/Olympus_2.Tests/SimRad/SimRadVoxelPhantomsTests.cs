using System.Net;
using System.Security.Cryptography;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>Sim Rad's voxel phantoms (D178): found, downloaded on first use and SHA-256 checked; heads image on them when here.</summary>
public sealed class SimRadVoxelPhantomsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-simrad-ovox-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private static CtVoxelVolume Tiny(string key = "tiny-head", int version = 1)
    {
        var hu = new short[4 * 4 * 3];
        Array.Fill(hu, (short)40);
        return new CtVoxelVolume(key, version, 4, 4, 3, 1, 1, 1, new Vec3(-1.5, -1.5, -1), 120, hu);
    }

    private static byte[] Bytes(CtVoxelVolume volume)
    {
        using var ms = new MemoryStream();
        OvoxFormat.Write(ms, volume, new OvoxFormat.Provenance("test", "test"));
        return ms.ToArray();
    }

    private static SimRadPhantomFile FileFor(byte[] bytes, string key = "tiny-head", int version = 1) =>
        new(key, version, key + ".ovox", Convert.ToHexStringLower(SHA256.HashData(bytes)), bytes.Length, new Uri("https://example.org/" + key + ".ovox"), "test source");

    private sealed class Server(byte[] body, Task? gate = null) : HttpMessageHandler
    {
        private int _calls;
        public int Calls => _calls;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            if (gate is not null) await gate.WaitAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };
        }
    }

    [Fact]
    public async Task A_missing_phantom_is_downloaded_checked_and_then_loaded()
    {
        byte[] bytes = Bytes(Tiny("tiny-download"));
        SimRadPhantomFile file = FileFor(bytes, "tiny-download");
        var server = new Server(bytes);
        var phantoms = new SimRadVoxelPhantoms(_root, server);

        Assert.Null(phantoms.TryLoad(file));
        Assert.Null(await phantoms.DownloadAsync(file, TestContext.Current.CancellationToken));

        Assert.Equal(1, server.Calls);
        CtVoxelVolume? loaded = phantoms.TryLoad(file);
        Assert.NotNull(loaded);
        Assert.Equal("tiny-download@1", loaded.KeyAtVersion);
        Assert.False(File.Exists(phantoms.PathOf(file) + ".part"));
    }

    [Fact]
    public async Task A_download_that_does_not_match_its_hash_is_not_kept()
    {
        byte[] good = Bytes(Tiny("tiny-bad")), other = Bytes(Tiny("tiny-bad", 2));
        SimRadPhantomFile file = FileFor(good, "tiny-bad");
        var phantoms = new SimRadVoxelPhantoms(_root, new Server(other));

        string? error = await phantoms.DownloadAsync(file, TestContext.Current.CancellationToken);

        Assert.NotNull(error);
        Assert.False(File.Exists(phantoms.PathOf(file)));
        Assert.False(File.Exists(phantoms.PathOf(file) + ".part"));
    }

    [Fact]
    public async Task A_damaged_or_wrong_file_on_disk_is_ignored_and_fetched_again()
    {
        byte[] bytes = Bytes(Tiny("tiny-damaged"));
        SimRadPhantomFile file = FileFor(bytes, "tiny-damaged");
        var gate = new TaskCompletionSource();
        var server = new Server(bytes, gate.Task);
        var phantoms = new SimRadVoxelPhantoms(_root, server);
        Directory.CreateDirectory(_root);
        await File.WriteAllBytesAsync(phantoms.PathOf(file), [1, 2, 3], TestContext.Current.CancellationToken);

        Assert.Null(phantoms.LoadOrStartDownload(file));
        Task<string?> running = phantoms.StartDownload(file); // the running download, not a second one
        gate.SetResult();
        Assert.Null(await running);

        Assert.Equal(1, server.Calls);
        Assert.NotNull(phantoms.TryLoad(file));
    }

    [Fact]
    public void A_head_order_images_the_voxel_head_when_here_and_the_mesh_otherwise()
    {
        CtVoxelVolume head = Tiny("tiny-ct-head");
        var job = new SimRadJob(SimRadImagingTests.Request("ct-head"), AnatomicalPhantom.AdultMale, Path.Combine(_root, "x"));
        var chestJob = new SimRadJob(SimRadImagingTests.Request("ctpa"), AnatomicalPhantom.AdultMale, Path.Combine(_root, "y"));

        var onVoxels = SimRadCt.Acquisition(job, head);
        var onMesh = SimRadCt.Acquisition(job);
        var chest = SimRadCt.Acquisition(chestJob, head);

        Assert.Same(head, onVoxels.VoxelBase);
        Assert.Equal(SliceProfileShape.Gaussian, onVoxels.Recipe.SliceProfile);
        Assert.True(onVoxels.Recipe.SliceProfileInBasis);
        Assert.Null(onVoxels.Recipe.SliceProfileSamples);
        Assert.Equal(RebinInterpolation.Cubic, onVoxels.Recipe.Rebinning); // D185: no linear-interpolation fringes
        Assert.Equal(4, onVoxels.Recipe.FilteredUpsampling);
        Assert.Equal(RebinInterpolation.Linear, onMesh.Recipe.Rebinning); // the mesh heads and bodies keep the validated reconstruction
        Assert.Equal(1, onMesh.Recipe.FilteredUpsampling);
        Assert.Equal(Olympus.Simulation.Compute.ScatterModel.Off, onVoxels.Recipe.Scatter);
        Assert.Equal(SimRadCt.HeadFovMm, onVoxels.FieldOfViewMm);
        Assert.Equal(SimRadCt.VoxelHeadMas, onVoxels.MAs); // D180: the real series' noise on the generic unit
        Assert.Equal(SimRadCt.HeadMas, onMesh.MAs);
        Assert.All(onVoxels.SliceZMm, z => Assert.InRange(z, head.Bounds.Min.Z, head.Bounds.Max.Z));
        Assert.Null(onMesh.VoxelBase);
        Assert.Null(chest.VoxelBase); // only heads have a real base so far
    }

    [Fact]
    public void The_head_downloads_from_the_public_data_repository()
    {
        // The app's own repository is private, so its release assets answer 404 to the app; data lives in ZTT2/olympus-data.
        Uri url = SimRadVoxelPhantoms.Head.Url;
        Assert.Equal("github.com", url.Host);
        Assert.StartsWith("/ZTT2/olympus-data/releases/download/", url.AbsolutePath, StringComparison.Ordinal);
        Assert.EndsWith("/" + SimRadVoxelPhantoms.Head.FileName, url.AbsolutePath, StringComparison.Ordinal);
    }
}
