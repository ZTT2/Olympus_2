using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.ViewModels;

/// <summary>
/// Dose reports worked on in the Site Workspace (DOS-06): New Dose Report on the Dosimetry tab, and Edit / Duplicate on a
/// report's details, open the Dosimetry page's editor in the record area (<see cref="HostInRecord"/>), in its own editor frame
/// whose Back returns to the record. Saving reloads the record and selects the report.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>Dose reports can be added and changed here: the same rule as the Dosimetry page.</summary>
    private static bool CanEditDose => HomeViewModel.CanOpenPhysicistApplications;

    /// <summary>Opens the dose report editor for a new report at the site (<paramref name="existing"/> null), or to edit or copy one.</summary>
    internal void OpenDoseEditor(DoseReport? existing, bool copy = false)
    {
        if (IsHostingEditor || _record is not { } r || !CanEditDose) return;
        var units = r.AllSiteUnits;
        // The presets, the site's reports (the patient's earlier ones, DOS.02) and the levels in force are read once, as the editor opens.
        IReadOnlyList<DoseExamPreset> presets = Array.Empty<DoseExamPreset>();
        IReadOnlyList<DoseReport> siteReports = Array.Empty<DoseReport>();
        var levels = DoseLevelTable.Empty;
        Attempt(() =>
        {
            presets = DoseExamPresets.GetAll();
            siteReports = DoseReports.ForSites(new[] { r.Site.SiteID ?? 0 });
            levels = DoseNotificationLevels.ReadTable();
        }, "Couldn't read the exam presets and the site's dose reports.");
        var editor = new DoseReportEditorViewModel(Dialog, r.Site, units, existing, copy)
        {
            UnitsOf = _ => units,
            ProtocolsOf = id => ClinicalProtocols.GetForUnit(id),
            TubeOutputOf = Models.Testing.MeasuredUnitValues.LastTubeOutput,
            DisplayFactorOf = Models.Dosimetry.DisplayFactors.For,
            HostBackText = "Back to " + RecordTitle,
            Presets = presets,
            EarlierReportsOf = (siteId, mrn) => siteReports.Where(x => x.SiteId == siteId && string.Equals(x.PatientMrn.Trim(), mrn, StringComparison.OrdinalIgnoreCase)).ToList(),
            LevelsFor = (siteId, examType) => levels.For(siteId, examType)
        };
        editor.HostClose = saved =>
        {
            EndHosting();
            if (!saved) return;
            NotifyUser("Dosimetry", existing is null || copy ? "Report added" : "Report saved");
            if (editor.SavedId is { } id)
                _pending = ((r.Site.SiteID!.Value, r.Unit?.id), WorkspaceTabKind.DoseReports, Services.SiteWorkspaceRequest.DoseKey(id));
            ReloadRecord();
        };
        HostInRecord(editor, editor.HostBackText, () => editor.CancelCommand.Execute(null), ownBack: true);
    }
}
