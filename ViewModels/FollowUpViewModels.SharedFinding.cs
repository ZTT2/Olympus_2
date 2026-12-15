using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Another unit's follow-up for the same finding, as the sheet lists it: the unit, and how that one stands.</summary>
public sealed record SameFindingRow(int IssueId, string UnitText, string State, string Tone);

public sealed partial class IssueRow
{
    /// <summary>How many units have this finding, this one included (set after a read; 0 or 1 = only this one).</summary>
    public int FindingUnits { get; set; }

    public bool HasSharedFinding => FindingUnits > 1;

    /// <summary>"Same finding · 3 units".</summary>
    public string SharedFindingText => $"Same finding · {FindingUnits.Plural("unit")}";
}

// One finding for several units (Q21): Same on Other Units… on the sheet, Raise for Several Units… in the page's menu, and the
// other units' follow-ups of the selected finding. Each stays a follow-up of its own.
public partial class FollowUpsViewModel
{
    /// <summary>The other follow-ups of the selected one's finding (open and resolved).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSameFinding), nameof(SameFindingSummary))]
    private IReadOnlyList<SameFindingRow> _sameFinding = Array.Empty<SameFindingRow>();

    public bool HasSameFinding => SameFinding.Count > 0;

    /// <summary>"Also on 2 other units, 1 still open".</summary>
    public string SameFindingSummary => $"Also on {SameFinding.Count.Plural("other unit")}, {SameFinding.Count(r => r.State == "Open")} still open";

    private int _sameFindingRequest;

    private async Task LoadSameFindingAsync(IssueRow? row)
    {
        var request = ++_sameFindingRequest;
        SameFinding = Array.Empty<SameFindingRow>();
        if (row?.Issue.FindingKey is not { } key) return;
        var own = row.Issue.Id;
        List<SameFindingRow>? found = null;
        if (await AttemptAsync(async () => found = await Loader.Heavy(() =>
            {
                var units = EquipmentManager.GetUnits().Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
                return TestIssues.WithFinding(key).Where(i => i.Id != own)
                    .Select(i => new SameFindingRow(i.Id, units.TryGetValue(i.UnitId, out var u) ? Units.LabelWithSerial(u) : "Unit",
                        i.IsOpen ? "Open" : $"Resolved {i.ResolvedDate!.Value.ToLocalTime().ToIsoDay()}", i.IsOpen ? "Warn" : "Ok")).ToList();
            })) is not null) return;
        if (request == _sameFindingRequest && found is not null) SameFinding = found;
    }

    /// <summary>Counts the units of each finding among the follow-ups read (the list's pill).</summary>
    private void CountSharedFindings()
    {
        var units = _all.Where(r => r.Issue.FindingKey is not null).GroupBy(r => r.Issue.FindingKey!)
            .ToDictionary(g => g.Key, g => g.Select(r => r.Issue.UnitId).Distinct().Count());
        foreach (var row in _all) row.FindingUnits = row.Issue.FindingKey is { } key ? units[key] : 0;
    }

    /// <summary>*Same on Other Units…*: the selected follow-up's finding for the other units it touches.</summary>
    [RelayCommand]
    private void RaiseOnOtherUnits()
    {
        if (CanChange && Selected is { } row) OpenSharedFinding(row.Issue.Id);
    }

    /// <summary>*Raise for Several Units…* (page menu): a new finding, not from a test, for every unit it touches.</summary>
    [RelayCommand]
    private void RaiseForSeveralUnits()
    {
        if (CanEdit) OpenSharedFinding(null);
    }

    private void OpenSharedFinding(int? source)
    {
        Try("Follow-ups", () => SharedFindingViewModel.Open(Dialog, source, SelectedSite?.SiteId, dialog =>
        {
            var ids = dialog.Created;
            UndoOffers.Offer(new ReversibleAction($"Created {ids.Count.Plural("follow-up")}", () =>
            {
                var removed = 0;
                if (!Try("Follow-ups", () => removed = TestIssues.RemoveUnused(ids), failure: "Could not undo that.")) return;
                if (removed < ids.Count) NotifyUser("Follow-ups", $"{(ids.Count - removed).Plural("follow-up")} kept: already told, resolved or in a service call.");
                Reload(keepEdits: true);
            }));
            Reload(keepEdits: true);
        }), failure: "The units could not be read.");
    }
}
