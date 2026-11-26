using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Services;

/// <summary>"Thickness text re-read" (A15-02, D126): saved text whose old and new readings differ, computed, never stored.</summary>
public class ThicknessTextReviewTests
{
    private static readonly DateTime Today = new(2026, 11, 25);

    private static ShieldingBarrier Barrier(string? thickness = null, string? specified = null, string? required = null) => new()
    {
        WallId = "w1", Name = "North", BarrierType = "Secondary", Material = "Concrete",
        Thickness = thickness, SpecifiedThickness = specified, RequiredByDesigner = required
    };

    private static ShieldingDesign Design(string? status, params ShieldingBarrier[] barriers) =>
        new() { DesignID = 7, Name = "Room 1", Status = status, Barriers = barriers.ToList() };

    private static ShieldingVerification Verification(string status, string spec) => new()
    {
        Id = 3, DesignId = 7, UnitId = 1, Date = Today, Method = VerificationMethods.CheckSource, SourceNuclide = "Cs-137",
        Status = status, Barriers = [new ShieldingVerificationBarrier { BarrierKey = "w1", BarrierName = "North", Material = "Lead", SpecifiedThickness = spec }]
    };

    [Theory]
    [InlineData("8 CMU", ThicknessTextChange.Unreadable)]
    [InlineData("1.5 metres", ThicknessTextChange.Unreadable)]
    [InlineData("2 in gypsum, lead-lined door", ThicknessTextChange.LeadChanged)]
    [InlineData("1.5 mm Pb + 2 mm", ThicknessTextChange.Unreadable)]
    public void Text_the_rule_reads_differently_is_re_read(string text, ThicknessTextChange change)
    {
        Assert.True(ThicknessTextReview.IsReRead(text, out var was, out _));
        Assert.NotNull(was);
        var entry = Assert.Single(ThicknessTextReview.ReviewDesign(Design("Approved", Barrier(text))));
        Assert.Equal(change, entry.Change);
        Assert.Equal(ThicknessTextReview.ExistingField, entry.Field);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("6 in concrete")]
    [InlineData("0.8 mm Pb")]
    [InlineData("thick")]
    public void Text_read_the_same_is_not_listed(string? text) =>
        Assert.False(ThicknessTextReview.IsReRead(text, out _, out _));

    [Fact]
    public void Every_design_field_is_reviewed_but_a_draft_is_not()
    {
        var barrier = Barrier("8 CMU", "1.5 metres", "2 in gypsum, lead-lined door");
        var entries = ThicknessTextReview.ReviewDesign(Design("Approved", barrier));
        Assert.Equal([ThicknessTextReview.ExistingField, ThicknessTextReview.SpecifiedField, ThicknessTextReview.RequiredField],
            entries.Select(e => e.Field));
        Assert.All(entries, e => Assert.Equal(("w1", 7, (int?)null), (e.BarrierKey, e.DesignId, e.VerificationId)));

        Assert.Empty(ThicknessTextReview.ReviewDesign(Design("Draft", barrier)));
        Assert.Null(ThicknessTextReview.NoteFor(Design("Draft", barrier), barrier, Today));
    }

    [Fact]
    public void The_note_says_what_the_text_was_read_as_and_is_now()
    {
        var c = System.Globalization.CultureInfo.CurrentCulture;
        Assert.Equal($"Thickness text re-read {Today.ToString("d", c)} (software correction): '8 CMU' was read as 80 mm, now unreadable",
            ThicknessTextReview.Note(Today, "8 CMU", ThicknessTextReview.ReadLegacy("8 CMU"), ThicknessTextReview.Read("8 CMU")));
        var lead = ThicknessTextReview.Note(Today, " 2 in gypsum, lead-lined door ", new ThicknessValue(50.8, true), new ThicknessValue(50.8, false));
        Assert.EndsWith($"'2 in gypsum, lead-lined door' was read as {50.8.ToString("0.##", c)} mm Pb, now {50.8.ToString("0.##", c)} mm", lead);
    }

    [Fact]
    public void A_design_barrier_shows_and_prints_the_note()
    {
        var barrier = Barrier("8 CMU");
        var design = Design("Approved", barrier, Barrier("6 in concrete"));
        var display = LeadEquivalentReview.ForDisplay(design, barrier, Today);
        Assert.StartsWith("Thickness text re-read", display.Note);
        Assert.Null(LeadEquivalentReview.ForDisplay(design, design.Barriers[1], Today).Note);

        var note = Assert.Single(ShieldingReportService.CorrectionNotes(design, Today));
        Assert.Same(barrier, note.Barrier);
        Assert.Contains("'8 CMU' was read as 80 mm, now unreadable", note.Note);
        Assert.Empty(ShieldingReportService.CorrectionNotes(Design("Draft", barrier), Today));
    }

    [Fact]
    public void A_complete_or_signed_verification_is_listed_and_a_draft_is_not()
    {
        var entry = Assert.Single(ThicknessTextReview.ReviewVerification(Verification(VerificationStatuses.Complete, "8 CMU")));
        Assert.Equal((3, ThicknessTextReview.SpecifiedField, ThicknessTextChange.Unreadable), (entry.VerificationId!.Value, entry.Field, entry.Change));
        Assert.Single(ThicknessTextReview.ReviewVerification(Verification(VerificationStatuses.Signed, "8 CMU")));
        Assert.Empty(ThicknessTextReview.ReviewVerification(Verification(VerificationStatuses.Draft, "8 CMU")));
        Assert.Empty(ThicknessTextReview.ReviewVerification(Verification(VerificationStatuses.Signed, "1/16 in Pb")));
    }

    [Fact]
    public void The_review_row_shows_the_old_and_new_reading()
    {
        var entry = ThicknessTextReview.ReviewVerification(Verification(VerificationStatuses.Signed, "8 CMU"))[0];
        var row = new ThicknessTextReviewRow(entry, "Room 1");
        Assert.Contains("(#3, Signed) · Room 1 · North", row.Title);
        Assert.Equal("Specified: '8 CMU'", row.FieldText);
        Assert.Equal("80 mm", row.WasText);
        Assert.Equal("unreadable", row.NowText);

        var design = new ThicknessTextReviewRow(ThicknessTextReview.ReviewDesign(Design("Approved", Barrier("8 CMU")))[0], "Room 1");
        Assert.Equal("Room 1 (Approved) · North", design.Title);
    }

    [Fact]
    public void Verification_and_outside_design_reasons_say_why_the_text_cannot_be_read()
    {
        var v = new ShieldingVerification
        {
            DesignId = 1, UnitId = 1, Date = Today, Method = VerificationMethods.CheckSource, SourceNuclide = "Cs-137",
            ReadingUnit = ReadingUnits.MicroGrayPerHour, DetectionMode = ReadingUnits.ModeFor(ReadingUnits.MicroGrayPerHour)
        };
        var b = new ShieldingVerificationBarrier { BarrierKey = "w1", BarrierName = "w1", Material = "Concrete", SpecifiedThickness = "8 CMU" };
        var p = new ShieldingVerificationPoint { BarrierKey = "w1", OpenReading = 100, ShieldedReading = 50 };
        var energy = ShieldingVerificationCalculator.EnergyFor(v, out var problem);
        var e = ShieldingVerificationCalculator.EvaluatePoint(v, b, p, energy, problem, null);
        Assert.Equal(VerificationResults.Incomplete, e.Result);
        Assert.Contains("The specified thickness \"8 CMU\" can't be read: can't read the unit in '8 CMU'.", e.Reason);

        var outside = OutsideDesign.RequirementFrom("1.5 metres", "Lead");
        Assert.False(outside.Ok);
        Assert.Contains("not understood: can't read the unit in '1.5 metres'", outside.Problem);
    }
}
