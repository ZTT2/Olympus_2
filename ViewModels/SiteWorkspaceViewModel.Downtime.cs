using System;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Unit downtime (B3.06): an Overview card with the year's days out of service and the Unit Downtime… dialog.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    public const int DowntimeCardLines = 5;

    private OverviewCard? DowntimeCard(WorkspaceRecordData r)
    {
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser) || r.AllSiteUnits.Count == 0 && r.Unit is null) return null;
        var year = r.Today.Year;
        var rows = r.Downtime;
        var total = rows.Sum(d => d.Days);
        var meta = total == 0 ? $"none in {year}" : $"{total} unit-days in {year}";
        return new OverviewCard("Downtime", meta, Array.Empty<OverviewItem>(),
            rows.Take(DowntimeCardLines).Select(d => new WorkspaceFact(d.UnitLabel, d.DaysText, false)).ToList(),
            Array.Empty<ActivityEvent>(), "No days out of service this year. Down marks the practice confirmed, and service calls you flag, show here.",
            new RelayCommand(() => OpenDowntime(r)), ViewAllText: "Manage");
    }

    private void OpenDowntime(WorkspaceRecordData r)
    {
        RegisterIdeaDialogs();
        var units = r.Unit is { } one ? [one] : r.AllSiteUnits.Where(u => !u.IsRetired).ToList();
        Dialog.CreateDialog(new UnitDowntimeViewModel(Dialog, units, r.Unit?.id))
            .Dismissible()
            .WithSuccessCallback(_ => ReloadRecord())
            .WithCancelCallback(ReloadRecord)
            .Show();
    }

    /// <summary>The unit's days out of service this year as a details-pane line (nothing when none).</summary>
    private static System.Collections.Generic.IEnumerable<WorkspaceSection> DowntimeSections(WorkspaceRecordData r, Units unit)
    {
        if (r.Downtime.FirstOrDefault(d => d.UnitId == unit.id) is not { } d) yield break;
        yield return new WorkspaceSection($"Out of service in {r.Today.Year}", [d.DaysText]);
    }
}
