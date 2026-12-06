using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>The teaching model of contrast enhancement and scan timing (D265).</summary>
public class ContrastBolusTests
{
    private static ContrastBolus Adult(ContrastInjection? i = null) => new(i ?? ContrastInjection.Angiogram, 70, 40);

    [Fact]
    public void Blood_is_unenhanced_before_the_bolus_arrives()
    {
        var b = Adult();
        Assert.Equal(ContrastBolus.BloodHu, b.HuAt(BolusTrackingSite.DescendingAorta, b.ArrivalS(BolusTrackingSite.DescendingAorta) - 0.1));
        Assert.True(b.ArrivalS(BolusTrackingSite.PulmonaryTrunk) < b.ArrivalS(BolusTrackingSite.DescendingAorta));
    }

    [Fact]
    public void An_angiogram_injection_peaks_in_the_published_range()
    {
        // 350 mg I/mL at 4.5 mL/s in a 70 kg adult: an aortic peak of about 350-450 HU (Bae 2010).
        var b = Adult();
        var peak = Enumerable.Range(0, 120).Max(t => b.HuAt(BolusTrackingSite.DescendingAorta, t));
        Assert.InRange(peak, 350, 450);
    }

    [Fact]
    public void A_heavier_patient_or_a_slower_rate_enhances_less()
    {
        double Peak(ContrastBolus b) => Enumerable.Range(0, 120).Max(t => b.HuAt(BolusTrackingSite.DescendingAorta, t));
        var normal = Peak(Adult());
        Assert.True(Peak(new ContrastBolus(ContrastInjection.Angiogram, 120, 40)) < normal * 0.7);
        Assert.True(Peak(Adult(ContrastInjection.Angiogram with { RateMlPerS = 2.5 })) < normal * 0.7);
    }

    [Fact]
    public void Enhancement_falls_to_recirculation_after_the_bolus()
    {
        var b = Adult(ContrastInjection.RoutineBody);
        var late = b.HuAt(BolusTrackingSite.DescendingAorta, 180);
        Assert.InRange(late - ContrastBolus.BloodHu, b.EquilibriumHu * 0.8, b.EquilibriumHu * 1.01);
    }

    [Fact]
    public void Tracking_triggers_when_the_roi_reaches_the_threshold()
    {
        var b = Adult();
        var trig = b.TriggerS(BolusTrackingSite.PulmonaryTrunk, 100, 8, 1.5);
        Assert.NotNull(trig);
        Assert.True(b.HuAt(BolusTrackingSite.PulmonaryTrunk, trig.Value) >= 100);
        Assert.True(b.HuAt(BolusTrackingSite.PulmonaryTrunk, trig.Value - 1.5) < 100);
        Assert.Null(b.TriggerS(BolusTrackingSite.PulmonaryTrunk, 2000, 8, 1.5));
    }

    [Theory]
    [InlineData(5, ContrastPhase.NonContrast)]
    [InlineData(30, ContrastPhase.Arterial)]
    [InlineData(70, ContrastPhase.PortalVenous)]
    [InlineData(200, ContrastPhase.Delayed)]
    public void The_scan_time_gives_the_phase(double midS, ContrastPhase phase) =>
        Assert.Equal(phase, Adult().PhaseAt(midS));

    [Fact]
    public void A_pulmonary_angiogram_is_arterial_before_the_aorta_fills()
    {
        var b = Adult();
        var t = b.ArrivalS(BolusTrackingSite.PulmonaryTrunk) + 3;
        Assert.Equal(ContrastPhase.NonContrast, b.PhaseAt(t));
        Assert.Equal(ContrastPhase.Arterial, b.PhaseAt(t, BolusTrackingSite.PulmonaryTrunk));
    }

    [Fact]
    public void Older_patients_have_a_later_arrival() =>
        Assert.True(new ContrastBolus(ContrastInjection.Angiogram, 70, 80).ArrivalS(BolusTrackingSite.DescendingAorta)
            > Adult().ArrivalS(BolusTrackingSite.DescendingAorta));
}
