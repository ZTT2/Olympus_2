using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Design assumptions versus actual use (SHD.05): on an Approved design whose unit's dose monitoring shows more use than the design
/// assumed, a banner with Start Re-review (a new revision) and Dismiss. A dismissal is kept on this computer until the use grows by
/// another 10 %.
/// </summary>
public partial class ShieldingViewModel
{
    /// <summary>The local AppSettings key of dismissed warnings: "designId:actual" pairs joined by ";".</summary>
    internal const string ActualUseDismissedKey = "ShieldingActualUseDismissed";

    /// <summary>"Used more than designed: …", or null.</summary>
    [ObservableProperty] private string? _actualUseNotice;

    private ActualUseCheck? _actualUse;

    /// <summary>Reads the dose monitoring studies of the selected unit (tests replace it).</summary>
    internal Func<int, IReadOnlyList<DoseMonitoringStudy>> ReadUnitStudies { get; set; } = unitId => DoseMonitoringStudies.ForUnits([unitId]);

    private void RefreshActualUseNotice(ShieldingDesign? design)
    {
        ActualUseNotice = null;
        _actualUse = null;
        if (design is not { Status: "Approved", DesignID: { } id } || design.UnitID is not { } unitId) return;
        IReadOnlyList<DoseMonitoringStudy> studies = Array.Empty<DoseMonitoringStudy>();
        if (Attempt(() => studies = ReadUnitStudies(unitId), "Could not read the dose monitoring studies.") is not null) return;
        if (ShieldingActualUse.Check(design, studies) is not { Exceeds: true } check || IsDismissed(id, check.Actual)) return;
        _actualUse = check;
        ActualUseNotice = ShieldingActualUse.Notice(design, studies);
    }

    private static Dictionary<int, double> Dismissed()
    {
        var map = new Dictionary<int, double>();
        string? text = null;
        try { text = AppSettings.Get(ActualUseDismissedKey); }
        catch (Microsoft.Data.Sqlite.SqliteException e) { LogService.Warn("Could not read the dismissed workload warnings", e); }
        foreach (var pair in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                                  && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var actual))
                map[id] = actual;
        }

        return map;
    }

    /// <summary>Dismissed for this design, unless the use has grown by more than the margin since.</summary>
    private static bool IsDismissed(int designId, double actual) =>
        Dismissed().TryGetValue(designId, out var then) && actual <= then * (1 + ShieldingActualUse.Margin);

    [RelayCommand]
    private void DismissActualUse()
    {
        if (SelectedDesign?.DesignID is not { } id || _actualUse is not { } check) return;
        var map = Dismissed();
        map[id] = check.Actual;
        var text = string.Join(";", map.Select(p => $"{p.Key.ToString(CultureInfo.InvariantCulture)}:{p.Value.ToString(CultureInfo.InvariantCulture)}"));
        if (Attempt(() =>
            {
                using var connection = Db.Open();
                AppSettings.Set(connection, ActualUseDismissedKey, text);
            }, "Could not dismiss the warning.") is { } problem)
        {
            NotifyUser("Shielding", problem, false);
            return;
        }

        ActualUseNotice = null;
        _actualUse = null;
    }

    /// <summary>Start Re-review: a new Draft revision of the approved design, opened for editing.</summary>
    [RelayCommand]
    private void StartActualUseReview()
    {
        if (GlobalConfig.currentUser is { } user && !ClientAccess.CanEdit(user)) return;
        if (SelectedDesign?.DesignID is not { } id || SelectedSite is not { } site || SelectedUnit is not { } unit) return;
        var newId = 0;
        if (!Try("Shielding", () => newId = ShieldingManager.NewRevision(id), failure: "Could not start a new revision.")) return;
        _selectDesignAfterLoad = newId;
        RefreshCountsAndDesigns();
        if (LoadDesign(newId) is not { } revision) return;
        OpenEditor(ShieldingEditorMode.Edit, site, unit, revision, "Shielding design saved");
        NotifyUser("Shielding", $"Revision {revision.Revision?.ToString(CultureInfo.CurrentCulture)} created as a draft for the re-review.");
    }
}
