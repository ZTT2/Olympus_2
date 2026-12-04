using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>Sim Rad DX (D183): which views a Sim Med radiograph order takes, on which unit, and that DX and MR are in the app's provider.</summary>
public sealed class SimRadDxTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-simrad-dx-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Theory]
    [InlineData("cxr", new[] { RadiographView.ChestApPortable })]
    [InlineData("cxr-pa-lat", new[] { RadiographView.ChestPa, RadiographView.ChestLateral })]
    [InlineData("pelvis-xr", new[] { RadiographView.PelvisAp })]
    public void Each_radiograph_order_takes_its_views(string key, RadiographView[] views) =>
        Assert.Equal(views, SimRadDx.ViewsFor(ImagingStudies.Find(key)!));

    [Fact]
    public void Every_dx_study_sim_med_offers_has_views() =>
        Assert.All(ImagingStudies.All.Where(s => s.Modality == "DX"), s => Assert.NotEmpty(SimRadDx.ViewsFor(s)));

    [Fact]
    public void Another_dx_study_takes_its_regions_view_or_none()
    {
        Assert.Equal([RadiographView.ChestApPortable], SimRadDx.ViewsFor(new ImagingStudy("x", "X", "DX", "Chest", SimImagingRegion.Chest)));
        Assert.Equal([RadiographView.PelvisAp], SimRadDx.ViewsFor(new ImagingStudy("x", "X", "DX", "Pelvis", SimImagingRegion.Pelvis)));
        Assert.Empty(SimRadDx.ViewsFor(new ImagingStudy("x", "X", "DX", "Head", SimImagingRegion.Head)));
    }

    [Fact]
    public void The_portable_chest_is_taken_on_the_mobile_unit_the_rest_in_the_room()
    {
        Assert.Equal(SimRadDx.MobileUnit, SimRadDx.UnitFor(RadiographView.ChestApPortable));
        Assert.All([RadiographView.ChestPa, RadiographView.ChestLateral, RadiographView.PelvisAp], v => Assert.Equal(SimRadDx.RoomUnit, SimRadDx.UnitFor(v)));
    }

    [Fact]
    public void Each_view_images_the_jobs_anatomy_with_a_seed_of_its_own()
    {
        var job = new SimRadJob(SimRadImagingTests.Request("cxr-pa-lat", orderId: 7), AnatomicalPhantom.AdultMale, Path.Combine(_root, "job"));

        RadiographRequest pa = SimRadDx.Request(job, RadiographView.ChestPa, 0), lateral = SimRadDx.Request(job, RadiographView.ChestLateral, 1);

        Assert.Same(AnatomicalPhantom.AdultMale, pa.Anatomy);
        Assert.Equal(RadiographView.ChestLateral, lateral.View);
        Assert.NotEqual(pa.Seed, lateral.Seed);
        Assert.NotEqual(pa.Seed, SimRadDx.Request(job with { Request = SimRadImagingTests.Request("cxr-pa-lat", orderId: 8) }, RadiographView.ChestPa, 0).Seed);
        Assert.Equal("1-ChestPa", SimRadDx.FolderFor(RadiographView.ChestPa, 0));
    }

    [Fact]
    public void Sim_meds_chest_complications_become_chest_lesions_on_the_sides_it_names()
    {
        SimImagingRequest order = SimRadImagingTests.Request("cxr-pa-lat") with
        {
            Complications = [ComplicationKind.Haemothorax, ComplicationKind.TensionPneumothorax, ComplicationKind.IschaemicStroke],
        };

        IReadOnlyList<ChestLesion> lesions = SimRadDx.ChestLesionsFor(order);

        Assert.Equal([ChestLesion.Pneumothorax(patientLeft: false), ChestLesion.Haemothorax(patientLeft: true, ChestLesions.HaemothoraxVisibleMl)], lesions);
        Assert.Empty(SimRadDx.ChestLesionsFor(SimRadImagingTests.Request("cxr-pa-lat")));
    }

    [Fact]
    public void Chest_views_carry_the_lesions_and_the_pelvis_does_not()
    {
        SimImagingRequest chest = SimRadImagingTests.Request("cxr") with { Complications = [ComplicationKind.Haemothorax] };
        SimImagingRequest pelvis = SimRadImagingTests.Request("pelvis-xr") with { Complications = [ComplicationKind.Haemothorax] };
        var job = new SimRadJob(chest, AnatomicalPhantom.AdultMale, Path.Combine(_root, "job"));

        Assert.Single(SimRadDx.Request(job, RadiographView.ChestApPortable, 0).ChestLesions);
        Assert.Empty(SimRadDx.Request(job with { Request = pelvis }, RadiographView.PelvisAp, 0).ChestLesions);
        Assert.Contains("left haemothorax (500 mL)", SimRadDx.Findings(chest), StringComparison.Ordinal);
        Assert.Equal(SimRadDx.BaselineNote, SimRadDx.Findings(pelvis));
        Assert.Equal(SimRadDx.BaselineNote, SimRadDx.Findings(SimRadImagingTests.Request("cxr")));
    }

    [Fact]
    public async Task A_dx_study_without_views_makes_nothing()
    {
        var study = new ImagingStudy("skull-xr", "Skull X-ray", "DX", "Head", SimImagingRegion.Head);
        var request = SimRadImagingTests.Request("cxr") with { Study = study };
        var job = new SimRadJob(request, AnatomicalPhantom.AdultMale, Path.Combine(_root, "job"));

        Assert.Null(await new SimRadDx().MakeAsync(job, TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(job.OutputFolder));
    }

    /// <summary>A GPU-labelled transport that is never run (only its back end is read).</summary>
    private sealed class GpuTransport : IPhotonTransport
    {
        public string Name => "fake-gpu";
        public string Version => "test";
        public ComputeBackend Backend => ComputeBackend.Gpu;
        public string Api => "fake";
        public bool IsPlaceholder => false;
        public CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    [Fact]
    public void The_cpu_runs_half_the_scatter_histories_so_a_pa_and_lateral_fits_the_wait()
    {
        Assert.Equal(SimRadDx.CpuScatterHistories, SimRadDx.ScatterHistoriesFor(ComputeResolver.Resolve(ComputeOptions.Default).PhotonTransport));
        Assert.Equal(new RadiographRequest(null, RadiographView.ChestPa).ScatterHistories, SimRadDx.ScatterHistoriesFor(new GpuTransport()));
        Assert.True(SimRadDx.CpuScatterHistories * 2 == new RadiographRequest(null, RadiographView.ChestPa).ScatterHistories);
    }

    [Fact]
    public void The_apps_provider_images_ct_dx_and_mr()
    {
        IReadOnlyCollection<string> modalities = SimRadImaging.ForApp().Modalities;
        Assert.Contains("DX", modalities);
        Assert.Contains("MR", modalities);
        Assert.Contains("CT", modalities);
    }
}
