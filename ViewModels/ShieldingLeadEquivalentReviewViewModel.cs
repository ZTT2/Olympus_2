using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The lead-equivalent review list (opened from the Shielding page's banner): every barrier whose saved lead equivalent
/// the A14-21 correction concerns, possibly under-shielded first; the designs Recalculate can correct (drafts only);
/// and the verifications whose snapshot is a lead equivalent the correction changes, beside the corrected value.
/// </summary>
public partial class ShieldingLeadEquivalentReviewViewModel : ViewModelBase
{
    /// <summary>The reason a design that is not a draft offers no Recalculate ("Approved designs change only through the normal edit").</summary>
    public static string NotDraftReason(string? status) =>
        $"{(string.IsNullOrWhiteSpace(status) ? "These" : status)} designs change only through the normal edit";

    private const string DraftStatus = "Draft";

    private readonly DialogManager _dialog;
    private readonly Action? _recalculated;

    public ShieldingLeadEquivalentReviewViewModel(DialogManager dialog, Action? recalculated = null)
    {
        _dialog = dialog;
        _recalculated = recalculated;
        Load();
    }

    /// <summary>The listed barriers, possibly under-shielded first.</summary>
    public BulkObservableCollection<LeadEquivalentReviewRow> Barriers { get; } = new();

    /// <summary>The designs with affected barriers: Recalculate for a draft, the reason otherwise.</summary>
    public BulkObservableCollection<LeadEquivalentReviewDesignRow> Designs { get; } = new();

    /// <summary>The verifications whose snapshot is a value the correction changes, beside the corrected value.</summary>
    public BulkObservableCollection<LeadEquivalentVerificationRow> Verifications { get; } = new();

    /// <summary>Complete and Signed verifications the lead-specification rule concerns (D123), wrong passes first. Read-only.</summary>
    public BulkObservableCollection<LeadSpecificationReviewRow> LeadSpecifications { get; } = new();

    /// <summary>Approved NM designs and Complete or Signed check-source verifications using a nuclide the radionuclide data file now changes (A14-22). Read-only.</summary>
    public BulkObservableCollection<RadionuclideDataReviewRow> RadionuclideData { get; } = new();

    /// <summary>Saved thickness text the rule of D124 reads differently ("Thickness text re-read", A15-02). Read-only.</summary>
    public BulkObservableCollection<ThicknessTextReviewRow> ThicknessTexts { get; } = new();

    public bool HasBarriers => Barriers.Count > 0;
    public bool HasDesigns => Designs.Count > 0;
    public bool HasVerifications => Verifications.Count > 0;
    public bool HasLeadSpecifications => LeadSpecifications.Count > 0;
    public bool HasRadionuclideData => RadionuclideData.Count > 0;
    public bool HasThicknessTexts => ThicknessTexts.Count > 0;

    /// <summary>The list loaded and is empty (not shown while a load has failed).</summary>
    [ObservableProperty] private bool _showEmpty;

    /// <summary>What the last Recalculate did, or why it failed; shown in the footer.</summary>
    [ObservableProperty] private string? _message;

    private sealed record Snapshot(
        List<LeadEquivalentReviewEntry> Entries,
        Dictionary<int, ShieldingDesign> Designs,
        List<LeadEquivalentVerificationEntry> Verifications,
        List<LeadSpecificationReviewEntry> LeadSpecifications,
        List<RadionuclideDataReviewEntry> RadionuclideData,
        List<ThicknessTextReviewEntry> ThicknessTexts);

    private void Load() => _ = Loading.Run("the lead-equivalent review", Read, Apply);

    private static Snapshot Read()
    {
        var entries = LeadEquivalentReview.ScanAllDesigns();
        var verifications = LeadEquivalentReview.ScanVerifications();
        var specifications = LeadSpecificationReview.ScanVerifications();
        var radionuclideData = RadionuclideDataReview.Scan();
        var thicknessTexts = ThicknessTextReview.Scan();
        var designs = entries.Select(e => e.DesignId).Concat(verifications.Select(v => v.DesignId))
            .Concat(specifications.Select(s => s.DesignId)).Concat(radionuclideData.Select(r => r.DesignId))
            .Concat(thicknessTexts.Select(t => t.DesignId)).Distinct()
            .Select(id => ShieldingManager.GetDesign(id)).OfType<ShieldingDesign>()
            .Where(d => d.DesignID is not null)
            .ToDictionary(d => d.DesignID!.Value);
        return new Snapshot(entries, designs, verifications, specifications, radionuclideData, thicknessTexts);
    }

    private void Apply(Snapshot data)
    {
        string NameOf(int id) => data.Designs.TryGetValue(id, out var d) && !string.IsNullOrWhiteSpace(d.Name) ? d.Name! : "Untitled design";

        Barriers.ReplaceAll(data.Entries.Select(e => new LeadEquivalentReviewRow(e, NameOf(e.DesignId))));
        Designs.ReplaceAll(data.Entries.Where(e => e.State == LeadEquivalentReviewState.Affected)
            .GroupBy(e => e.DesignId)
            .Select(g =>
            {
                var status = data.Designs.TryGetValue(g.Key, out var d) ? d.Status : null;
                return new LeadEquivalentReviewDesignRow(g.Key, NameOf(g.Key), status, g.Count(),
                    string.Equals(status, DraftStatus, StringComparison.Ordinal));
            }));
        Verifications.ReplaceAll(data.Verifications.Select(v => new LeadEquivalentVerificationRow(v, NameOf(v.DesignId))));
        LeadSpecifications.ReplaceAll(data.LeadSpecifications.Select(s => new LeadSpecificationReviewRow(s, NameOf(s.DesignId))));
        RadionuclideData.ReplaceAll(data.RadionuclideData.Select(r => new RadionuclideDataReviewRow(r, NameOf(r.DesignId))));
        ThicknessTexts.ReplaceAll(data.ThicknessTexts.Select(t => new ThicknessTextReviewRow(t, NameOf(t.DesignId))));
        ShowEmpty = Barriers.Count == 0 && Verifications.Count == 0 && LeadSpecifications.Count == 0 && RadionuclideData.Count == 0
                    && ThicknessTexts.Count == 0;
        OnPropertyChanged(nameof(HasBarriers));
        OnPropertyChanged(nameof(HasDesigns));
        OnPropertyChanged(nameof(HasVerifications));
        OnPropertyChanged(nameof(HasLeadSpecifications));
        OnPropertyChanged(nameof(HasRadionuclideData));
        OnPropertyChanged(nameof(HasThicknessTexts));
    }

    /// <summary>Stores the corrected lead equivalents of a draft design, then reloads the list.</summary>
    [RelayCommand]
    private void Recalculate(LeadEquivalentReviewDesignRow? row)
    {
        if (row is not { CanRecalculate: true }) return;
        var changed = 0;
        if (Attempt(() => changed = ShieldingManager.RecalculateLeadEquivalents(row.DesignId),
                "Could not recalculate the design.") is { } error)
        {
            Message = error;
            return;
        }

        var count = changed == 1 ? "1 barrier" : $"{changed.ToString(CultureInfo.CurrentCulture)} barriers";
        Message = $"{count} recalculated in {row.DesignName}";
        if (changed > 0) _recalculated?.Invoke();
        Load();
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}

/// <summary>One barrier on the lead-equivalent review list. Values are mm Pb.</summary>
public sealed record LeadEquivalentReviewRow(LeadEquivalentReviewEntry Entry, string DesignName)
{
    /// <summary>The label of a barrier whose installed lead may be below the corrected value.</summary>
    public const string UnderShieldedText = "Possibly under-shielded: review";

    public string BarrierName => string.IsNullOrWhiteSpace(Entry.BarrierName) ? Entry.BarrierKey : Entry.BarrierName!;
    public bool PossiblyUnderShielded => Entry.PossiblyUnderShielded;
    public string StoredText => LeadEquivalentFormat.Mm(Entry.Stored);

    /// <summary>The corrected value, or that the stored value differs from the current calculation.</summary>
    public string CorrectedText => Entry.State switch
    {
        LeadEquivalentReviewState.Affected => LeadEquivalentFormat.Mm(Entry.Corrected),
        _ => LeadEquivalentReview.DiffersText
    };
}

/// <summary>A design with affected barriers: Recalculate when it is a draft, otherwise why not.</summary>
public sealed record LeadEquivalentReviewDesignRow(int DesignId, string DesignName, string? Status, int AffectedCount, bool CanRecalculate)
{
    public string Summary => $"{(string.IsNullOrWhiteSpace(Status) ? "No status" : Status)} · " +
                             (AffectedCount == 1 ? "1 barrier to correct" : $"{AffectedCount.ToString(CultureInfo.CurrentCulture)} barriers to correct");

    public string? Reason => CanRecalculate ? null : ShieldingLeadEquivalentReviewViewModel.NotDraftReason(Status);
    public bool ShowReason => !CanRecalculate;
}

/// <summary>A verification of an affected design: its snapshot of the barrier's lead equivalent beside the corrected value.</summary>
public sealed record LeadEquivalentVerificationRow(LeadEquivalentVerificationEntry Entry, string DesignName)
{
    public int DesignId => Entry.DesignId;
    public bool DesignCorrected => Entry.DesignCorrected;

    /// <summary>"Verification 7/11/2026 (#3) · Design · North".</summary>
    public string Title =>
        $"Verification {Entry.Date.ToString("d", CultureInfo.CurrentCulture)} (#{Entry.VerificationId.ToString(CultureInfo.CurrentCulture)}) · " +
        $"{DesignName} · {(string.IsNullOrWhiteSpace(Entry.BarrierName) ? Entry.BarrierKey : Entry.BarrierName)}";

    public string SnapshotText => LeadEquivalentFormat.Mm(Entry.SnapshotRequiredLeadEquivalent);

    /// <summary>The corrected value; once Recalculate stored it, "design value since corrected to …".</summary>
    public string CorrectedText => DesignCorrected
        ? $"Design value since corrected to {LeadEquivalentFormat.Mm(Entry.Corrected)}"
        : LeadEquivalentFormat.Mm(Entry.Corrected);
}

internal static class LeadEquivalentFormat
{
    public static string Mm(double value) => value.ToString("0.##", CultureInfo.CurrentCulture) + " mm Pb";
}
