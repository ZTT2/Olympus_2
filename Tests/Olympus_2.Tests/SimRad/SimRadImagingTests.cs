using Olympus.Simulation.Phantoms.Anatomy;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>Sim Rad's imaging provider for Sim Med (D162): which study goes where, and what it hands back.</summary>
public sealed class SimRadImagingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-simrad-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private sealed class FakeModality(string code, Func<SimRadJob, SimImagingResult?> make) : ISimRadModality
    {
        public List<SimRadJob> Jobs { get; } = [];
        public string Modality => code;

        public Task<SimImagingResult?> MakeAsync(SimRadJob job, CancellationToken cancellationToken)
        {
            Jobs.Add(job);
            return Task.FromResult(make(job));
        }
    }

    internal static SimImagingRequest Request(string studyKey, int version = SimImagingContract.Version, int orderId = 3) =>
        new(version, orderId, ImagingStudies.Find(studyKey)!, SimPatient.Default, 200, 0, [], [], false, false);

    [Fact]
    public async Task A_study_goes_to_its_modality_with_a_new_folder_under_the_root()
    {
        var ct = new FakeModality("CT", j => new SimImagingResult(j.OutputFolder, "ok"));
        var provider = new SimRadImaging(_root, [ct]);

        SimImagingResult? result = await provider.MakeImagesAsync(Request("ct-head"), TestContext.Current.CancellationToken);

        SimRadJob job = Assert.Single(ct.Jobs);
        Assert.Equal("ct-head", job.Request.Study.Key);
        Assert.StartsWith(Path.GetFullPath(_root), job.OutputFolder, StringComparison.Ordinal);
        Assert.Contains("order3-ct-head-", Path.GetFileName(job.OutputFolder), StringComparison.Ordinal);
        Assert.Equal(job.OutputFolder, result!.SeriesReference);
    }

    [Fact]
    public async Task No_images_for_a_modality_without_an_engine_a_newer_contract_or_a_failure()
    {
        var ct = new FakeModality("CT", _ => throw new InvalidOperationException("boom"));
        var provider = new SimRadImaging(_root, [ct]);
        CancellationToken token = TestContext.Current.CancellationToken;

        Assert.Null(await provider.MakeImagesAsync(Request("fast"), token));                                   // US: no engine yet
        Assert.Null(await provider.MakeImagesAsync(Request("ct-head", SimImagingContract.Version + 1), token)); // newer contract
        Assert.Empty(ct.Jobs);
        Assert.Null(await provider.MakeImagesAsync(Request("ct-head"), token));                                // the engine fails
        Assert.Single(ct.Jobs);
    }

    [Fact]
    public void The_app_provider_images_ct()
    {
        Assert.Contains("CT", SimRadImaging.ForApp().Modalities);
    }

    [Fact]
    public void Each_region_covers_its_clinical_stretch_of_the_body()
    {
        AnatomicalPhantom male = AnatomicalPhantom.AdultMale;
        (double Min, double Max) Z(SimImagingRegion r) => SimRadRegions.ZRange(male, r);
        double Length(SimImagingRegion r) => Z(r).Max - Z(r).Min;
        bool Within((double Min, double Max) inner, (double Min, double Max) outer) => inner.Min >= outer.Min && inner.Max <= outer.Max;

        // Typical scan lengths of an adult (mm): head ~150-250, CTA head and neck ~300-450, chest ~250-400,
        // abdomen and pelvis ~400-550, pelvis ~180-280, trauma (vertex to below the ischia) ~800-1000.
        Assert.InRange(Length(SimImagingRegion.Head), 150, 250);
        Assert.InRange(Length(SimImagingRegion.HeadAndNeck), 300, 450);
        Assert.InRange(Length(SimImagingRegion.Chest), 250, 400);
        Assert.InRange(Length(SimImagingRegion.AbdomenAndPelvis), 400, 550);
        Assert.InRange(Length(SimImagingRegion.Pelvis), 180, 280);
        Assert.InRange(Length(SimImagingRegion.WholeBody), 800, 1000);
        Assert.True(Within(Z(SimImagingRegion.Head), Z(SimImagingRegion.HeadAndNeck)));
        Assert.True(Within(Z(SimImagingRegion.Pelvis), Z(SimImagingRegion.AbdomenAndPelvis)));
        Assert.True(Within(Z(SimImagingRegion.AbdomenAndPelvis), Z(SimImagingRegion.WholeBody)));
        Assert.True(Z(SimImagingRegion.Chest).Max < Z(SimImagingRegion.Head).Min, "the chest stops below the skull base");
    }

    [Fact]
    public void Ct_slices_are_contiguous_5_mm_across_the_crop_and_technique_follows_the_region()
    {
        IReadOnlyList<double> z = SimRadCt.SliceCentres(201);
        Assert.Equal(40, z.Count);
        Assert.Equal(0.0, z.Sum(), 6);
        Assert.All(z.Zip(z.Skip(1)), p => Assert.Equal(SimRadCt.SliceMm, p.Second - p.First, 9));

        string folder = Path.Combine(_root, "x");
        var head = SimRadCt.Acquisition(new SimRadJob(Request("ct-head"), AnatomicalPhantom.AdultMale, folder));
        var chest = SimRadCt.Acquisition(new SimRadJob(Request("ctpa"), AnatomicalPhantom.AdultMale, folder));
        Assert.Equal(SimRadCt.HeadFovMm, head.FieldOfViewMm);
        Assert.Equal(SimRadCt.HeadMas, head.MAs);
        Assert.Equal(SimRadCt.BodyFovMm, chest.FieldOfViewMm);
        Assert.False(chest.Recipe.CentralSliceOnly);
        Assert.Equal(SimRadCt.HeadViews, head.Recipe.Views);
        Assert.Equal(SimRadCt.BodyViews, chest.Recipe.Views);
        Assert.Contains(chest.Phantom.AllRegions, r => r.MaterialKey == "tissue-lung");
    }
}
