using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Dosimetry as a cross-site lens (DOS-01, 07, 09): masking in lists, the hub hand-off, a new report from All sites.</summary>
public class DosimetryLensTests
{
    [Theory]
    [InlineData("Hernandez, Teresa", "T. H.")]
    [InlineData("Teresa Maria Hernandez", "T. H.")]
    [InlineData("Cher", "C.")]
    [InlineData("  ", "—")]
    [InlineData(null, "—")]
    public void A_listed_patient_shows_as_initials(string? name, string expected) => Assert.Equal(expected, DosePrivacy.Initials(name));

    [Theory]
    [InlineData("PIC-00418831", "•••• 8831")]
    [InlineData("1234", "••••")]
    [InlineData("", "—")]
    public void A_listed_mrn_shows_its_last_four_characters(string mrn, string expected) => Assert.Equal(expected, DosePrivacy.MaskedMrn(mrn));

    [AvaloniaFact]
    public void Open_in_Site_Workspace_hands_the_report_to_the_hub_with_a_return_label()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Cedar Ridge", "SN-C1");
        var id = DoseReports.Save(new DoseReport { SiteId = site.SiteID!.Value, PatientMrn = "MRN-9" });
        var page = new DosimetryViewModel();
        GroupedRows.Select(page.Source, page.Groups, r => r.Report.PatientMrn == "MRN-9");

        var previous = SiteWorkspaceNavigator.OpenHandler;
        SiteWorkspaceRequest? asked = null;
        SiteWorkspaceNavigator.OpenHandler = r => asked = r;
        try
        {
            page.OpenInSiteWorkspaceCommand.NotifyCanExecuteChanged();
            Assert.True(page.OpenInSiteWorkspaceCommand.CanExecute(null));
            page.OpenRowCommand.Execute(null);   // Enter on a row
            Assert.Equal(SiteWorkspaceRequest.DoseReport(site.SiteID!.Value, id) with { ReturnLabel = "Dosimetry · All sites" }, asked);
        }
        finally
        {
            SiteWorkspaceNavigator.OpenHandler = previous;
        }
    }

    [AvaloniaFact]
    public void A_new_report_started_in_All_sites_asks_for_the_site_and_lists_its_units()
    {
        using var db = TestDatabase.Create();
        var (north, northUnit) = db.AddSiteAndUnit("North Clinic", "SN-N1");
        var (south, _) = db.AddSiteAndUnit("South Clinic", "SN-S1");
        var units = new[] { northUnit };
        var editor = new DoseReportEditorViewModel(new ShadUI.DialogManager(), null, Array.Empty<Units>(), null)
        {
            SiteChoices = new[] { north, south },
            UnitsOf = siteId => units.Where(u => u.SiteID == siteId).ToList(),
            PatientMrn = "MRN-1"
        };
        Assert.True(editor.CanChooseSite);
        Assert.True(editor.HasNoUnits);

        editor.SaveCommand.Execute(null);
        Assert.NotNull(editor.SiteError);   // the site is asked first
        Assert.Null(editor.SavedId);

        editor.Site = north;
        Assert.Null(editor.SiteError);
        Assert.Equal(northUnit.id, Assert.Single(editor.Units).Unit.id);
        Assert.Contains("North Clinic", editor.DialogTitle);
    }

    [AvaloniaFact]
    public void Editing_a_report_never_offers_another_site()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var report = new DoseReport { Id = 1, SiteId = site.SiteID!.Value, PatientMrn = "MRN-1" };
        var editor = new DoseReportEditorViewModel(new ShadUI.DialogManager(), site, Array.Empty<Units>(), report) { SiteChoices = new[] { site } };
        Assert.False(editor.CanChooseSite);
    }
    [AvaloniaFact]
    public void An_above_level_report_asks_for_a_follow_up_plan_which_is_saved_on_its_own()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        DoseNotificationLevels.Set(DoseReport.Fluoroscopy, new[] { 1.0 });
        var id = DoseReports.Save(new DoseReport
        {
            SiteId = site.SiteID!.Value, PatientMrn = "F-1", ExamType = DoseReport.Fluoroscopy,
            Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [DoseWorksheet.SkinDose] = 1800 }
        });
        var page = new DosimetryViewModel();
        GroupedRows.Select(page.Source, page.Groups, r => r.Report.PatientMrn == "F-1");
        Assert.True(page.SelectedNeedsFollowUpPlan);

        var report = DoseReports.Get(id)!;
        report.FollowUpPlan = "Skin check at 2 to 4 weeks.";
        DoseReports.Save(report);
        Assert.Equal("Skin check at 2 to 4 weeks.", DoseReports.Get(id)!.FollowUpPlan);
        // The plan may name the patient: the audit keeps only the fact of a change.
        Assert.DoesNotContain(Olympus_2.Models.Audit.AuditTrail.For("DoseReport", id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            e => (e.NewValue ?? string.Empty).Contains("Skin check"));

        page.RefreshCommand.Execute(null);
        Assert.Equal("F-1", page.Selected?.Report.PatientMrn);
        Assert.False(page.SelectedNeedsFollowUpPlan);
        Assert.True(page.Selected!.HasFollowUpPlan);
    }

    [AvaloniaFact]
    public void The_CT_worksheet_compares_the_CTDIvol_with_a_ticked_units_protocol()
    {
        var unit = new Units { id = 5, SiteID = 1, Modality = "CT" };
        var site = new Sites { SiteID = 1, Name = "North Clinic" };
        var report = new DoseReport { Id = 1, SiteId = 1, PatientMrn = "MRN-1", ExamType = DoseReport.Ct, Method = DoseWorksheet.CtDlp, UnitIds = new() { 5 } };
        var head = new ClinicalProtocol(7, 1, 5, null, ClinicalProtocolKind.Ct, "Routine Head", "Head", "Adult", ClinicalProtocolStatus.Active, null,
            new Dictionary<string, string?> { ["level"] = "20" }, Array.Empty<IReadOnlyDictionary<string, string?>>(), null, null, null, DateTime.Today);
        var editor = new DoseReportEditorViewModel(new ShadUI.DialogManager(), site, new[] { unit }, report)
        {
            ProtocolsOf = id => id == 5 ? new[] { head } : Array.Empty<ClinicalProtocol>()
        };
        Assert.True(editor.HasProtocolBox);
        Assert.Single(editor.ProtocolChoices);

        editor.SelectedProtocol = head;
        editor.Fields.First(f => f.Field.Key == "ctdi").Value = "25";
        Assert.Equal("Above reference", editor.ProtocolPill);
        Assert.Contains("Practice level", editor.ProtocolReference);
        editor.Fields.First(f => f.Field.Key == "ctdi").Value = "12";
        Assert.Equal("Within reference", editor.ProtocolPill);
    }
}
