using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One revision in the history list: "Rev 2 · Approved · 11/7/2026".</summary>
public sealed record RevisionChoice(ShieldingDesign Design)
{
    public string Label =>
        $"Rev {Design.Revision?.ToString(CultureInfo.CurrentCulture) ?? "-"} · {Design.Status ?? "Draft"} · {Design.ModifiedDisplay}";
}

/// <summary>
/// Revision history with compare (SHD.02): every saved revision of the selected design, and a side-by-side comparison of two of
/// them (older on the left), changed fields marked. "Only changes" (on by default) hides the lines that are the same.
/// </summary>
public partial class ShieldingRevisionHistoryViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public ShieldingRevisionHistoryViewModel(DialogManager dialog, string title, IReadOnlyList<ShieldingDesign> revisions, int? selectedId)
    {
        _dialog = dialog;
        Title = title;
        Revisions = revisions.Select(r => new RevisionChoice(r)).ToList();
        var right = Revisions.FirstOrDefault(r => r.Design.DesignID == selectedId) ?? Revisions.LastOrDefault();
        var index = right is null ? -1 : Revisions.ToList().IndexOf(right);
        _right = right;
        _left = index > 0 ? Revisions[index - 1] : Revisions.Count > 1 ? Revisions[1] : right;
        Rebuild();
    }

    public string Title { get; }

    public IReadOnlyList<RevisionChoice> Revisions { get; }

    public bool HasSeveral => Revisions.Count > 1;

    [ObservableProperty] private RevisionChoice? _left;
    [ObservableProperty] private RevisionChoice? _right;
    [ObservableProperty] private bool _onlyChanges = true;

    public BulkObservableCollection<RevisionDiffRow> Rows { get; } = new();

    /// <summary>"3 changes between Rev 2 and Rev 3", or why nothing is compared.</summary>
    [ObservableProperty] private string _summary = string.Empty;

    partial void OnLeftChanged(RevisionChoice? value) => Rebuild();
    partial void OnRightChanged(RevisionChoice? value) => Rebuild();
    partial void OnOnlyChangesChanged(bool value) => Rebuild();

    private void Rebuild()
    {
        if (Left is null || Right is null || ReferenceEquals(Left, Right))
        {
            Rows.ReplaceAll([]);
            Summary = HasSeveral ? "Choose two different revisions." : "This design has one revision: nothing to compare yet.";
            return;
        }

        var all = ShieldingRevisionCompare.Compare(Left.Design, Right.Design);
        Rows.ReplaceAll(OnlyChanges ? all.Where(r => r.Changed) : all);
        var changes = ShieldingRevisionCompare.Changes(all);
        Summary = changes == 0
            ? "No differences."
            : $"{changes.Plural("change")} between Rev {Left.Design.Revision} and Rev {Right.Design.Revision}.";
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
