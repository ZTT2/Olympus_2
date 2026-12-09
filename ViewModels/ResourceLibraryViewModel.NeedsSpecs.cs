using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Controls;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// How complete a reference model's specification is, as one S5 pill (RES-06): <b>Specs empty</b> (neutral), <b>Partly filled
/// 6/14</b> (warn) or <b>Complete</b> (ok), counting the core fields; and <b>Name unconfirmed</b> (warn) for a built-in model whose
/// name came from a weaker source (its notes say so).
/// </summary>
public static class ModelSpecStatus
{
    /// <summary>The words a built-in model's notes carry when its name came from a weaker source.</summary>
    public const string UnconfirmedNote = "Name not yet confirmed";

    /// <summary>The completeness pill for <paramref name="filled"/> of <paramref name="total"/> core fields; null with none.</summary>
    public static EntryChip? Fill(int filled, int total) => total == 0
        ? null
        : filled >= total
            ? new EntryChip("Complete", StatusBadgeCell.Ok)
            : filled == 0
                ? new EntryChip("Specs empty", StatusBadgeCell.Neutral)
                : new EntryChip($"Partly filled {filled}/{total}", StatusBadgeCell.Warn);

    public static EntryChip? Of(ReferenceModel model) => Fill(model.FilledCount, ResourceArticleViewModel.CoreTotal(model));

    /// <summary>The model's name is not yet confirmed on a real unit (a built-in model from a weaker source).</summary>
    public static bool IsNameUnconfirmed(ReferenceModel model) => model.Notes.ContainsText(UnconfirmedNote);

    /// <summary>The model needs work: a core field is empty, or its name is unconfirmed.</summary>
    public static bool NeedsSpecs(ReferenceModel model) =>
        model.FilledCount < ResourceArticleViewModel.CoreTotal(model) || IsNameUnconfirmed(model);

    /// <summary>The table's pill: Name unconfirmed first (it says the most), else the completeness.</summary>
    public static EntryChip? TablePill(ReferenceModel model) =>
        IsNameUnconfirmed(model) ? new EntryChip("Name unconfirmed", StatusBadgeCell.Warn) : Of(model);
}

/// <summary>
/// The <b>Needs specs</b> filter (RES-06): only the reference models with an empty core field or an unconfirmed name, so a
/// physicist can work through them (with the Site filter: the ones used at their sites first). Holds on every tab, like Site,
/// and both views take it.
/// </summary>
public sealed partial class ResourceLibraryViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasModelFilter))]
    private bool _needsSpecs;

    /// <summary>The shown tab's models that need specifications, after its other filters: the chip's count.</summary>
    public int NeedsSpecsCount => Tab is { IsGeneral: false } tab
        ? tab.Models.Count(m => PassesSiteFilter(m) && PassesMakeFilter(tab, m) && ModelSpecStatus.NeedsSpecs(m))
        : 0;

    partial void OnNeedsSpecsChanged(bool value)
    {
        if (_buildingFilters) return;
        RefreshAfterFilter();
    }

    private bool PassesNeedsSpecs(ReferenceModel model) => !NeedsSpecs || ModelSpecStatus.NeedsSpecs(model);
}
