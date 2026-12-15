using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One value that differs between the two records, with the choice of which one the kept record has.</summary>
public sealed partial class MergeChoiceRow(MergeDifference difference, MergeTake take) : ObservableObject
{
    private static int _groups;

    public MergeDifference Difference { get; } = difference;
    public string Label => Difference.Label;
    public string KeptText => Difference.Kept ?? "Empty";
    public string OtherText => Difference.Other ?? "Empty";
    public bool CanTakeBoth => Difference.CanTakeBoth;
    public string GroupName { get; } = $"MergeChoice{++_groups}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TakesKept), nameof(TakesOther), nameof(TakesBoth))]
    private MergeTake _take = take;

    public bool TakesKept
    {
        get => Take == MergeTake.Kept;
        set { if (value) Take = MergeTake.Kept; }
    }

    public bool TakesOther
    {
        get => Take == MergeTake.Other;
        set { if (value) Take = MergeTake.Other; }
    }

    public bool TakesBoth
    {
        get => Take == MergeTake.Both;
        set { if (value) Take = MergeTake.Both; }
    }
}

/// <summary>One of the two records as the dialog shows it.</summary>
public sealed record MergeSideRow(string Role, string Name, string Detail, string Holds)
{
    public static MergeSideRow Of(string role, MergeSide side) => new(role, side.Name, side.Detail,
        side.Holds.Count == 0 ? "No tests or other records" : string.Join(" · ", side.Holds.Select(h => $"{h.Label} {h.Count.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)}")));
}

/// <summary>An earlier merge into this record, with Undo and its confirmation.</summary>
public sealed partial class MergedRecordRow(MergedRecord record, string? refusal, int testsSince, Action<MergedRecordRow> undo) : ObservableObject
{
    public MergedRecord Record { get; } = record;
    public string Name => Record.Name;
    public string Detail => "Merged " + string.Join(" by ", new[] { Record.Date?.ToLocalTime().ToString("d MMM yyyy", System.Globalization.CultureInfo.CurrentCulture), Record.By }.Where(t => !string.IsNullOrWhiteSpace(t)));
    public string? Refusal { get; } = refusal;
    public bool CanUndo => Refusal is null;

    public string ConfirmText => $"{Name} is a record of its own again, with the tests and other records it had. "
                                 + (testsSince > 0 ? $"{((long)testsSince).Plural("test")} added since the merge stay where they are. " : "")
                                 + "Values that the merge changed go back, if nobody changed them since.";

    [ObservableProperty] private bool _isConfirming;

    [RelayCommand]
    private void Undo() => IsConfirming = true;

    [RelayCommand]
    private void CancelUndo() => IsConfirming = false;

    [RelayCommand]
    private void ConfirmUndo() => undo(this);
}

/// <summary>
/// Merge Duplicate Site… and Merge Duplicate Unit… (Q72): pick the other record, see what each one holds, choose the value of every
/// field that differs, then confirm. It also lists the records merged into this one before, each with Undo. The work is
/// <see cref="RecordMerges"/>.
/// </summary>
public sealed partial class MergeRecordsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _recordId;
    private bool _swapped;

    public MergeRecordsViewModel(DialogManager dialog, MergeKind kind, int recordId, string recordName, IReadOnlyList<MergeCandidate> candidates)
    {
        _dialog = dialog;
        Kind = kind;
        _recordId = recordId;
        RecordName = recordName;
        Candidates = candidates;
        LoadMerged();
        if (candidates.Count(c => c.Reason is not null) == 1) Other = candidates[0];
    }

    public MergeKind Kind { get; }

    private string Word => Kind == MergeKind.Site ? "site" : "unit";

    public string RecordName { get; }

    public string DialogTitle => Kind == MergeKind.Site ? "Merge Duplicate Site" : "Merge Duplicate Unit";

    public string Subtitle => $"For a {Word} that is in Olympus twice. One {Word} stays, with the tests and records of both." + (Kind == MergeKind.Unit ? " A report compares only with earlier tests of the same record." : "");

    public string OtherLabel => $"The other record of {RecordName}";

    public string OtherPlaceholder => $"Choose the other {Word}";

    /// <summary>Likely duplicates first.</summary>
    public IReadOnlyList<MergeCandidate> Candidates { get; }

    public bool HasCandidates => Candidates.Count > 0;

    public string NoCandidatesText => Kind == MergeKind.Site ? "There is no other site." : "There is no other unit of this modality.";

    [ObservableProperty] private MergeCandidate? _other;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreview), nameof(KeptRow), nameof(OtherRow), nameof(Warnings), nameof(HasWarnings), nameof(ConfirmText), nameof(PrimaryText), nameof(HasChoices), nameof(KeptHeader), nameof(OtherHeader))]
    private MergePreview? _preview;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrimaryText))]
    private bool _isConfirming;

    [ObservableProperty] private string? _validationMessage;

    public bool HasPreview => Preview is not null;
    public MergeSideRow? KeptRow => Preview is { } p ? MergeSideRow.Of("Stays", p.Kept) : null;
    public MergeSideRow? OtherRow => Preview is { } p ? MergeSideRow.Of("Leaves the lists", p.Other) : null;
    public IReadOnlyList<string> Warnings => Preview?.Warnings ?? [];
    public bool HasWarnings => Warnings.Count > 0;
    public string KeptHeader => Preview?.Kept.Name ?? "";
    public string OtherHeader => Preview?.Other.Name ?? "";

    public ObservableCollection<MergeChoiceRow> Choices { get; } = [];
    public bool HasChoices => Choices.Count > 0;

    public ObservableCollection<MergedRecordRow> Merged { get; } = [];
    public bool HasMerged => Merged.Count > 0;

    public string PrimaryText => Preview is null ? "Merge" : IsConfirming ? "Merge Now" : $"Merge into {Preview.Kept.Name}";

    public string ConfirmText => Preview is not { } p ? "" :
        $"{p.Other.Name} leaves every list, and all its tests and records stand under {p.Kept.Name}, here and on every computer that syncs. "
        + $"What another computer still saves under {p.Other.Name} goes to {p.Kept.Name} too. You can undo this later from this dialog; tests added after the merge then stay with {p.Kept.Name}.";

    /// <summary>The ID of the record that stays, after Merge; null until then.</summary>
    public int? KeptId { get; private set; }

    /// <summary>True when an earlier merge was undone instead.</summary>
    public bool Undone { get; private set; }

    partial void OnOtherChanged(MergeCandidate? value)
    {
        _swapped = false;
        LoadPreview();
    }

    private (int Kept, int Other)? Pair => Other is not { } other ? null : _swapped ? (other.Id, _recordId) : (_recordId, other.Id);

    private void LoadPreview()
    {
        IsConfirming = false;
        ValidationMessage = null;
        MergePreview? preview = null;
        if (Pair is { } pair) ValidationMessage = Attempt(() => preview = RecordMerges.Preview(Kind, pair.Kept, pair.Other), "Could not compare the two records.");
        Choices.Clear();
        foreach (var difference in preview?.Differences ?? [])
        {
            var row = new MergeChoiceRow(difference, difference.Suggested);
            row.PropertyChanged += (_, _) => IsConfirming = false;
            Choices.Add(row);
        }

        Preview = preview;
    }

    /// <summary>Keeps the other record instead.</summary>
    [RelayCommand]
    private void Swap()
    {
        _swapped = !_swapped;
        LoadPreview();
    }

    [RelayCommand]
    private void Merge()
    {
        if (Pair is not { } pair || Preview is null)
        {
            ValidationMessage ??= $"Choose the other {Word} first.";
            return;
        }

        if (!IsConfirming)
        {
            IsConfirming = true;
            return;
        }

        ValidationMessage = Attempt(() => RecordMerges.Merge(Kind, pair.Kept, pair.Other, Choices.ToDictionary(c => c.Difference.Key, c => c.Take)), $"Could not merge the {Word}s. Nothing was changed.");
        if (ValidationMessage is not null) return;
        KeptId = pair.Kept;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    private void LoadMerged()
    {
        Merged.Clear();
        ValidationMessage = Attempt(() =>
        {
            foreach (var record in RecordMerges.MergedInto(Kind, _recordId))
                Merged.Add(new MergedRecordRow(record, RecordMerges.UndoRefusal(Kind, record.Id), RecordMerges.TestsSinceMerge(Kind, record.Id), UndoMerge));
        }, "Could not read the earlier merges.");
        OnPropertyChanged(nameof(HasMerged));
    }

    private void UndoMerge(MergedRecordRow row)
    {
        ValidationMessage = Attempt(() => RecordMerges.Undo(Kind, row.Record.Id), "Could not undo the merge. Nothing was changed.");
        if (ValidationMessage is not null) return;
        Undone = true;
        KeptId = _recordId;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>Opens the dialog for a site; <paramref name="done"/> gets the ID of the site that stays.</summary>
    public static void OpenForSite(DialogManager dialog, Sites site, Action<string, int> done)
    {
        if (site.SiteID is not { } id) return;
        Show(dialog, new MergeRecordsViewModel(dialog, MergeKind.Site, id, site.Name ?? "this site", DuplicateRecords.Sites(site, EquipmentManager.GetSites())), done);
    }

    /// <summary>Opens the dialog for a unit; <paramref name="done"/> gets the ID of the unit that stays.</summary>
    public static void OpenForUnit(DialogManager dialog, Units unit, Action<string, int> done)
    {
        if (unit.id is not { } id) return;
        var names = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name ?? "Site");
        Show(dialog, new MergeRecordsViewModel(dialog, MergeKind.Unit, id, Units.LabelWithSerial(unit), DuplicateRecords.Units(unit, EquipmentManager.GetUnits(), names)), done);
    }

    private static void Show(DialogManager dialog, MergeRecordsViewModel model, Action<string, int> done)
    {
        UnitTabDialogs.Ensure<Views.MergeRecordsView, MergeRecordsViewModel>(dialog);
        dialog.CreateDialog(model).Dismissible().WithSuccessCallback(_ =>
        {
            if (model.KeptId is { } kept) done(model.Preview is { } p && model.Pair is not null && !model.Undone ? $"Merged {p.Other.Name} into {p.Kept.Name}" : "Merge undone", kept);
        }).Show();
    }
}
