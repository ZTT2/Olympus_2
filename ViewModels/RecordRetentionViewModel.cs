using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Records;

namespace Olympus_2.ViewModels;

/// <summary>A site or unit an administrator can put a legal hold on.</summary>
public sealed record HoldTarget(int? SiteId, int? UnitId, string Name)
{
    public override string ToString() => Name;
}

/// <summary>One record of the review list, ticked to act on it.</summary>
public sealed partial class RetentionReviewRow : ObservableObject
{
    public RetentionReviewRow(RetentionCandidate candidate) => Candidate = candidate;

    public RetentionCandidate Candidate { get; }
    public string Label => Candidate.Label;
    public string ActionText => Candidate.Action == RetentionRecordTypes.Archive ? "Archive" : "Delete";
    public bool IsHeld => Candidate.HeldBy is not null;
    public bool CanChoose => !IsHeld;
    public string? HeldText => Candidate.HeldBy is { } h ? $"On legal hold: {h.Target}" : null;

    [ObservableProperty] private bool _isChosen;
}

/// <summary>
/// Administration › Practice › Record Retention (B3.28): the rules (how long each kind of record is kept), the legal holds, and the review of
/// what is past its time. Nothing changes until the administrator ticks records, presses Apply and confirms; held records can't be ticked.
/// </summary>
public sealed partial class RecordRetentionViewModel : ViewModelBase
{
    private readonly Func<DateTime> _now;

    public RecordRetentionViewModel(Func<DateTime>? now = null)
    {
        _now = now ?? (() => DateTime.Now);
        RecordTypes = RetentionRecordTypes.All;
        _ruleType = RecordTypes[0];
        Load();
    }

    public IReadOnlyList<RetentionRecordType> RecordTypes { get; }
    public ObservableCollection<RetentionRule> Rules { get; } = [];
    public ObservableCollection<LegalHold> Holds { get; } = [];
    public ObservableCollection<HoldTarget> HoldTargets { get; } = [];
    public ObservableCollection<RetentionReviewRow> Review { get; } = [];

    [ObservableProperty] private RetentionRecordType? _ruleType;
    [ObservableProperty] private string? _ruleState;
    [ObservableProperty] private decimal? _ruleYears = 7;
    [ObservableProperty] private HoldTarget? _holdTarget;
    [ObservableProperty] private string? _holdReason;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private string? _reviewSummary;
    [ObservableProperty] private bool _hasRules;
    [ObservableProperty] private bool _hasHolds;
    [ObservableProperty] private bool _hasReview;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirming))]
    private string? _confirmText;

    public bool IsConfirming => ConfirmText is not null;

    public void Load()
    {
        Rules.Clear();
        foreach (var rule in RecordRetention.Rules()) Rules.Add(rule);
        HasRules = Rules.Count > 0;
        Holds.Clear();
        foreach (var hold in LegalHolds.Active()) Holds.Add(hold);
        HasHolds = Holds.Count > 0;
        if (HoldTargets.Count == 0) LoadTargets();
    }

    private void LoadTargets()
    {
        try
        {
            var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var units = EquipmentManager.GetUnits().ToLookup(u => u.SiteID);
            foreach (var site in sites)
            {
                HoldTargets.Add(new HoldTarget(site.SiteID, null, $"Site: {site.Name}"));
                foreach (var unit in units[site.SiteID].OrderBy(u => u.Modality).ThenBy(u => u.SerialNumber))
                    HoldTargets.Add(new HoldTarget(null, unit.id, $"    Unit: {string.Join(" ", new[] { unit.Modality, unit.Make, unit.Model, unit.SerialNumber }.Where(w => !string.IsNullOrWhiteSpace(w)))}"));
            }
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            // no sites yet: holds on records only
        }
    }

    [RelayCommand]
    private void SaveRule()
    {
        Message = null;
        var years = RuleYears is { } y ? (int?)decimal.ToInt32(decimal.Round(y)) : null;
        if (RecordRetention.Problem(RuleType?.Key, RuleState, years) is { } problem)
        {
            Message = problem;
            return;
        }

        if (Attempt(() => RecordRetention.SaveRule(RuleType!.Key, RuleState, years, _now()), "Could not save the rule.") is { } failed)
        {
            Message = failed;
            return;
        }

        Message = "Rule saved.";
        RuleState = null;
        ClearReview();
        Load();
    }

    [RelayCommand]
    private void RemoveRule(RetentionRule? rule)
    {
        if (rule is null) return;
        Message = Attempt(() => RecordRetention.DeleteRule(rule.Id), "Could not remove the rule.") ?? "Rule removed.";
        ClearReview();
        Load();
    }

    [RelayCommand]
    private void PlaceHold()
    {
        Message = null;
        if (HoldTarget is not { } target)
        {
            Message = "Choose the site or unit to hold.";
            return;
        }

        if (Attempt(() => LegalHolds.Place(target.SiteId, target.UnitId, null, null, HoldReason, _now()), "Could not place the hold.") is { } failed)
        {
            Message = failed;
            return;
        }

        Message = "Hold placed.";
        HoldReason = null;
        HoldTarget = null;
        AfterHoldChange();
    }

    /// <summary>Holds one record of the review list, with the reason in the hold box.</summary>
    [RelayCommand]
    private void HoldRecord(RetentionReviewRow? row)
    {
        if (row is null) return;
        var c = row.Candidate;
        if (Attempt(() => LegalHolds.Place(null, null, c.RecordType, c.Uid ?? throw new InvalidOperationException("This record can't be held on its own: hold its site or unit."),
                HoldReason, _now()), "Could not place the hold.") is { } failed)
        {
            Message = failed;
            return;
        }

        Message = "Hold placed.";
        AfterHoldChange();
    }

    [RelayCommand]
    private void ReleaseHold(LegalHold? hold)
    {
        if (hold is null) return;
        Message = Attempt(() => LegalHolds.Release(hold.Id, _now()), "Could not release the hold.") ?? "Hold released.";
        AfterHoldChange();
    }

    private void AfterHoldChange()
    {
        Load();
        if (HasReview) FindRecords();
    }

    /// <summary>Lists the records past their time; none is ticked.</summary>
    [RelayCommand]
    private void FindRecords()
    {
        ConfirmText = null;
        List<RetentionCandidate> found = [];
        if (Attempt(() => found = RecordRetention.Review(_now().Date), "Could not read the records.") is { } failed)
        {
            Message = failed;
            return;
        }

        Review.Clear();
        foreach (var candidate in found) Review.Add(new RetentionReviewRow(candidate));
        HasReview = true;
        var held = found.Count(c => c.HeldBy is not null);
        ReviewSummary = found.Count == 0 ? (HasRules ? "Nothing is past its retention time." : "Add a rule first.")
            : $"{found.Count.Plural("record")} past their retention time" + (held > 0 ? $"; {held} on legal hold and left alone." : ".");
    }

    [RelayCommand]
    private void ChooseAll()
    {
        foreach (var row in Review.Where(r => r.CanChoose)) row.IsChosen = true;
    }

    /// <summary>The first press asks to confirm, naming what will happen.</summary>
    [RelayCommand]
    private void Apply()
    {
        var chosen = Review.Where(r => r.IsChosen && r.CanChoose).ToList();
        if (chosen.Count == 0)
        {
            Message = "Tick the records to delete or archive first.";
            return;
        }

        var deletes = chosen.Count(r => r.Candidate.Action == RetentionRecordTypes.Delete);
        var archives = chosen.Count - deletes;
        ConfirmText = string.Join(" and ", new[]
        {
            deletes > 0 ? $"delete {deletes.Plural("record")}" : null,
            archives > 0 ? $"archive {archives.Plural("client")}" : null
        }.Where(s => s is not null)) is var what && what.Length > 0
            ? $"This will {what}. A deleted record can't be brought back. Continue?"
            : null;
    }

    [RelayCommand]
    private void CancelApply() => ConfirmText = null;

    [RelayCommand]
    private void ConfirmApply()
    {
        ConfirmText = null;
        var chosen = Review.Where(r => r.IsChosen && r.CanChoose).Select(r => r.Candidate).ToList();
        RetentionOutcome? outcome = null;
        if (Attempt(() => outcome = RecordRetention.Apply(chosen, _now().Date, _now()), "Could not apply the schedule.") is { } failed)
        {
            Message = failed;
            return;
        }

        var done = $"Deleted {outcome!.Deleted}, archived {outcome.Archived}.";
        Message = outcome.Skipped.Count == 0 ? done : done + " Left: " + string.Join(" ", outcome.Skipped);
        FindRecords();
    }

    private void ClearReview()
    {
        Review.Clear();
        HasReview = false;
        ReviewSummary = null;
        ConfirmText = null;
    }
}
