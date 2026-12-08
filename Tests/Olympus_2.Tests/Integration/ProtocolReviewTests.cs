using System.Text;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>Annual protocol reviews: recording the snapshot, reading it back, the dialog's comparison and exports, and the Protocols tab's button.</summary>
public class ProtocolReviewTests
{
    private static readonly DateTime Today = new(2026, 12, 8);

    private static Units AddCt(Sites site, string serial)
    {
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = Modalities.CT, Make = "Siemens", Model = "M", SerialNumber = serial, Room = "1", Department = "Radiology"
        });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    private static Dictionary<string, string?> Row(params (string Key, string? Value)[] values) => values.ToDictionary(v => v.Key, v => v.Value);

    private static ClinicalProtocolDraft Ct(string name, string kvp, string status = ClinicalProtocolStatus.Active) =>
        new(ClinicalProtocolKind.Ct, name, "Head", "Adult", status, "adultHead", new Dictionary<string, string?> { ["contrast"] = "None" },
            new[] { Row(("row", "scan"), ("scanMode", "Helical"), ("kvp", kvp), ("ctdivol", "55")), Row(("row", "recon"), ("name", "Axial"), ("thickness", "5")) }, null);

    [Fact]
    public void Recording_a_review_keeps_the_protocols_as_they_are_and_marks_those_in_use_reviewed()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var unit = AddCt(site, "CT-R1");
        var head = ClinicalProtocols.AddToUnit(unit.id!.Value, Ct("Routine Head", "120"));
        var old = ClinicalProtocols.AddToUnit(unit.id!.Value, Ct("Old Head", "140", ClinicalProtocolStatus.Retired));

        var id = ProtocolReviews.Record(unit.id!.Value, ClinicalProtocolKind.Ct, Today.AddDays(-2), "  A. Physicist ", "All checked.", Today);
        ClinicalProtocols.Update(head, ClinicalProtocolDraft.From(ClinicalProtocols.Find(head)!) with { Name = "Routine Head 2" });   // the review keeps the old name

        var review = Assert.Single(ProtocolReviews.ForUnit(unit.id!.Value));
        Assert.Equal(id, review.Id);
        Assert.Equal((Today.AddDays(-2), "A. Physicist", "All checked."), (review.ReviewDate, review.Reviewer, review.Notes));
        Assert.Equal(new[] { "Old Head", "Routine Head" }, review.Protocols.Select(p => p.Name).Order().ToArray());
        var snap = review.Protocols.Single(p => p.Name == "Routine Head");
        Assert.Equal("120", CtScans.Read(snap.ToProtocol(ClinicalProtocolKind.Ct)).Single()["kvp"]);
        Assert.Equal("None", snap.Values["contrast"]);
        Assert.Equal("adultHead", snap.AcrProtocol);
        Assert.True(review.Protocols.Single(p => p.Name == "Old Head").IsRetired);
        Assert.Equal(Today.AddDays(-2), ClinicalProtocols.Find(head)!.ReviewedDate);
        Assert.Null(ClinicalProtocols.Find(old)!.ReviewedDate);                               // retired: not marked reviewed
    }

    [Fact]
    public void A_review_needs_a_reviewer_and_a_date_not_in_the_future_and_goes_with_its_unit()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var unit = AddCt(site, "CT-R2");
        Assert.Throws<ArgumentException>(() => ProtocolReviews.Record(unit.id!.Value, ClinicalProtocolKind.Ct, Today, " ", null, Today));
        Assert.Throws<ArgumentException>(() => ProtocolReviews.Record(unit.id!.Value, ClinicalProtocolKind.Ct, Today.AddDays(1), "A", null, Today));
        Assert.Throws<InvalidOperationException>(() => ProtocolReviews.Record(999_999, ClinicalProtocolKind.Ct, Today, "A", null, Today));
        ProtocolReviews.Record(unit.id!.Value, ClinicalProtocolKind.Ct, Today, "A", null, Today);
        Assert.Single(ProtocolReviews.ForUnit(unit.id!.Value));

        EquipmentManager.DeleteUnit(unit.id);
        Assert.Empty(ProtocolReviews.ForUnit(unit.id!.Value));
    }

    [Fact]
    public void A_snapshot_survives_the_round_trip_and_unreadable_text_holds_none()
    {
        var snap = new ProtocolSnapshot("Head", "Head", null, ClinicalProtocolStatus.Draft, null, new Dictionary<string, string?> { ["level"] = "60" },
            new IReadOnlyDictionary<string, string?>[] { Row(("row", "scan"), ("kvp", "120")) });
        var back = Assert.Single(ProtocolReviews.FromJson(ProtocolReviews.ToJson(new[] { snap })));
        Assert.Equal(("Head", "Head", null, ClinicalProtocolStatus.Draft), (back.Name, back.BodyRegion, back.PatientGroup, back.Status));
        Assert.Equal("60", back.Values["LEVEL"]);                                              // keys read case-insensitively
        Assert.Equal("120", back.Series.Single()["kvp"]);
        Assert.Empty(ProtocolReviews.FromJson("not json"));
        Assert.Empty(ProtocolReviews.FromJson(null));
    }

    [Fact]
    public void The_baseline_is_the_latest_review_before_today_else_the_only_one()
    {
        var older = new ProtocolReview(1, 1, ClinicalProtocolKind.Ct, Today.AddYears(-1), "A", null, Array.Empty<ProtocolSnapshot>(), null);
        var todays = older with { Id = 2, ReviewDate = Today };
        Assert.Same(older, AnnualProtocolReviewViewModel.DefaultBaseline(new[] { todays, older }, Today));
        Assert.Same(todays, AnnualProtocolReviewViewModel.DefaultBaseline(new[] { todays }, Today));
        Assert.Null(AnnualProtocolReviewViewModel.DefaultBaseline(Array.Empty<ProtocolReview>(), Today));
    }

    [AvaloniaFact]
    public async Task The_dialog_compares_with_last_years_review_records_this_years_and_saves_the_CSV_and_PDF()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var unit = AddCt(site, "CT-R3");
        var head = ClinicalProtocols.AddToUnit(unit.id!.Value, Ct("Routine Head", "120"));
        ProtocolReviews.Record(unit.id!.Value, ClinicalProtocolKind.Ct, Today.AddYears(-1), "A. Physicist", "Last year", Today.AddYears(-1));
        var p = ClinicalProtocols.Find(head)!;
        ClinicalProtocols.Update(head, ClinicalProtocolDraft.From(p) with
        {
            Series = new[] { Row(("row", "scan"), ("scanMode", "Helical"), ("kvp", "100"), ("ctdivol", "55")) }
        });
        ClinicalProtocols.AddToUnit(unit.id!.Value, Ct("Sinus", "100"));

        var vm = new AnnualProtocolReviewViewModel(new DialogManager(), unit, ClinicalProtocolKind.Ct, canEdit: true, () => Today);
        Assert.Equal(Today.AddYears(-1), vm.Baseline!.ReviewDate);
        Assert.True(vm.HasBaselineNotes);
        Assert.Equal(new[] { ProtocolReviewChange.Changed, ProtocolReviewChange.Added },
            vm.Rows.OrderBy(r => r.Name).Select(r => r.Change).ToArray());
        Assert.Equal("-20", vm.Rows.Single(r => r.Name == "Routine Head").Values.Single(v => v.Key == "kvp").DeltaText);

        vm.StartRecordCommand.Execute(null);
        vm.Reviewer = "";
        vm.SaveReviewCommand.Execute(null);
        Assert.Equal("Enter who reviewed the protocols.", vm.Message);
        vm.Reviewer = "B. Physicist";
        vm.Notes = "This year";
        vm.SaveReviewCommand.Execute(null);
        Assert.True(vm.Recorded);
        Assert.False(vm.IsRecording);
        Assert.Equal(2, vm.Reviews.Count);
        Assert.Equal(Today.AddYears(-1), vm.Baseline!.ReviewDate);                           // still compared with last year's
        Assert.Equal(Today, ClinicalProtocols.Find(head)!.ReviewedDate);

        var saved = new Dictionary<string, byte[]>();
        vm.SaveFile = async (_, name, _, produce) =>
        {
            saved[name] = await produce();
            return name;
        };
        await vm.SaveCsvCommand.ExecuteAsync(null);
        await vm.SavePdfCommand.ExecuteAsync(null);
        var csv = Encoding.UTF8.GetString(saved.Single(s => s.Key.EndsWith(".csv", StringComparison.Ordinal)).Value);
        Assert.Contains("Routine Head", csv);
        var pdf = saved.Single(s => s.Key.EndsWith(".pdf", StringComparison.Ordinal)).Value;
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.EndsWith("_Protocol Review_2026-12-08.pdf", saved.Keys.Single(k => k.EndsWith(".pdf", StringComparison.Ordinal)));

        vm.OnlyChanges = true;
        Assert.Equal(2, vm.Rows.Count);
    }

    [AvaloniaFact]
    public void The_Protocols_tab_offers_the_annual_review_to_staff_on_CT_and_MR_units()
    {
        using var db = TestDatabase.Create();
        var (site, other) = db.AddSiteAndUnit();
        var unit = AddCt(site, "CT-R4");
        var tab = new UnitProtocolsViewModel(new DialogManager(), readOnly: false, (_, _, _) => { }, () => Today);
        tab.Load(unit);
        Assert.True(tab.CanOpenAnnualReview);
        tab.Load(other);
        Assert.Equal(ClinicalProtocolFields.KindFor(other.Modality) is not null, tab.CanOpenAnnualReview);

        var client = new UnitProtocolsViewModel(new DialogManager(), readOnly: true, (_, _, _) => { }, () => Today);
        client.Load(unit);
        Assert.False(client.CanOpenAnnualReview);
    }
}
