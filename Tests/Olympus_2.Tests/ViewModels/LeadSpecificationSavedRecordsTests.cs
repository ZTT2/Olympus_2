using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Saved verifications and the lead-specification rule (WP-01c, D125): a Complete or Signed verification shows its stored
/// results when opened and is listed for review with the new result beside them (wrong passes first, never saved); a
/// Draft recalculates and says so only when the rule changed a result.
/// </summary>
[Collection("Shielding constants")]
public class LeadSpecificationSavedRecordsTests
{
    public LeadSpecificationSavedRecordsTests() => ShieldingConstantsService.Reload();

    private sealed class Fixture : IDisposable
    {
        public required TestDatabase Db { get; init; }
        public required Sites Site { get; init; }
        public required Units Unit { get; init; }
        public required ShieldingDesign Design { get; init; }

        public ShieldingVerificationEditorViewModel Editor(int id) =>
            new(new DialogManager(), Site, Unit, Design, ShieldingVerificationManager.Get(id));

        public void Dispose()
        {
            GlobalConfig.currentUser = null;
            Db.Dispose();
        }
    }

    private static Fixture Create()
    {
        var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (site, unit) = db.AddSiteAndUnit();
        var floorplan = new FloorplanModel();
        floorplan.Walls.Add(new FloorplanWall { Id = "w1", X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North" });
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
            CalculationMethod = ShieldingOptions.MethodRadiographic, BeamKvp = 100, FloorplanData = floorplan.ToJson(),
            Barriers = { new ShieldingBarrier { Name = "North", WallId = "w1", BarrierType = "Secondary", Material = "Concrete", SpecifiedThickness = "2 mm Pb" } }
        });
        return new Fixture { Db = db, Site = site, Unit = unit, Design = ShieldingManager.GetDesign(id)! };
    }

    /// <summary>
    /// A saved verification of the North wall measured at <paramref name="wallMm"/> mm of concrete with <paramref name="nuclide"/>,
    /// holding <paramref name="storedResult"/> as the old rule stored it (or the current rule's results when null).
    /// </summary>
    private static int Save(Fixture f, string status, string nuclide, double wallMm, string? storedResult, bool sign = false)
    {
        var v = new ShieldingVerification
        {
            DesignId = f.Design.DesignID!.Value, UnitId = f.Unit.id!.Value, Date = new DateTime(2026, 11, 7), Method = VerificationMethods.CheckSource,
            SourceNuclide = nuclide, ReadingUnit = ReadingUnits.MicroGrayPerHour, DetectionMode = DetectionModes.Rate,
            Barriers = ShieldingVerificationManager.BarriersFromDesign(f.Design)
        };
        var energy = ShieldingVerificationCalculator.EnergyFor(v, out _)!;
        v.Points.Add(new ShieldingVerificationPoint { BarrierKey = "w1", Label = "N1", OpenReading = 1000, ShieldedReading = 1000 * energy.Transmission("Concrete", wallMm)!.Value });
        ShieldingVerificationCalculator.Evaluate(v, f.Design);
        if (storedResult is not null)
        {
            var p = v.Points[0];
            p.Result = storedResult;
            p.ResultReason = "Stored by the old rule.";
            v.Barriers[0].Result = v.Barriers[0].ThicknessResult = storedResult;
            v.Barriers[0].ResultReason = "Stored by the old rule.";
            v.Result = storedResult;
            v.ResultReason = "Stored by the old rule.";
        }

        v.Status = status;
        ShieldingVerificationManager.Save(v);
        if (sign) ShieldingVerificationManager.Sign(v.Id!.Value, "Dr Physicist", null, DateTime.UtcNow);
        return v.Id!.Value;
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_complete_or_signed_verification_shows_its_stored_result_when_opened(bool signed)
    {
        using var f = Create();
        var id = Save(f, VerificationStatuses.Complete, "I-131", 70, VerificationResults.Pass, sign: signed);

        var vm = f.Editor(id);

        Assert.Equal(VerificationResults.Pass, vm.OverallResult);
        Assert.Equal(VerificationResults.Pass, vm.Barriers.Single().Result);
        Assert.Equal(VerificationResults.Pass, vm.Barriers.Single().Points.Single().Result);
        Assert.Equal("Stored by the old rule.", vm.Barriers.Single().Points.Single().ResultReason);
        Assert.Equal("Saving or amending this verification re-evaluates it: a lead specification on a non-lead barrier is now converted " +
                     "to the check energy (North: Pass → Fail).", vm.InfoMessage);
        Assert.False(vm.IsDirty);
        var stored = ShieldingVerificationManager.Get(id)!;
        Assert.Equal(VerificationResults.Pass, stored.Result);
        Assert.Equal(VerificationResults.Pass, stored.Points.Single().Result);
        Assert.True(vm.Barriers.Single().HasLeadSpecificationHint);
    }

    [AvaloniaFact]
    public void Completing_an_opened_complete_verification_stores_the_new_result()
    {
        using var f = Create();
        var id = Save(f, VerificationStatuses.Complete, "I-131", 70, VerificationResults.Pass);
        var vm = f.Editor(id);

        vm.CompleteCommand.Execute(null);

        Assert.Null(vm.ValidationMessage);
        Assert.Equal(VerificationResults.Fail, ShieldingVerificationManager.Get(id)!.Result);
        Assert.Equal(VerificationResults.Fail, vm.OverallResult);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_complete_or_signed_verification_the_rule_does_not_change_shows_no_notice(bool signed)
    {
        using var f = Create();
        var id = Save(f, VerificationStatuses.Complete, "I-131", 70, storedResult: null, sign: signed);

        var vm = f.Editor(id);

        Assert.Equal(VerificationResults.Fail, vm.OverallResult);
        Assert.Null(vm.InfoMessage);
    }

    [AvaloniaFact]
    public void A_draft_recalculates_and_says_so_when_the_rule_changed_a_result()
    {
        using var f = Create();
        var id = Save(f, VerificationStatuses.Draft, "I-131", 70, VerificationResults.Pass);

        var vm = f.Editor(id);

        Assert.Equal(VerificationResults.Fail, vm.OverallResult);
        Assert.Equal(ShieldingVerificationEditorViewModel.LeadSpecificationRecalculatedNotice, vm.InfoMessage);
        Assert.Equal(VerificationResults.Pass, ShieldingVerificationManager.Get(id)!.Result);   // nothing saved on opening
    }

    [AvaloniaFact]
    public void A_draft_the_rule_does_not_change_shows_no_notice()
    {
        using var f = Create();
        var id = Save(f, VerificationStatuses.Draft, "I-131", 70, storedResult: null);

        var vm = f.Editor(id);

        Assert.Equal(VerificationResults.Fail, vm.OverallResult);
        Assert.Null(vm.InfoMessage);
    }

    [AvaloniaFact]
    public void The_review_lists_complete_and_signed_verifications_wrong_passes_first_and_saves_nothing()
    {
        using var f = Create();
        var right = Save(f, VerificationStatuses.Complete, "Tc-99m", 130, VerificationResults.Fail);      // old rule failed a correct wall
        var wrong = Save(f, VerificationStatuses.Complete, "I-131", 70, VerificationResults.Pass, sign: true);
        Save(f, VerificationStatuses.Draft, "I-131", 70, VerificationResults.Pass);                     // drafts are not listed
        Save(f, VerificationStatuses.Complete, "I-131", 70, storedResult: null, sign: true);            // the rule changes nothing: not listed

        var entries = LeadSpecificationReview.ScanVerifications();

        Assert.Equal(new[] { wrong, right }, entries.Select(e => e.VerificationId));
        Assert.True(entries[0].WrongPass);
        Assert.Equal((VerificationResults.Pass, VerificationResults.Fail), (entries[0].StoredResult, entries[0].NewResult));
        Assert.Equal((VerificationResults.Fail, VerificationResults.Pass), (entries[1].StoredResult, entries[1].NewResult));
        Assert.Equal(VerificationResults.Pass, ShieldingVerificationManager.Get(wrong)!.Result);
        Assert.Equal(VerificationResults.Fail, ShieldingVerificationManager.Get(right)!.Result);

        var dialog = new ShieldingLeadEquivalentReviewViewModel(new DialogManager());
        Assert.True(dialog.HasLeadSpecifications);
        Assert.False(dialog.ShowEmpty);
        Assert.Equal(new[] { true, false }, dialog.LeadSpecifications.Select(r => r.WrongPass));
        Assert.Equal("2 mm Pb on Concrete", dialog.LeadSpecifications[0].SpecificationText);
        Assert.Contains("Signed", dialog.LeadSpecifications[0].Title);

        var page = new ShieldingViewModel();
        Assert.Equal(2, page.LeadEquivalentReviewCount);
    }

    [Fact]
    public void The_design_editor_hints_at_a_lead_specification_on_a_non_lead_barrier()
    {
        var row = BarrierRowViewModel.From(new ShieldingBarrier { Name = "North", Material = "Concrete", Thickness = "2 mm Pb" });
        Assert.True(row.HasLeadSpecificationHint);
        Assert.EndsWith(LeadSpecification.Hint, row.SpecifiedThicknessTip);

        row.Material = "Lead";
        Assert.False(row.HasLeadSpecificationHint);
        row.Material = "Concrete";
        row.SpecifiedThickness = "130 mm";
        Assert.False(row.HasLeadSpecificationHint);
        Assert.DoesNotContain(LeadSpecification.Hint, row.SpecifiedThicknessTip);
    }

    [Fact]
    public void Reviewing_a_verification_evaluates_a_copy()
    {
        using var f = Create();
        var id = Save(f, VerificationStatuses.Complete, "I-131", 70, VerificationResults.Pass);
        var stored = ShieldingVerificationManager.Get(id)!;

        var entry = LeadSpecificationReview.Review(stored, f.Design).Single();

        Assert.Equal(VerificationResults.Fail, entry.NewResult);
        Assert.Equal(VerificationResults.Pass, stored.Result);
        Assert.Equal(VerificationResults.Pass, stored.Points.Single().Result);
        Assert.Equal(VerificationResults.Pass, stored.Barriers.Single().Result);
    }
}
