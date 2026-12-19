using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Tests.Services;

/// <summary>The rules-based completeness review of a shielding design (B5.28).</summary>
public class ShieldingDesignReviewTests
{
    private static ShieldingBarrier Barrier(string name = "Corridor") => new()
    {
        Name = name, BarrierType = "Secondary", AdjacentArea = name, Material = "Lead", Thickness = "1/16 in", Distance = 3,
        OccupancyFactor = 0.2, DesignGoal = 0.02, RequiredThickness = 0.5
    };

    private static ShieldingDesign Complete() => new()
    {
        Name = "Rad Room", CalculationMethod = ShieldingOptions.MethodRadiographic, PatientsPerWeek = 100, WorkloadPerPatient = 2,
        WorkloadDistribution = "Rad Room (all barriers)", BeamKvp = 100, Barriers = { Barrier() }
    };

    [Fact]
    public void A_complete_radiographic_design_has_no_findings()
    {
        Assert.Empty(ShieldingDesignReview.Check(Complete()));
    }

    [Fact]
    public void Missing_inputs_are_named_per_barrier_and_come_first()
    {
        var d = Complete();
        d.PatientsPerWeek = null;
        d.Barriers[0].OccupancyFactor = null;
        d.Barriers[0].AdjacentArea = null;
        d.Barriers.Add(Barrier("Door"));
        d.Barriers[1].DesignGoal = 0.5;   // unusual, only a note
        var findings = ShieldingDesignReview.Check(d);
        Assert.Contains(findings, f => f.Severity == DesignReviewSeverity.Missing && f.Subject == "Workload" && f.Text.Contains("patients per week"));
        Assert.Contains(findings, f => f.Severity == DesignReviewSeverity.Missing && f.Text.Contains("occupancy factor T is not set"));
        Assert.Contains(findings, f => f.Severity == DesignReviewSeverity.Missing && f.Text.Contains("adjacent area is not named"));
        Assert.Contains(findings, f => f.Severity == DesignReviewSeverity.Note && f.Subject == "Door");
        Assert.Equal(DesignReviewSeverity.Note, findings[^1].Severity);
    }

    [Fact]
    public void A_primary_barrier_needs_a_use_factor_and_values_must_be_in_range()
    {
        var d = Complete();
        d.Barriers[0].BarrierType = "Primary";
        d.Barriers[0].OccupancyFactor = 1.5;
        d.Barriers[0].Distance = 0;
        var findings = ShieldingDesignReview.Check(d);
        Assert.Contains(findings, f => f.Text.Contains("use factor U is not set"));
        Assert.Contains(findings, f => f.Text.Contains("occupancy factor T = 1.5"));
        Assert.Contains(findings, f => f.Text.Contains("distance must be above 0"));
    }

    [Fact]
    public void The_same_area_with_two_occupancies_is_flagged()
    {
        var d = Complete();
        var second = Barrier("Corridor");
        second.OccupancyFactor = 1;
        d.Barriers.Add(second);
        Assert.Contains(ShieldingDesignReview.Check(d), f => f.Severity == DesignReviewSeverity.Check && f.Text.Contains("different occupancy"));
    }

    [Fact]
    public void A_ct_design_needs_procedures_dlp_and_kvp_and_an_outside_design_needs_who_and_which_report()
    {
        var ct = new ShieldingDesign { CalculationMethod = ShieldingOptions.MethodCt, HeadProceduresPerWeek = 10, Barriers = { Barrier() } };
        var findings = ShieldingDesignReview.Check(ct);
        Assert.Contains(findings, f => f.Text.Contains("head DLP"));
        Assert.Contains(findings, f => f.Text.Contains("tube voltage"));

        var outside = new ShieldingDesign { CalculationMethod = ShieldingOptions.MethodOutside, Barriers = { Barrier() } };
        var o = ShieldingDesignReview.Check(outside);
        Assert.Contains(o, f => f.Text.Contains("who made the outside design"));
        Assert.Contains(o, f => f.Text.Contains("report reference"));
        Assert.DoesNotContain(o, f => f.Text.Contains("patients per week"));
    }

    [Fact]
    public void No_barriers_are_reported_and_the_inputs_text_holds_no_names_or_notes()
    {
        var empty = Complete();
        empty.Barriers.Clear();
        Assert.Contains(ShieldingDesignReview.Check(empty), f => f.Text.Contains("no barrier is listed"));

        var d = Complete();
        d.Designer = "Dr Secret";
        d.Notes = "private note";
        var text = ShieldingDesignReview.InputsText(d);
        Assert.DoesNotContain("Secret", text);
        Assert.DoesNotContain("private note", text);
        Assert.DoesNotContain("Rad Room (all", text.Replace(d.WorkloadDistribution!, ""));
        Assert.Contains("adjacent area: Corridor", text);
    }
}
