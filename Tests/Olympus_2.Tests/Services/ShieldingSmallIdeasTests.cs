using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>SHD.06 readiness, SHD.07 occupancy suggestions, SHD.08 stock lead sheets, SHD.11 shortfall, SHD.14 plain summary.</summary>
public class ShieldingSmallIdeasTests
{
    [Theory]
    [InlineData(0.3, "1/64 in")]
    [InlineData(0.79, "1/32 in")]
    [InlineData(0.8, "0.04 in")]
    [InlineData(1.58, "1/16 in")]
    [InlineData(1.6, "5/64 in")]
    [InlineData(6.3, "1/4 in")]
    public void Lead_sheet_is_the_thinnest_that_meets_the_requirement(double required, string expected)
    {
        var sheet = LeadSheetStock.NearestFor(required);
        Assert.NotNull(sheet);
        Assert.Equal(expected, sheet!.Nominal);
    }

    [Fact]
    public void Lead_sheet_none_for_nothing_required_and_layers_past_the_thickest()
    {
        Assert.Null(LeadSheetStock.NearestFor(0));
        Assert.Null(LeadSheetStock.SuggestionFor(null));
        Assert.Null(LeadSheetStock.NearestFor(8));
        Assert.Equal(2, LeadSheetStock.LayersFor(8));
        Assert.StartsWith("2 × 1/4 in", LeadSheetStock.SuggestionFor(8));
        Assert.Equal(17.9, LeadSheetStock.NearestFor(1.5)!.KilogramsPerSquareMetre, 1);
    }

    [Theory]
    [InlineData("Control room", 1.0)]
    [InlineData("Corridor", 0.2)]
    [InlineData("Corridor door", 0.125)]
    [InlineData("Public toilet", 0.05)]
    [InlineData("Unattended waiting area", 0.05)]
    [InlineData("Waiting room", 1.0)]
    [InlineData("Stairwell", 0.025)]
    [InlineData("Exam room 2", 0.5)]
    public void Occupancy_is_suggested_from_the_room_name(string name, double expected)
    {
        var s = OccupancySuggestions.For(name);
        Assert.NotNull(s);
        Assert.Equal(expected, s!.Occupancy, 3);
    }

    [Fact]
    public void Occupancy_suggestion_is_null_for_unknown_names_and_agrees_with_the_same_value()
    {
        Assert.Null(OccupancySuggestions.For("Challenge"));
        Assert.Null(OccupancySuggestions.For(null));
        var corridor = OccupancySuggestions.For("Hallway");
        Assert.True(OccupancySuggestions.Agrees(corridor, 0.2));
        Assert.False(OccupancySuggestions.Agrees(corridor, 1));
    }

    [Fact]
    public void Readiness_lists_missing_t_p_source_and_scale()
    {
        var plan = new FloorplanModel { UnderlayPath = "Shielding/plan.png" };
        var wall = new FloorplanWall { Name = "East wall", X2 = 3 };
        plan.Walls.Add(wall);
        var design = new ShieldingDesign
        {
            Barriers =
            [
                new ShieldingBarrier { Name = "East wall", WallId = wall.Id, OccupancyFactor = 1, DesignGoal = 0.02, RequiredThickness = 1 },
                new ShieldingBarrier { Name = "Door", OccupancyFactor = null, DesignGoal = 0.02, Distance = 2 }
            ]
        };

        var items = ShieldingApprovalReadiness.Check(design, plan, hasDrawing: true);
        Assert.Contains(items, i => !i.Ok && i.Text.Contains("No T or P: Door"));
        Assert.Contains(items, i => !i.Ok && i.Text.Contains("No source selected: East wall"));
        Assert.Contains(items, i => !i.Ok && i.Text.Contains("Not calculated: Door"));
        Assert.Contains(items, i => !i.Ok && i.Text.StartsWith("Scale not set"));

        plan.Sources.Add(new FloorplanSource());
        plan.Rescale(1.5);
        design.Barriers[1].OccupancyFactor = 0.2;
        design.Barriers[1].RequiredThickness = 0.5;
        items = ShieldingApprovalReadiness.Check(design, plan, hasDrawing: true);
        Assert.Equal(0, ShieldingApprovalReadiness.Gaps(items));
        Assert.Contains(items, i => i.Ok && i.Text == "Scale set");
    }

    private static ShieldingVerification FailedVerification() => new()
    {
        Id = 7, Status = VerificationStatuses.Complete, Result = VerificationResults.Fail,
        Barriers = [new() { BarrierKey = "w1", BarrierName = "North wall", Result = VerificationResults.Fail, ThicknessResult = VerificationResults.Fail }],
        Points =
        [
            new() { BarrierKey = "w1", Result = VerificationResults.Fail, InferredLeadEquivalent = 1.2, SpecifiedLeadEquivalent = 1.58 },
            new() { BarrierKey = "w1", Result = VerificationResults.Pass, InferredLeadEquivalent = 1.6, SpecifiedLeadEquivalent = 1.58 }
        ]
    };

    [Fact]
    public void Shortfall_states_the_missing_lead_and_a_stock_sheet()
    {
        var v = FailedVerification();
        var s = ShieldingShortfall.For(v, v.Barriers[0]);
        Assert.NotNull(s);
        Assert.Equal(0.38, s!.Shortfall, 3);
        Assert.Contains("short 0.38 mm Pb", s.ShortText);
        Assert.StartsWith("Add at least 0.4 mm Pb", s.RemedyText);
        Assert.Contains("1/64 in", s.RemedyText);
        Assert.Contains("North wall measured 1.2 mm", s.NoticeText("North wall", "Cs-137"));
    }

    [Fact]
    public void Plain_summary_of_a_failed_verification_says_what_to_fix()
    {
        var summary = ShieldingPlainSummary.ForVerification(FailedVerification());
        Assert.False(summary.Passes);
        Assert.StartsWith("The room does not pass: 1 barrier of 1 failed", summary.Headline);
        Assert.Contains(summary.Actions, a => a.StartsWith("Add at least 0.4 mm Pb"));
    }

    [Fact]
    public void Plain_summary_of_a_design_lists_what_to_add()
    {
        var summary = ShieldingPlainSummary.ForDesign(
        [
            new PlainBarrier("North wall", "Corridor", "Lead", true, 1.2, 1.2, true, 0.4, true),
            new PlainBarrier("Door", null, "Lead", true, 0, 0, true, 0, true)
        ]);
        Assert.False(summary.Passes);
        Assert.Contains(summary.Actions, a => a.StartsWith("Add 0.4 mm of lead (Pb) to the North wall (next to the corridor)"));
        Assert.Contains(summary.Findings, f => f == "1 barrier needs no shielding at all.");

        var ok = ShieldingPlainSummary.ForDesign([new PlainBarrier("Door", null, "Lead", true, 1, 1, true, 0, true)]);
        Assert.True(ok.Passes);
    }
}
