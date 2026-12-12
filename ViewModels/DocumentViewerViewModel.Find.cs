using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Documents;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Find in the document (RES.09, Ctrl+F): the PDF's text is read once (off the UI thread), every place the text appears is listed
/// with its page, and choosing a place goes to its page.
/// </summary>
public partial class DocumentViewerViewModel
{
    private IReadOnlyList<string>? _pageTexts;

    [ObservableProperty] private bool _isFindOpen;

    [ObservableProperty] private string? _findText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFindHits))]
    private IReadOnlyList<DocumentFindHit> _findHits = Array.Empty<DocumentFindHit>();

    [ObservableProperty] private string? _findSummary;

    public bool HasFindHits => FindHits.Count > 0;

    [RelayCommand]
    private void ToggleFind() => IsFindOpen = IsPdf && !IsFindOpen;

    [RelayCommand]
    private async Task Find()
    {
        if (!IsPdf || string.IsNullOrWhiteSpace(FindText))
        {
            FindHits = Array.Empty<DocumentFindHit>();
            FindSummary = null;
            return;
        }
        try
        {
            var path = FilePath;
            _pageTexts ??= await Task.Run(() => PdfText.PageTexts(File.ReadAllBytes(path)));
        }
        catch (IOException e)
        {
            LogService.Warn("Could not read the document's text", e);
            FindSummary = "The document's text could not be read.";
            return;
        }
        var query = FindText;
        FindHits = DocumentFind.Find(_pageTexts, query);
        FindSummary = FindHits.Count switch
        {
            0 => "Not found. A scanned page has no text to find.",
            1 => "1 place",
            >= DocumentFind.MaxHits => $"The first {DocumentFind.MaxHits} places",
            var n => $"{n} places"
        };
    }

    [RelayCommand]
    private Task GoToHit(DocumentFindHit? hit) => hit is null ? Task.CompletedTask : GoToPage(hit.Page);
}
