using Olympus_2.Models.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>The Sim Rad contract v2: the neuro picture Sim Med sends with every imaging request.</summary>
public class SimImagingNeuroTests
{
    private sealed class FakeSimRad : ISimImagingProvider
    {
        public List<SimImagingRequest> Requests { get; } = [];

        public Task<SimImagingResult?> MakeImagesAsync(SimImagingRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult<SimImagingResult?>(new("series"));
        }
    }

    private static void Run(PatientPhysiology p, double seconds)
    {
        var v = p.Current;
        for (var t = 0.0; t < seconds; t += 0.1) v = p.Step(v, 0.1);
    }

    [Fact]
    public void A_brain_bleed_sends_the_GCS_the_blown_pupil_and_how_long_it_has_run()
    {
        var simRad = new FakeSimRad();
        var p = new PatientPhysiology(SimPatient.Default, imaging: simRad);
        p.StartComplication(ComplicationKind.IntracranialHaemorrhage);
        Run(p, 30);
        p.SetFinding("motor", "Right weakness");
        p.OrderImaging(ImagingStudies.Find("ct-head")!);

        Run(p, 181);

        SimImagingRequest r = Assert.Single(simRad.Requests);
        Assert.True(SimImagingContract.Version >= 3); // v4 (D207) adds injuries; the neuro picture is unchanged
        SimImagingNeuro neuro = Assert.IsType<SimImagingNeuro>(r.Neuro);
        Assert.Equal(9, neuro.Gcs);
        Assert.Equal(SimBodySide.Left, neuro.BlownPupil);
        Assert.Equal(SimBodySide.Right, neuro.WeakSide);
        Assert.InRange(neuro.HaemorrhageSeconds!.Value, 205, 215);
    }

    [Fact]
    public void Without_a_brain_bleed_the_picture_is_normal_and_has_no_bleed_time()
    {
        var simRad = new FakeSimRad();
        var p = new PatientPhysiology(SimPatient.Default, imaging: simRad);
        p.OrderImaging(ImagingStudies.Find("ct-head")!);

        Run(p, 181);

        SimImagingNeuro neuro = Assert.IsType<SimImagingNeuro>(Assert.Single(simRad.Requests).Neuro);
        Assert.Equal(new SimImagingNeuro(15, null, null, null), neuro);
    }

    [Theory]
    [InlineData("15", 15)]
    [InlineData("9", 9)]
    [InlineData("GCS 7", 7)]
    [InlineData("9 (E2 V2 M5)", 9)]
    [InlineData("1", 3)]
    [InlineData("Unresponsive", null)]
    [InlineData("", null)]
    public void The_GCS_is_read_from_the_finding(string value, int? gcs) => Assert.Equal(gcs, SimImagingNeuro.ParseGcs(value));

    [Theory]
    [InlineData("Left blown", "blown", SimBodySide.Left)]
    [InlineData("Right blown", "blown", SimBodySide.Right)]
    [InlineData("Equal, reactive", "blown", null)]
    [InlineData("Left weakness", "weak", SimBodySide.Left)]
    [InlineData("Moves all four", "weak", null)]
    [InlineData("Left and right weakness", "weak", null)]
    public void The_side_is_read_from_the_finding(string value, string what, SimBodySide? side) =>
        Assert.Equal(side, SimImagingNeuro.ParseSide(value, what));
}
