using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The site and unit tools that lived on the Equipment Manager's old site view (EQM-04) and now sit in the record's ⋯ menu:
/// Site Summary (compare the units by modality), QR labels, the site's test results as a spreadsheet and Delete Site;
/// and a unit's attached reports (Add Report…, Delete…), which were on its Reports tab.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The ⋯ menu's extra site actions (after Regulatory Pack).</summary>
    private IEnumerable<WorkspaceAction> SiteTools(WorkspaceRecordData record)
    {
        var site = record.Site;
        yield return WorkspaceAction.Of("Site Summary…", () => ShowSiteSummary(record, null));
        yield return WorkspaceAction.Of("Preview as Client…", () => OpenElsewhere?.Invoke(DashboardDestination.ClientPreview(site.SiteID)));
        yield return WorkspaceAction.Of("QR Labels…", () => _ = SaveLabels(record.AllSiteUnits.Where(u => !u.IsRetired)
            .OrderBy(u => u.Modality).ThenBy(u => u.Room).ToList(), site.Name ?? "Site"));
        yield return WorkspaceAction.Of("Export Test Results…", () => _ = ExportResults(record.AllSiteUnits, site.Name ?? "Site"));
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser)) yield break;
        yield return WorkspaceAction.Of("Survey Labels…", () => ShowSurveyLabels(record.AllSiteUnits.Where(u => !u.IsRetired)
            .OrderBy(u => u.Modality).ThenBy(u => u.Room).ToList(), site.Name ?? "Site"));
        yield return WorkspaceAction.Of("Reject Analysis…", () => ShowRejectAnalysis(site.Name ?? "Site"));
        yield return WorkspaceAction.Of("Tags…", () => EditTags(site, null));
        yield return WorkspaceAction.Of("Merge Duplicate Site…", () => MergeSite(site));
        yield return WorkspaceAction.Of("Archive Site…", () => ArchiveSite(site));
        yield return WorkspaceAction.Of("Delete Site…", () => DeleteSite(site));
    }

    /// <summary>The ⋯ menu's extra unit actions.</summary>
    private IEnumerable<WorkspaceAction> UnitTools(WorkspaceRecordData record, Units unit)
    {
        yield return WorkspaceAction.Of("Site Summary…", () => ShowSiteSummary(record, unit.Modality));
        yield return WorkspaceAction.Of("QR Label…", () => _ = SaveLabels(new[] { unit }, ExportService.UnitLabel(unit)));
        yield return WorkspaceAction.Of("Export Test Results…", () => _ = ExportResults(new[] { unit }, ExportService.UnitLabel(unit)));
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser)) yield break;
        yield return WorkspaceAction.Of("Survey Label…", () => ShowSurveyLabels(new[] { unit }, ExportService.UnitLabel(unit)));
        yield return WorkspaceAction.Of("Tags…", () => EditTags(record.Site, unit));
        yield return WorkspaceAction.Of("Merge Duplicate Unit…", () => MergeUnit(unit));
    }

    /// <summary>The summary of every unit of a modality at the site (the Equipment Manager's Site Summary).</summary>
    private void ShowSiteSummary(WorkspaceRecordData record, string? modality) =>
        Dialog.CreateDialog(new SiteSummaryViewModel(Dialog, record.Site, record.AllSiteUnits, modality)).Dismissible().Show();

    /// <summary>The repeat and reject analysis of a DR reject log (B3.23); nothing is stored.</summary>
    private void ShowRejectAnalysis(string siteName)
    {
        Dialog.Register<Views.RejectAnalysisView, RejectAnalysisViewModel>();
        Dialog.CreateDialog(new RejectAnalysisViewModel(Dialog, siteName)).Dismissible().Show();
    }

    /// <summary>A QR label sheet (PDF) of the units.</summary>
    private Task SaveLabels(IReadOnlyList<Units> units, string name) => units.Count == 0
        ? Task.CompletedTask
        : TryAsync("QR Labels", async () =>
        {
            var saved = await ExportService.SaveAsync(null, "Save QR labels", LabelSheetService.FileName(name), ExportService.PdfFile,
                () => Task.Run(() => LabelSheetService.GeneratePdf(RecordLinks.UnitLabels(units))));
            if (saved is not null) NotifyUser("QR Labels", $"{units.Count.Plural("label")} saved: {saved}");
        }, failure: "Could not make the QR labels.");

    /// <summary>The control room stickers of the units' last signed tests (Q26).</summary>
    private void ShowSurveyLabels(IReadOnlyList<Units> units, string name) =>
        Try("Survey Labels", () => SurveyLabelsViewModel.Open(Dialog, name, units), failure: "Could not read the signed tests.");

    /// <summary>Every completed result of the units, one row per result (CSV).</summary>
    private Task ExportResults(IReadOnlyList<Units> units, string name)
    {
        var ids = units.Where(u => u.id is not null).Select(u => u.id!.Value).ToList();
        return TryAsync("Export", async () =>
        {
            var saved = await ExportService.SaveAsync(null, "Export test results", $"{GlobalConfig.SafeFileName(name, "Site")}_results.csv",
                ExportService.CsvFile,
                () => Task.Run(() => System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(CsvWriter.Results(ids))).ToArray()));
            if (saved is not null) NotifyUser("Export", $"Saved {saved}");
        }, failure: "Could not export.");
    }

    /// <summary>Add Report… on a unit's Documents tab: attach a report file (survey, acceptance test …) to the unit.</summary>
    private void AddUnitReport(Units unit)
    {
        if (unit.id is null) return;
        Dialog.CreateDialog(new UnitReportEditorViewModel(Dialog, unit))
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                ReloadRecord();
                NotifyUser("Reports", "Report added");
            })
            .Show();
    }

    /// <summary>Delete… on an attached report: asked first, Undo for 10 seconds.</summary>
    private void ConfirmDeleteUnitReport(UnitReport report)
    {
        if (report.Id is not { } id) return;
        Dialog.CreateDialog($"Delete \"{report.Title}\"?", "The report and its file in Olympus will be removed. You can undo for 10 seconds.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(false);
                    SelectedRow = null;
                    DeleteWithUndo("Reports", "UnitReports", id, $"report \"{report.Title}\"",
                        () => UnitReportManager.DeleteReport(report), ReloadRecord, "Could not delete the report.");
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Delete Site…: asked first; refused while the site has units, dose reports or documents; Undo for 10 seconds.</summary>
    private void DeleteSite(Sites site)
    {
        if (site.SiteID is not { } id) return;
        Dialog.CreateDialog("Delete this site?", "The site is deleted with its contacts. You can undo for 10 seconds.")
            .WithPrimaryButton("Delete", () =>
            {
                Dialog.Close(true);
                string? refusal = null;
                if (!Try("Site Workspace", () => refusal = EquipmentManager.SiteDeleteRefusal(id), failure: "Could not delete the site.")) return;
                if (refusal is not null)
                {
                    NotifyUser("Site Workspace", refusal, false);
                    return;
                }

                DeleteWithUndo("Site Workspace", "Sites", id, $"site {site.Name}", () => EquipmentManager.DeleteSite(id), ReloadRecord,
                    "Could not delete the site.");
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }
}
