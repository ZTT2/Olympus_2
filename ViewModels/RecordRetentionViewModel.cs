using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Records;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>A site or unit an administrator can put a legal hold on.</summary>
public sealed record HoldTarget(int? SiteId, int? UnitId, string Name)
{
    public override string ToString() => Name;
}

/// <summary>One record of the review list, ticked to act on it. A change of the tick tells the card (<see cref="Changed"/>), which drops a pending confirm.</summary>
public sealed partial class RetentionReviewRow : ObservableObject
{
    public RetentionReviewRow(RetentionCandidate candidate, Action? changed = null)
    {
        Candidate = candidate;
        Changed = changed;
    }

    public RetentionCandidate Candidate { get; }
    private Action? Changed { get; }
    public string Label => Candidate.Label;
    public string ActionText => Candidate.Action == RetentionRecordTypes.Archive ? "Archive" : "Delete";
    public bool IsHeld => Candidate.HeldBy is not null;
    public bool CanChoose => !IsHeld;
    public string? HeldText => Candidate.HeldBy is { } h ? $"On legal hold: {h.Target}" : null;

    [ObservableProperty] private bool _isChosen;

    partial void OnIsChosenChanged(bool value) => Changed?.Invoke();
}

/// <summary>
/// Administration › Practice › Record Retention (B3.28): the rules (how long each kind of record is kept), the legal holds, and the review of
/// what is past its time. Nothing changes until the administrator ticks records, presses Apply and confirms; held records can't be ticked.
/// Find and Apply run off the screen's thread, with progress and Cancel. Apply first syncs (when sync is set up) so the holds placed on other
/// computers count, and refuses when that sync fails.
/// </summary>
public sealed partial class RecordRetentionViewModel : ViewModelBase
{
    public const string EveryState = "Every state";

    /// <summary>What an unsigned test's delete takes with it, said in the confirm.</summary>
    public const string TestTakes = "Deleting an unsigned test also deletes its results, instruments, follow-ups, photos and timer entries; its image series stay, unlinked.";

    private readonly Func<DateTime> _now;
    private readonly Func<CancellationToken, Task<bool?>> _pull;
    private List<RetentionCandidate>? _confirming;
    private CancellationTokenSource? _work;

    /// <param name="pull">One sync run before Apply: true when it worked, false when it failed, null when sync is not set up.</param>
    public RecordRetentionViewModel(Func<DateTime>? now = null, Func<CancellationToken, Task<bool?>>? pull = null)
    {
        _now = now ?? (() => DateTime.Now);
        _pull = pull ?? (async cancel => await AppSync.Scheduler.RunOnceAsync(cancel) is { } run ? run.Succeeded : null);
        RecordTypes = RetentionRecordTypes.All;
        StateChoices = [EveryState, .. UsStates.All];
        _ruleType = RecordTypes[0];
        _ruleState = EveryState;
        Load();
    }

    public IReadOnlyList<RetentionRecordType> RecordTypes { get; }
    public IReadOnlyList<string> StateChoices { get; }
    public ObservableCollection<RetentionRule> Rules { get; } = [];
    public ObservableCollection<string> RuleWarnings { get; } = [];
    public ObservableCollection<LegalHold> Holds { get; } = [];
    public ObservableCollection<LegalHold> ReleasedHolds { get; } = [];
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
    [ObservableProperty] private bool _hasRuleWarnings;
    [ObservableProperty] private bool _hasHolds;
    [ObservableProperty] private bool _hasReleasedHolds;
    [ObservableProperty] private bool _hasReview;

    /// <summary>The hold an administrator is releasing: the reason box and confirm show while it is set.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReleasing))]
    private LegalHold? _releasing;

    [ObservableProperty] private string? _releaseReason;

    public bool IsReleasing => Releasing is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirming), nameof(CanTick))]
    private string? _confirmText;

    public bool IsConfirming => ConfirmText is not null;

    /// <summary>Find or Apply is running: the progress line and Cancel show, and the list can't change.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTick), nameof(IsIdle))]
    private bool _isBusy;

    [ObservableProperty] private string? _progressText;

    public bool IsIdle => !IsBusy;

    /// <summary>False while a confirm is pending or work runs: the review list is locked so what was confirmed is what is applied.</summary>
    public bool CanTick => !IsConfirming && !IsBusy;

    public void Load()
    {
        Rules.Clear();
        foreach (var rule in RecordRetention.Rules()) Rules.Add(rule);
        HasRules = Rules.Count > 0;
        RuleWarnings.Clear();
        foreach (var warning in RecordRetention.Warnings(Rules.ToList())) RuleWarnings.Add(warning);
        HasRuleWarnings = RuleWarnings.Count > 0;
        Holds.Clear();
        foreach (var hold in LegalHolds.Active()) Holds.Add(hold);
        HasHolds = Holds.Count > 0;
        ReleasedHolds.Clear();
        foreach (var hold in LegalHolds.Released()) ReleasedHolds.Add(hold);
        HasReleasedHolds = ReleasedHolds.Count > 0;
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

    private string? StateCode => RuleState is null or EveryState ? null : RuleState;

    [RelayCommand]
    private void SaveRule()
    {
        Message = null;
        var years = RuleYears is { } y ? (int?)decimal.ToInt32(decimal.Round(y)) : null;
        if (RecordRetention.Problem(RuleType?.Key, StateCode, years) is { } problem)
        {
            Message = problem;
            return;
        }

        if (Attempt(() => RecordRetention.SaveRule(RuleType!.Key, StateCode, years, _now()), "Could not save the rule.") is { } failed)
        {
            Message = failed;
            return;
        }

        Message = "Rule saved.";
        RuleState = EveryState;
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
    private async Task PlaceHold()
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
        await AfterHoldChange();
    }

    /// <summary>Holds one record of the review list, with the reason in the hold box.</summary>
    [RelayCommand]
    private async Task HoldRecord(RetentionReviewRow? row)
    {
        if (row is null || IsBusy) return;
        var c = row.Candidate;
        if (Attempt(() => LegalHolds.Place(null, null, c.RecordType, c.Uid ?? throw new InvalidOperationException("This record can't be held on its own: hold its site or unit."),
                HoldReason, _now()), "Could not place the hold.") is { } failed)
        {
            Message = failed;
            return;
        }

        Message = "Hold placed.";
        await AfterHoldChange();
    }

    /// <summary>The first step of a release: the reason box and the confirm show for this hold.</summary>
    [RelayCommand]
    private void ReleaseHold(LegalHold? hold)
    {
        Releasing = hold;
        ReleaseReason = null;
    }

    [RelayCommand]
    private void CancelRelease() => Releasing = null;

    [RelayCommand]
    private async Task ConfirmRelease()
    {
        if (Releasing is not { } hold) return;
        if (ReleaseReason.NullIfBlank() is null)
        {
            Message = "Enter the reason for releasing the hold.";
            return;
        }

        if (Attempt(() => LegalHolds.Release(hold.Id, ReleaseReason, _now()), "Could not release the hold.") is { } failed)
        {
            Message = failed;
            return;
        }

        Message = "Hold released.";
        Releasing = null;
        ReleaseReason = null;
        await AfterHoldChange();
    }

    private async Task AfterHoldChange()
    {
        Load();
        if (HasReview) await FindRecordsAsync();
    }

    /// <summary>Lists the records past their time, off the screen's thread; none is ticked.</summary>
    [RelayCommand]
    private Task FindRecords() => FindRecordsAsync();

    private async Task FindRecordsAsync()
    {
        if (IsBusy) return;
        ClearConfirm();
        using var work = Begin("Finding records…");
        List<RetentionCandidate>? found = null;
        string? failed;
        try
        {
            failed = await Task.Run(() => Attempt(() => found = RecordRetention.Review(_now().Date, work.Token), "Could not read the records."));
            if (work.IsCancellationRequested) failed = "Stopped: nothing was listed.";
        }
        finally
        {
            End();
        }

        if (failed is not null || found is null)
        {
            Message = failed ?? "Stopped: nothing was listed.";
            return;
        }

        ShowReview(found);
    }

    private void ShowReview(List<RetentionCandidate> found)
    {
        Review.Clear();
        foreach (var candidate in found) Review.Add(new RetentionReviewRow(candidate, ClearConfirm));
        HasReview = true;
        var held = found.Count(c => c.HeldBy is not null);
        ReviewSummary = found.Count == 0 ? (HasRules ? "Nothing is past its retention time." : "Add a rule first.")
            : $"{found.Count.Plural("record")} past their retention time" + (held > 0 ? $"; {held} on legal hold and left alone." : ".");
    }

    [RelayCommand]
    private void ChooseAll()
    {
        if (!CanTick) return;
        foreach (var row in Review.Where(r => r.CanChoose)) row.IsChosen = true;
    }

    /// <summary>The first press takes the ticked records as they are now and asks to confirm, naming what will happen.</summary>
    [RelayCommand]
    private void Apply()
    {
        if (IsBusy) return;
        var chosen = Review.Where(r => r.IsChosen && r.CanChoose).Select(r => r.Candidate).ToList();
        if (chosen.Count == 0)
        {
            Message = "Tick the records to delete or archive first.";
            return;
        }

        var deletes = chosen.Count(c => c.Action == RetentionRecordTypes.Delete);
        var archives = chosen.Count - deletes;
        var tests = chosen.Count(c => c.RecordType == RetentionRecordTypes.UnsignedTest);
        var what = string.Join(" and ", new[]
        {
            deletes > 0 ? $"delete {deletes.Plural("record")}" : null,
            archives > 0 ? $"archive {archives.Plural("client")}" : null
        }.Where(s => s is not null));
        _confirming = chosen;
        ConfirmText = $"This will {what}." + (tests > 0 ? " " + TestTakes : "") + (deletes > 0 ? " A deleted record can't be brought back." : "") + " Continue?";
    }

    [RelayCommand]
    private void CancelApply() => ClearConfirm();

    /// <summary>Applies exactly what was confirmed: the records ticked when Apply was pressed.</summary>
    [RelayCommand]
    private async Task ConfirmApply()
    {
        if (_confirming is not { } chosen || IsBusy) return;
        ConfirmText = null;
        _confirming = null;
        using var work = Begin("Syncing before the apply…");
        RetentionOutcome? outcome = null;
        string? failed = null;
        try
        {
            if (await PullFirstAsync(work.Token) is { } refused)
            {
                failed = refused;
                return;
            }

            var today = _now().Date;
            var now = _now();
            var progress = new Progress<int>(done => ProgressText = $"Applying: {done} of {chosen.Count}…");
            ProgressText = $"Applying: 0 of {chosen.Count}…";
            failed = await Task.Run(() => Attempt(() => outcome = RecordRetention.Apply(chosen, today, now, progress, work.Token), "Could not apply the schedule."));
        }
        finally
        {
            End();
            if (outcome is { } o)
            {
                var done = $"Deleted {o.Deleted}, archived {o.Archived}." + (o.Stopped ? " Stopped before the end: the rest are unchanged." : "");
                Message = o.Skipped.Count == 0 ? done : done + " Left: " + string.Join(" ", o.Skipped);
            }
            else if (failed is not null) Message = failed;

            await FindRecordsAsync();   // the list shows what is left, whatever happened
        }
    }

    /// <summary>Null when the apply may go on; else why not (the sync failed, so a hold placed elsewhere might be missing).</summary>
    private async Task<string?> PullFirstAsync(CancellationToken cancel)
    {
        bool? pulled;
        try
        {
            pulled = await _pull(cancel);
        }
        catch (OperationCanceledException)
        {
            return "Stopped: nothing was changed.";
        }
        catch (HttpRequestException)
        {
            pulled = false;
        }

        return pulled == false
            ? "Could not sync with the server, so legal holds placed on other computers may be missing here. Nothing was changed: sync, then apply again."
            : null;
    }

    [RelayCommand]
    private void CancelWork() => _work?.Cancel();

    private CancellationTokenSource Begin(string text)
    {
        _work = new CancellationTokenSource();
        IsBusy = true;
        ProgressText = text;
        return _work;
    }

    private void End()
    {
        IsBusy = false;
        ProgressText = null;
        _work = null;
    }

    private void ClearConfirm()
    {
        ConfirmText = null;
        _confirming = null;
    }

    private void ClearReview()
    {
        Review.Clear();
        HasReview = false;
        ReviewSummary = null;
        ClearConfirm();
    }
}
