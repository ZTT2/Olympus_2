using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class HomeViewModel
{
    private DocumentViewerViewModel? _openDocument;

    /// <summary>
    /// Opens a document found by the search box (its Documents group) in the document viewer over the current page, as the
    /// Resources page and the Site Workspace show a document.
    /// </summary>
    internal DocumentViewerViewModel? OpenDocument(SearchHit hit)
    {
        if (hit.FilePath is not { } file || GlobalConfig.currentUser is null or { IsTrainee: true }) return null;
        var viewer = new DocumentViewerViewModel(Dialog, hit.Title, file);
        Dialog.CreateDialog(viewer).Dismissible().Show();
        _openDocument = viewer;
        _ = viewer.LoadAsync();
        return viewer;
    }
}
