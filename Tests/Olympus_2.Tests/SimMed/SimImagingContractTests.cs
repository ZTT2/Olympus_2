using Olympus_2.Models.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>The Sim Rad contract (D155): what Sim Med sends when a scan ends, and how it waits for the provider.</summary>
public class SimImagingContractTests
{
    private sealed class FakeSimRad(Func<SimImagingRequest, Task<SimImagingResult?>> make) : ISimImagingProvider
    {
        public List<SimImagingRequest> Requests { get; } = [];

        public Task<SimImagingResult?> MakeImagesAsync(SimImagingRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return make(request);
        }
    }

    private static PatientPhysiology Engine(ISimImagingProvider imaging) =>
        new(SimPatient.Default with { WeightKg = 80 }, imaging: imaging);

    private static void Run(PatientPhysiology p, double seconds)
    {
        var v = p.Current;
        for (var t = 0.0; t < seconds; t += 0.1) v = p.Step(v, 0.1);
    }

    [Fact]
    public void The_request_carries_the_patient_as_they_are_when_the_scan_ends()
    {
        var simRad = new FakeSimRad(_ => Task.FromResult<SimImagingResult?>(new("series-7", "Large left haemothorax")));
        var p = Engine(simRad);
        p.StartBleed(BleedSite.Pelvis, 120);
        p.StartComplication(ComplicationKind.TensionPneumothorax);
        p.GiveBolus(SimDrugs.Find("alteplase")!, 50);
        var order = p.OrderImaging(ImagingStudies.Find("ct-trauma")!);

        Run(p, 181);

        var r = Assert.Single(simRad.Requests);
        Assert.Equal(SimImagingContract.Version, r.Version);
        Assert.Equal(order.Id, r.OrderId);
        Assert.Equal(SimImagingRegion.WholeBody, r.Region);
        Assert.True(r.WithContrast);
        Assert.False(r.ContrastEarlier);
        Assert.True(r.LyticGiven);
        Assert.Contains(ComplicationKind.TensionPneumothorax, r.Complications);
        Assert.Contains(r.Bleeds, b => b.Site == BleedSite.Pelvis && b.RateMlPerMin > 0);
        Assert.Contains(r.Bleeds, b => b.Site == BleedSite.IvSite); // the lytic's ooze
        Assert.True(r.BloodLossMl > 0);
        Assert.Equal(80, r.Patient.WeightKg);
        Assert.Equal(ImagingOrderStatus.ImagesReady, order.Status);
        Assert.Equal("series-7", order.ImagesReference);
        Assert.Equal("Large left haemothorax", order.Findings);
    }

    [Fact]
    public void The_request_carries_the_interventions_done_once_with_how_long_ago()
    {
        var simRad = new FakeSimRad(_ => Task.FromResult<SimImagingResult?>(new("s", null)));
        var p = Engine(simRad);
        p.Perform(InterventionKind.Intubation);
        Run(p, 30);
        p.Perform(InterventionKind.ChestTube);
        p.Perform(InterventionKind.Oxygen); // ongoing: not a device, not sent
        p.OrderImaging(ImagingStudies.Find("cxr")!);

        Run(p, 200);

        SimImagingRequest r = Assert.Single(simRad.Requests);
        Assert.Equal(5, SimImagingContract.Version);
        IReadOnlyList<SimImagingIntervention> done = r.Interventions!;
        Assert.Equal([InterventionKind.Intubation, InterventionKind.ChestTube], done.Select(i => i.Kind));
        Assert.True(done[0].SecondsSinceDone > done[1].SecondsSinceDone && done[1].SecondsSinceDone > 0);
        Assert.Null(done[0].Side);
        Assert.Equal(SimBodySide.Right, done[1].Side); // no haemothorax in this run: the pneumothorax's side
    }

    [Fact]
    public void A_chest_drain_for_a_haemothorax_is_sent_on_its_side_after_it_resolves()
    {
        var simRad = new FakeSimRad(_ => Task.FromResult<SimImagingResult?>(new("s", null)));
        var p = Engine(simRad);
        p.StartComplication(ComplicationKind.Haemothorax);
        Run(p, 5);
        p.Perform(InterventionKind.ChestTube);
        p.Perform(InterventionKind.NeedleDecompression);
        p.OrderImaging(ImagingStudies.Find("cxr")!);

        Run(p, 200);

        SimImagingRequest r = Assert.Single(simRad.Requests);
        Assert.Equal(SimBodySide.Left, r.Interventions!.Single(i => i.Kind == InterventionKind.ChestTube).Side);
        Assert.Equal(SimBodySide.Right, r.Interventions!.Single(i => i.Kind == InterventionKind.NeedleDecompression).Side);
    }

    private sealed class FakeConsole(TaskCompletionSource<SimImagingResult?> done) : ISimImagingProvider, ISimImagingConsole
    {
        public List<(SimImagingRequest Request, double At)> Requests { get; } = [];
        public PatientPhysiology? Engine { get; set; }
        public bool AtConsole(ImagingStudy study) => study.Modality == "CT";
        public TimeSpan ConsoleTimeout => TimeSpan.FromMinutes(30);
        public string? Note { get; set; }
        public string? NoteFor(SimImagingResult result) => result.SeriesReference == "series-1" ? Note : null;

        public Task<SimImagingResult?> MakeImagesAsync(SimImagingRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add((request, Engine?.Seconds ?? -1));
            return request.Study.Modality == "CT" ? done.Task : Task.FromResult<SimImagingResult?>(new SimImagingResult("xr"));
        }
    }

    [Fact]
    public void A_console_study_starts_when_the_patient_is_on_the_table_and_waits_for_the_console()
    {
        var done = new TaskCompletionSource<SimImagingResult?>();
        var console = new FakeConsole(done);
        var p = Engine(console);
        console.Note = "Scan score 80/100";
        console.Engine = p;
        var order = p.OrderImaging(ImagingStudies.Find("ct-head")!);

        Run(p, ImagingOrder.ToTableSeconds + 1);
        Assert.Single(console.Requests);
        Assert.InRange(console.Requests[0].At, ImagingOrder.ToTableSeconds, ImagingOrder.ToTableSeconds + 1);

        Run(p, 600);
        Assert.Equal(ImagingOrderStatus.OnTable, order.Status);
        Assert.Single(console.Requests);

        done.SetResult(new SimImagingResult("series-1", "Normal."));
        Run(p, 0.2);
        Assert.Equal(ImagingOrderStatus.ImagesReady, order.Status);
        Assert.Equal("series-1", order.ImagesReference);
        Assert.Contains(p.Events, e => e.Kind == SimEventKind.Assessed && e.Text == "Scan score 80/100");
    }

    [Fact]
    public void A_study_the_console_does_not_take_runs_as_before()
    {
        var console = new FakeConsole(new TaskCompletionSource<SimImagingResult?>());
        var p = Engine(console);
        console.Engine = p;
        var order = p.OrderImaging(ImagingStudies.Find("cxr")!);
        Run(p, ImagingOrder.ToTableSeconds + 1);
        Assert.Empty(console.Requests);
        Run(p, ImagingOrder.ScanSeconds + 1);
        Assert.Equal(ImagingOrderStatus.ImagesReady, order.Status);
    }

    [Fact]
    public void The_patient_stays_on_the_table_until_Sim_Rad_finishes()
    {
        var done = new TaskCompletionSource<SimImagingResult?>();
        var p = Engine(new FakeSimRad(_ => done.Task));
        var order = p.OrderImaging(ImagingStudies.Find("ct-head")!);

        Run(p, 200);
        Assert.Equal(ImagingOrderStatus.OnTable, order.Status);

        done.SetResult(new SimImagingResult("series-1"));
        Run(p, 0.2);
        Assert.Equal(ImagingOrderStatus.ImagesReady, order.Status);
        Assert.Null(order.Findings);
    }

    [Fact]
    public void A_failing_provider_ends_at_no_images_yet()
    {
        var p = Engine(new FakeSimRad(_ => Task.FromException<SimImagingResult?>(new InvalidOperationException("no phantom"))));
        var order = p.OrderImaging(ImagingStudies.Find("cxr")!);
        Run(p, 181);
        Assert.Equal(ImagingOrderStatus.NoImagesYet, order.Status);
        Assert.Null(order.ImagesReference);
    }

    [Fact]
    public void A_second_contrast_study_knows_contrast_was_given()
    {
        var simRad = new FakeSimRad(_ => Task.FromResult<SimImagingResult?>(null));
        var p = Engine(simRad);
        p.OrderImaging(ImagingStudies.Find("ctpa")!);
        Run(p, 181);
        p.OrderImaging(ImagingStudies.Find("ct-abdomen")!);
        p.OrderImaging(ImagingStudies.Find("ct-head")!);
        Run(p, 181);

        Assert.Equal(3, simRad.Requests.Count);
        Assert.False(simRad.Requests[0].ContrastEarlier);
        Assert.All(simRad.Requests.Skip(1), r => Assert.True(r.ContrastEarlier));
        Assert.Equal(SimImagingRegion.Head, simRad.Requests[2].Region);
        Assert.False(simRad.Requests[2].WithContrast);
    }

    [Fact]
    public void Sim_Med_waits_longer_for_slower_modalities()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), SimImagingContract.TimeoutFor("DX")); // D243 (was 3)
        Assert.Equal(TimeSpan.FromMinutes(5), SimImagingContract.TimeoutFor("CT"));
        Assert.Equal(TimeSpan.FromMinutes(10), SimImagingContract.TimeoutFor("MR"));
        Assert.Equal(SimImagingContract.DefaultTimeout, SimImagingContract.TimeoutFor("US"));
        Assert.All(ImagingStudies.All, s => Assert.True(SimImagingContract.TimeoutFor(s.Modality) >= TimeSpan.FromMinutes(3)));
    }
}
