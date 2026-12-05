using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>The truth file beside each simulated series (D252).</summary>
public sealed class SimRadTruthTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-truth-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private sealed class FakeModality(string code) : ISimRadModality
    {
        public string Modality => code;

        public Task<SimImagingResult?> MakeAsync(SimRadJob job, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.Combine(job.OutputFolder, "1-Head"));
            File.WriteAllText(Path.Combine(job.OutputFolder, "1-Head", "IM0001.dcm"), "x");
            return Task.FromResult<SimImagingResult?>(new SimImagingResult(job.OutputFolder, "Right acute subdural haematoma."));
        }
    }

    private static SimImagingRequest BleedingHead() =>
        SimRadImagingTests.Request("ct-head") with { Complications = [ComplicationKind.IntracranialHaemorrhage] };

    [Fact]
    public async Task A_study_writes_its_truth_beside_the_series_folder()
    {
        var provider = new SimRadImaging(_root, [new FakeModality("CT")]);

        var result = await provider.MakeImagesAsync(BleedingHead(), TestContext.Current.CancellationToken);

        var path = SimRadTruth.PathFor(result!.SeriesReference);
        Assert.True(File.Exists(path));
        Assert.Equal(Path.GetDirectoryName(Path.GetFullPath(result.SeriesReference)), Path.GetDirectoryName(path));
        Assert.Empty(Directory.GetFiles(result.SeriesReference, "*.json", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task The_truth_is_found_from_a_file_in_the_series_and_reads_back()
    {
        var provider = new SimRadImaging(_root, [new FakeModality("CT")]);
        var request = BleedingHead();
        var result = await provider.MakeImagesAsync(request, TestContext.Current.CancellationToken);

        var truth = SimRadTruth.Find(Path.Combine(result!.SeriesReference, "1-Head", "IM0001.dcm"));

        Assert.NotNull(truth);
        Assert.Equal(SimRadTruth.FormatVersion, truth.Version);
        Assert.Equal("ct-head", truth.StudyKey);
        Assert.Equal("CT", truth.Modality);
        Assert.Equal("Right acute subdural haematoma.", truth.Findings);
        Assert.Equal("IntracranialHaemorrhage", truth.Request.GetProperty("Complications")[0].GetString());
        Assert.Equal(SimRadTruthBleed.From(SimRadCt.HeadBleedFor(request)!), truth.HeadBleed);
    }

    [Fact]
    public void A_series_without_truth_finds_none()
    {
        Directory.CreateDirectory(Path.Combine(_root, "real"));
        Assert.Null(SimRadTruth.Find(Path.Combine(_root, "real")));
    }

    [Fact]
    public void A_head_without_haemorrhage_has_no_head_bleed()
    {
        var truth = SimRadTruth.Of(SimRadImagingTests.Request("ct-head"), new SimImagingResult(_root, null), DateTime.UtcNow);
        Assert.Null(truth.HeadBleed);
        SimRadTruthBleed? bleed = SimRadTruth.Of(BleedingHead(), new SimImagingResult(_root, null), DateTime.UtcNow).HeadBleed;
        Assert.NotNull(bleed);
    }
}
