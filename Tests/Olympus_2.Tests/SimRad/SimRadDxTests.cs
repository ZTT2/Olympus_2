using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Physics.Radiography;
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

    [Fact]
    public void A_womans_films_are_on_the_whole_body_phantom_unless_a_chest_film_must_show_a_lesion()
    {
        SimImagingRequest Woman(string key) => SimRadImagingTests.Request(key) with { Patient = SimPatient.Default with { Sex = PatientSex.Female } };
        IReadOnlyList<RadiographView> chest = [RadiographView.ChestPa, RadiographView.ChestLateral], pelvis = [RadiographView.PelvisAp];

        Assert.True(SimRadDx.UsesPerson(Woman("cxr-pa-lat"), chest));
        Assert.True(SimRadDx.UsesPerson(Woman("pelvis-xr"), pelvis));
        Assert.True(SimRadDx.UsesPerson(SimRadImagingTests.Request("cxr-pa-lat") with { Patient = SimPatient.Default with { Sex = PatientSex.Male } }, chest)); // a man: his (D261)
        Assert.False(SimRadDx.UsesPerson(SimRadImagingTests.Request("cxr-pa-lat") with { Patient = SimPatient.Default with { Sex = PatientSex.Intersex } }, chest)); // the mesh
        SimImagingRequest ptx = Woman("cxr-pa-lat") with { Complications = [ComplicationKind.TensionPneumothorax] };
        Assert.True(SimRadDx.UsesPerson(ptx, chest));                                                     // her chest lesions are painted into her CT (D246)
        Assert.True(SimRadDx.UsesPerson(ptx with { Study = ImagingStudies.Find("pelvis-xr")! }, pelvis)); // and on a pelvis film
    }

    [Fact]
    public void A_womans_findings_say_how_she_was_sized_and_what_is_left_out()
    {
        SimImagingRequest order = SimRadImagingTests.Request("cxr") with { Patient = SimPatient.Default with { Sex = PatientSex.Female, WeightKg = 110, HeightCm = 165 } };
        var volume = new CtVoxelVolume("v", 1, 1, 1, 1, 1, 1, 1, new Olympus.Simulation.Geometry.Vec3(0, 0, 0), 120, [0]);
        var labels = new BodyLabels(1, 1, 1, 1, 1, 1, [0], new Dictionary<int, string>());
        var grown = new SimRadDxPerson(new CtVoxelAnatomy(volume, labels), new BodySizeResult(volume, labels, 297, 248, 297, 24.6, 1, false));
        var scaled = grown with { Size = new BodySizeResult(volume, labels, 200, 248, 200, 0, 0.806, false) };

        string text = SimRadDx.PersonFindings(order, grown);

        Assert.StartsWith("Simulated radiograph of a real adult woman's CT, without its contrast, sized to this patient (110 kg, 165 cm: a water-equivalent diameter of 297 mm", text, StringComparison.Ordinal);
        Assert.Contains("25 mm of fat added round her", text, StringComparison.Ordinal);
        Assert.Contains("injuries and IV lines are not shown yet", text, StringComparison.Ordinal);
        Assert.Contains(SimRadVoxelPhantoms.Person.Source, text, StringComparison.Ordinal);
        Assert.Contains("scaled to 0.81 of the source's width and depth", SimRadDx.PersonFindings(order, scaled), StringComparison.Ordinal);
        Assert.Contains("joined at the thoracic inlet", text, StringComparison.Ordinal);
        Assert.DoesNotContain("thoracic inlet", SimRadDx.PersonFindings(order with { Study = ImagingStudies.Find("pelvis-xr")! }, grown), StringComparison.Ordinal); // no head on a pelvis film

        string his = SimRadDx.PersonFindings(order with { Patient = order.Patient with { Sex = PatientSex.Male } }, grown); // D261: his join is lower
        Assert.StartsWith("Simulated radiograph of a real adult man's CT", his, StringComparison.Ordinal);
        Assert.Contains("joined in the upper chest (T5-T6)", his, StringComparison.Ordinal);
        Assert.Contains("round him", his, StringComparison.Ordinal);
        Assert.Contains(SimRadVoxelPhantoms.Man.Source, his, StringComparison.Ordinal);
    }

    [Fact]
    public void Sim_meds_interventions_become_tubes_and_catheters_on_the_chest_films()
    {
        static SimImagingIntervention Done(InterventionKind k) => new(k, 60);
        SimImagingRequest order = SimRadImagingTests.Request("cxr") with
        {
            Interventions = [Done(InterventionKind.Intubation), Done(InterventionKind.ChestTube), Done(InterventionKind.NeedleDecompression), Done(InterventionKind.IvAccess)],
        };

        IReadOnlyList<Olympus.Simulation.Physics.Radiography.ChestDevice> devices = SimRadDx.DevicesFor(order);

        Assert.Equal([Olympus.Simulation.Physics.Radiography.ChestDeviceKind.EndotrachealTube, Olympus.Simulation.Physics.Radiography.ChestDeviceKind.ChestDrain,
            Olympus.Simulation.Physics.Radiography.ChestDeviceKind.NeedleDecompression], devices.Select(d => d.Kind));
        Assert.Equal(8.0, devices[0].TubeInnerDiameterMm);                         // a man's tube
        Assert.False(devices[1].PatientLeft);                                      // no haemothorax: the pneumothorax's side, right
        Assert.True(SimRadDx.DevicesFor(order with { Complications = [ComplicationKind.Haemothorax] })[1].PatientLeft);
        // Sim Med's own side wins (a drain for a haemothorax that has since resolved)
        Assert.True(SimRadDx.DevicesFor(order with { Interventions = [new SimImagingIntervention(InterventionKind.ChestTube, 60, SimBodySide.Left)] })[0].PatientLeft);
        Assert.Equal(7.0, SimRadDx.DevicesFor(order with { Patient = SimPatient.Default with { Sex = PatientSex.Female } })[0].TubeInnerDiameterMm);
        Assert.Empty(SimRadDx.DevicesFor(SimRadImagingTests.Request("cxr")));      // a v4 request: none
        Assert.Equal(Olympus.Simulation.Physics.Radiography.ChestDeviceKind.CricothyroidotomyTube,
            Assert.Single(SimRadDx.DevicesFor(order with { Interventions = [Done(InterventionKind.SurgicalAirway)] })).Kind);

        string findings = SimRadDx.Findings(order);
        Assert.Contains("an endotracheal tube (8.0 mm, tip 5 cm above the carina)", findings, StringComparison.Ordinal);
        Assert.Contains("a right chest drain (28 Fr", findings, StringComparison.Ordinal);
        Assert.Contains("a right needle decompression catheter", findings, StringComparison.Ordinal);
        Assert.Equal("", SimRadDx.DeviceWords(order with { Study = ImagingStudies.Find("pelvis-xr")! })); // none on a pelvis film
    }

    [Fact]
    public void A_central_line_pads_and_electrodes_show_only_when_they_were_put_on()
    {
        static SimImagingIntervention Done(InterventionKind k) => new(k, 60);
        SimImagingRequest none = SimRadImagingTests.Request("cxr") with { Interventions = [Done(InterventionKind.Defibrillation), Done(InterventionKind.Pacing)] };
        Assert.Empty(SimRadDx.DevicesFor(none)); // a shock or pacing alone draws no pads: they are their own option

        SimImagingRequest all = none with { Interventions = [Done(InterventionKind.CentralLine), Done(InterventionKind.DefibPads), Done(InterventionKind.EcgElectrodes)] };
        Assert.Equal([ChestDeviceKind.CentralLine, ChestDeviceKind.DefibPads, ChestDeviceKind.EcgElectrodes], SimRadDx.DevicesFor(all).Select(d => d.Kind));
        string words = SimRadDx.DeviceWords(all);
        Assert.Contains("central line (7 Fr, tip at the cavoatrial junction)", words, StringComparison.Ordinal);
        Assert.Contains("defibrillation pads", words, StringComparison.Ordinal);
        Assert.Contains("ECG electrodes", words, StringComparison.Ordinal);

        ChestDeviceShapes placed = SimRadDx.Place(SimRadDx.DevicesFor(all), SimRadDx.Landmarks(AnatomicalPhantom.AdultMale, []));
        Assert.Equal(1 + 4 + 6, placed.Tubes.Count);
        Assert.Equal(4, placed.Plates.Count);
    }

    [Fact]
    public void A_tension_pneumothorax_moves_the_tube_with_the_trachea()
    {
        ChestLandmarks plain = SimRadDx.Landmarks(AnatomicalPhantom.AdultMale, []);
        ChestLandmarks pushed = SimRadDx.Landmarks(AnatomicalPhantom.AdultMale, [ChestLesion.Pneumothorax(patientLeft: false)]);

        Assert.Equal(ChestLesions.MediastinalShiftMm, pushed.Trachea[^1].X - plain.Trachea[^1].X, 9); // a right one pushes it to the patient's left (+x)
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
