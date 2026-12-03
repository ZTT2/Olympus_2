using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>Sim Rad MR (D183): a head order is the 1.5 T stroke protocol on the brain model, written as one DICOM folder per series.</summary>
public sealed class SimRadMrTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-simrad-mr-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private SimRadJob Job(string key = "mri-stroke", int orderId = 5) =>
        new(SimRadImagingTests.Request(key, orderId: orderId), AnatomicalPhantom.AdultMale, Path.Combine(_root, "job" + orderId));

    /// <summary>A small ball head: brain inside CSF, skull and scalp fat (4 mm voxels, so the full protocol stays quick).</summary>
    private static MrHeadModel BallHead()
    {
        string[] keys = ["adipose", "bone-cortical", "csf", "brain-grey", "brain-white"];
        const int n = 48;
        const double spacing = 4.0;
        var maps = keys.Select(_ => new byte[n * n * n]).ToArray();
        for (int z = 0; z < n; z++)
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    double r = spacing * Math.Sqrt(Math.Pow(x - n / 2.0, 2) + Math.Pow(y - n / 2.0, 2) + Math.Pow(z - n / 2.0, 2));
                    int key = r switch { < 50 => 4, < 70 => 3, < 76 => 2, < 84 => 1, < 90 => 0, _ => -1 };
                    if (key >= 0) maps[key][(z * n + y) * n + x] = 255;
                }
        double o = -(n - 1) * spacing / 2;
        return new MrHeadModel(n, n, n, spacing, (o, o, o), keys, maps);
    }

    [Fact]
    public async Task Only_head_studies_are_imaged()
    {
        int asked = 0;
        var mr = new SimRadMr(_ => { asked++; return BallHead(); });
        var study = new ImagingStudy("mri-spine", "MRI spine", "MR", "Spine", SimImagingRegion.Chest);
        var job = Job() with { Request = SimRadImagingTests.Request("mri-stroke") with { Study = study } };

        Assert.Null(await mr.MakeAsync(job, TestContext.Current.CancellationToken));
        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task No_images_until_the_brain_is_here()
    {
        SimRadJob job = Job();

        Assert.Null(await new SimRadMr(_ => null).MakeAsync(job, TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(job.OutputFolder));
    }

    [Fact]
    public void The_study_is_the_stroke_protocol_seeded_by_the_order()
    {
        MrHeadModel head = BallHead();
        MrStudyRequest request = SimRadMr.Request(head, 12);

        Assert.Same(head, request.Model);
        Assert.Equal(MrProtocols.Stroke1p5T.Series, request.Series);
        Assert.Equal(12, request.Seed);
        Assert.True(request.Noise);
        Assert.NotEqual(request.Seed, SimRadMr.Request(head, 13).Seed);
    }

    [Fact]
    public async Task A_stroke_order_writes_every_series_and_says_whose_brain_it_is()
    {
        SimRadJob job = Job();

        SimImagingResult? result = await new SimRadMr(_ => BallHead()).MakeAsync(job, TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(job.OutputFolder, result.SeriesReference);
        Assert.Contains("BrainWeb", result.Findings, StringComparison.Ordinal);
        Assert.Contains("not shown yet", result.Findings, StringComparison.Ordinal);
        string[] series = Directory.GetDirectories(job.OutputFolder);
        Assert.True(series.Length >= MrProtocols.Stroke1p5T.Series.Count, $"{series.Length} series folders"); // DWI adds its ADC map
        Assert.All(series, s => Assert.NotEmpty(Directory.GetFiles(s, "*.dcm")));
    }
}
