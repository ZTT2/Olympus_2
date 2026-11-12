using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// Nuclear medicine shielding (AAPM TG-108 method). Anchors: TG-108's F-18 dose rate constant 0.143 and
/// patient dose rate 0.092 µSv·m²/(MBq·h), and the reduction factor R_t = 0.832 for one hour of F-18
/// (AAPM 2008 Summer School, Wendt).
/// </summary>
public class NmShieldingTests
{
    private static NmSourceInput Patient(string nuclide = "F-18", double mbq = 370, double n = 20, double delay = 0, double hours = 1,
        double d = 2, bool vial = false, double? body = null, bool voids = false, string label = "Uptake 1") =>
        new(label, nuclide, mbq, n, delay, hours, vial, body, voids, d);

    private static BarrierResult Calc(string material = "Lead", double t = 1, double p = 0.1, bool hourly = true, params NmSourceInput[] s) =>
        NmShieldingCalculator.Calculate(new NmBarrierInputs(s, material, t, p, hourly));

    [Fact]
    public void F18_uses_the_tg108_dose_rate_constant_and_patient_attenuation()
    {
        var f18 = RadionuclideDataService.Get("F-18")!;
        Assert.Equal(0.143, f18.DoseRateConstant);
        Assert.False(f18.DoseRateFromAirKerma);
        Assert.True(f18.IsPositronEmitter);
        Assert.Equal(0.092, f18.DefaultBodyTransmission * 0.143, 9);
        Assert.Contains("TG-108", f18.DoseRateConstantSource);

        var tc = RadionuclideDataService.Get("Tc-99m")!;
        Assert.True(tc.DoseRateFromAirKerma);
        Assert.Equal(tc.AirKermaRateConstant, tc.DoseRateConstant);
        Assert.Equal(1, tc.DefaultBodyTransmission);
        Assert.False(tc.IsPositronEmitter);
    }

    [Fact]
    public void Reduction_factor_matches_tg108()
    {
        Assert.Equal(0.832, NmShieldingCalculator.ReductionFactor(109.8 / 60, 1), 3);
        Assert.Equal(1, NmShieldingCalculator.ReductionFactor(6, 0));
        Assert.True(NmShieldingCalculator.ReductionFactor(6, 0.01) > 0.999);
    }

    [Fact]
    public void One_patient_an_hour_at_one_metre_gives_the_tg108_dose()
    {
        // 0.092 µSv·m²/(MBq·h) × 370 MBq × 1 h × R_t(1 h) / 1 m² for one patient a week.
        var r = Calc(p: 1, s: Patient(n: 1, d: 1));
        var rt = NmShieldingCalculator.ReductionFactor(RadionuclideDataService.Get("F-18")!.HalfLifeHours, 1);
        Assert.Equal(0.092 * 370 * rt / 1000, r.UnshieldedKerma!.Value, 9);
        Assert.True(r.Ok, r.Problem);
    }

    [Fact]
    public void One_nuclide_matches_the_closed_form_thickness()
    {
        var f18 = RadionuclideDataService.Get("F-18")!;
        foreach (var material in new[] { "Lead", "Concrete", "Steel" })
        {
            var r = Calc(material, t: 1, p: 0.02, hourly: false, s: Patient());
            Assert.True(r.Ok, r.Problem);
            Assert.Equal(f18.Thickness(material, r.Transmission!.Value)!.Value, r.RequiredThickness!.Value, 5);
        }
    }

    [Fact]
    public void Decay_before_arrival_vials_and_voiding_change_the_dose()
    {
        var f18 = RadionuclideDataService.Get("F-18")!;
        var basis = Calc(p: 1, s: Patient()).UnshieldedKerma!.Value;
        Assert.Equal(basis * f18.DecayFactor(1), Calc(p: 1, s: Patient(delay: 1)).UnshieldedKerma!.Value, 12);
        Assert.Equal(basis / f18.DefaultBodyTransmission, Calc(p: 1, s: Patient(vial: true)).UnshieldedKerma!.Value, 12);
        Assert.Equal(basis * 0.85, Calc(p: 1, s: Patient(voids: true)).UnshieldedKerma!.Value, 12);
        Assert.Equal(basis / f18.DefaultBodyTransmission * 0.5, Calc(p: 1, s: Patient(body: 0.5)).UnshieldedKerma!.Value, 12);
        Assert.Equal(basis / 4, Calc(p: 1, s: Patient(d: 4)).UnshieldedKerma!.Value, 12);
    }

    [Fact]
    public void A_vial_ignores_the_voiding_factor_and_the_transmission_is_the_goal_over_the_unshielded_dose()
    {
        Assert.Equal(Calc(p: 1, s: Patient(vial: true)).UnshieldedKerma!.Value, Calc(p: 1, s: Patient(vial: true, voids: true)).UnshieldedKerma!.Value, 12);
        var r = Calc(p: 1, t: 1, s: Patient());
        Assert.Equal(1.0 / r.UnshieldedKerma!.Value, r.Transmission!.Value, 9);
    }

    [Fact]
    public void A_negative_delay_is_reported()
    {
        Assert.Contains("delay", Calc(s: Patient(delay: -1)).Problem);
    }
    [Fact]
    public void Mixed_nuclides_are_each_attenuated_by_their_own_curve()
    {
        var pet = Patient("F-18", label: "PET uptake");
        var spect = Patient("Tc-99m", mbq: 925, n: 60, hours: 0.5, label: "Gamma camera");
        var both = Calc("Lead", p: 0.02, hourly: false, s: new[] { pet, spect });
        var petOnly = Calc("Lead", p: 0.02, hourly: false, s: pet);
        var spectOnly = Calc("Lead", p: 0.02, hourly: false, s: spect);
        Assert.True(both.Ok, both.Problem);
        Assert.Equal(petOnly.UnshieldedKerma!.Value + spectOnly.UnshieldedKerma!.Value, both.UnshieldedKerma!.Value, 12);
        // Behind the lead the F-18 patient needs, Tc-99m adds almost nothing: at least each alone.
        Assert.True(both.RequiredThickness >= petOnly.RequiredThickness && both.RequiredThickness >= spectOnly.RequiredThickness);

        // At the solved thickness the transmitted dose equals the goal.
        var f18 = RadionuclideDataService.Get("F-18")!;
        var tc = RadionuclideDataService.Get("Tc-99m")!;
        var x = both.RequiredThickness!.Value;
        var transmitted = petOnly.UnshieldedKerma!.Value * f18.Transmission("Lead", x)!.Value
                          + spectOnly.UnshieldedKerma!.Value * tc.Transmission("Lead", x)!.Value;
        Assert.Equal(0.02, transmitted, 6);
        Assert.Contains("Tc-99m: no tabulated effective dose rate constant", both.Warning);
    }

    [Fact]
    public void Concrete_barriers_report_a_lead_equivalent()
    {
        var r = Calc("Concrete", p: 0.02, hourly: false, s: Patient());
        var pb = Calc("Lead", p: 0.02, hourly: false, s: Patient());
        Assert.Equal(pb.RequiredThickness!.Value, r.RequiredLeadEquivalent!.Value, 5);
        Assert.True(r.RequiredThickness > r.RequiredLeadEquivalent);
    }

    [Fact]
    public void The_hourly_limit_can_govern_in_uncontrolled_areas()
    {
        // A strong patient seen once a week: the weekly goal is easy, the busiest hour is not.
        var hot = Patient(mbq: 3000, n: 1, d: 1.5);
        // A corridor (T = 0.2): the weekly goal is divided by T, the hourly limit is not.
        var weeklyOnly = Calc(p: 0.02, t: 0.2, hourly: false, s: hot);
        var withHour = Calc(p: 0.02, t: 0.2, hourly: true, s: hot);
        Assert.True(withHour.RequiredThickness > weeklyOnly.RequiredThickness);
        Assert.Contains("any-hour limit governs", withHour.Detail);

        var controlled = Calc(p: 0.1, t: 1, hourly: true, s: hot);           // not applied in controlled areas
        Assert.Equal(Calc(p: 0.1, t: 1, hourly: false, s: hot).RequiredThickness, controlled.RequiredThickness);
        Assert.DoesNotContain("any hour", controlled.Detail);
    }

    [Theory]
    [InlineData(null, "choose a nuclide")]
    [InlineData("Zz-9", "no data for Zz-9")]
    public void Unknown_nuclides_are_reported(string? nuclide, string expected)
    {
        var r = Calc(s: new NmSourceInput("Hot lab", nuclide, 100, 1, 0, 1, true, null, false, 2));
        Assert.False(r.Ok);
        Assert.Contains(expected, r.Problem);
    }

    [Fact]
    public void Missing_inputs_and_transmission_data_are_reported_not_guessed()
    {
        Assert.Contains("activity", Calc(s: Patient(mbq: 0)).Problem);
        Assert.Contains("patients per week", Calc(s: Patient(n: 0)).Problem);
        Assert.Contains("time at the location", Calc(s: Patient(hours: 0)).Problem);
        Assert.Contains("source location", NmShieldingCalculator.Calculate(new NmBarrierInputs(Array.Empty<NmSourceInput>(), "Lead", 1, 0.1)).Problem);
        Assert.Contains("occupancy", Calc(t: 0, s: Patient()).Problem!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no Wood transmission data for F-18", Calc("Wood", s: Patient()).Problem);
        Assert.Contains("'Other'", Calc("Other", s: Patient()).Problem);
    }

    [Fact]
    public void Nm_sources_come_from_the_floorplan()
    {
        var m = new FloorplanModel();
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0 };
        m.Walls.Add(wall);
        Assert.Null(m.NmSourcesFor(wall));
        m.Sources.Add(new FloorplanSource
        {
            X = 1, Y = 2, Label = "Uptake 1", Kind = FloorplanSourceKinds.NmSourceLocation, Nuclide = "F-18", ActivityMBq = 370,
            PatientsPerWeek = 30, DelayHours = 0.1, HoursAtLocation = 1, BodyTransmission = 0.6, VoidsBeforeArriving = true
        });
        m.Sources.Add(new FloorplanSource { X = 5, Y = 1, Label = "Hot lab", Nuclide = "Tc-99m", IsVial = true });
        var s = m.NmSourcesFor(wall)!;
        Assert.Equal(2, s.Count);
        Assert.Equal(new NmSourceInput("Uptake 1", "F-18", 370, 30, 0.1, 1, false, 0.6, true, 2.3), s[0] with { Distance = Math.Round(s[0].Distance, 9) });
        Assert.True(s[1].IsVial);

        var copy = FloorplanModel.FromJson(m.ToJson());
        Assert.Equal("F-18", copy.Sources[0].Nuclide);
        Assert.Equal(0.6, copy.Sources[0].BodyTransmission);
        Assert.True(copy.Sources[0].VoidsBeforeArriving);
        Assert.True(copy.Sources[1].IsVial);
    }

    [Fact]
    public void The_data_file_can_set_a_dose_rate_constant()
    {
        var file = new { Nuclides = new object[] { new { Name = "Tc-99m", DoseRateConstant = 0.0203 } } };
        try
        {
            File.WriteAllText(RadionuclideDataService.FilePath, JsonSerializer.Serialize(file));
            RadionuclideDataService.Reload();
            var tc = RadionuclideDataService.Get("Tc-99m")!;
            Assert.Equal(0.0203, tc.DoseRateConstant);
            Assert.False(tc.DoseRateFromAirKerma);
            Assert.Contains("user-entered", tc.DoseRateConstantSource);
            Assert.True(tc.HasUserEnteredValues);
        }
        finally
        {
            File.Delete(RadionuclideDataService.FilePath);
            RadionuclideDataService.Reload();
        }
    }

    [Fact]
    public void A_weekly_goal_no_practical_thickness_can_meet_is_reported_as_such()
    {
        var r = Calc("Concrete", t: 1, p: 0.1, s: Patient(mbq: 1e100, n: 1e100, d: 1));
        Assert.False(r.Ok);
        Assert.Null(r.RequiredThickness);
        Assert.Contains("No practical thickness of Concrete meets the weekly goal", r.Problem);
    }

    [Fact]
    public void An_hourly_limit_no_practical_thickness_can_meet_is_reported_even_when_the_weekly_goal_is_easy()
    {
        // A tiny occupancy makes the weekly goal trivial; the worst hour is not scaled by T.
        var r = Calc("Concrete", t: 1e-110, p: 0.05, hourly: true, s: Patient(mbq: 1e100, n: 1, d: 1));
        Assert.False(r.Ok);
        Assert.Contains("meets 0.02 mSv in any hour", r.Problem);

        var weeklyOnly = Calc("Concrete", t: 1e-110, p: 0.05, hourly: false, s: Patient(mbq: 1e100, n: 1, d: 1));
        Assert.True(weeklyOnly.Ok, weeklyOnly.Problem);
        Assert.Equal(0, weeklyOnly.RequiredThickness!.Value);
    }
}
