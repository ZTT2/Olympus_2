using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Quick preview from search results (CBT.13): a result is chosen, not opened, and shows beside the results with the matching words
/// highlighted and its whole content under them; Up and Down step between results (also while typing in the search box), Enter or Go
/// to Page opens its page. An option (Preview Results, on by default, kept for the account): off, a click opens the page as before.
/// </summary>
public sealed partial class CbtViewModel
{
    /// <summary>A click on a result previews it beside the results (else it opens its page).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowResultPreview))]
    private bool _previewResults = CbtViewStore.LoadPreview();

    partial void OnPreviewResultsChanged(bool value)
    {
        CbtViewStore.SavePreview(value);
        if (!value) SelectedResult = null;
        else SelectedResult ??= SearchResults.FirstOrDefault();
    }

    /// <summary>The result the preview shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowResultPreview))]
    private CbtSearchResult? _selectedResult;

    /// <summary>The previewed result's item, with its content and extras.</summary>
    [ObservableProperty] private CbtItemViewModel? _previewItem;

    public bool ShowResultPreview => PreviewResults && SelectedResult is not null;

    partial void OnSelectedResultChanged(CbtSearchResult? value)
    {
        var node = value is null ? null : _all.FirstOrDefault(n => n.Id == value.NodeId);
        if (node is null)
        {
            PreviewItem = null;
            return;
        }
        if (PreviewItem?.Id == node.Id) return;
        var item = MakeItem(node);
        item.LoadWhenSeen();
        PreviewItem = item;
    }

    /// <summary>A click on a result: previews it, or opens it when previews are off.</summary>
    [RelayCommand]
    private async Task ChooseResult(CbtSearchResult? result)
    {
        if (result is null) return;
        if (PreviewResults) SelectedResult = result;
        else await OpenSearchResult(result);
    }

    /// <summary>Up and Down: the previous or next result in the preview. Returns false when there is nothing to step (the key goes on).</summary>
    public bool StepResult(int offset)
    {
        if (!IsSearching || !PreviewResults || SearchResults.Count == 0) return false;
        var index = SelectedResult is null ? -1 : SearchResults.IndexOf(SelectedResult);
        SelectedResult = SearchResults[System.Math.Clamp(index + offset, 0, SearchResults.Count - 1)];
        return true;
    }

    /// <summary>Enter on the results, or Go to Page: opens the previewed result.</summary>
    [RelayCommand]
    private async Task OpenSelectedResult(Control? anchor)
    {
        if (SelectedResult is { } result) await OpenSearchResult(result);
    }
}
