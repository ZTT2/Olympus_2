using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Documents;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Client Report Viewer's Documents tab (RES.14): the Resources documents staff shared with the open site, read-only. Read when
/// the tab opens; another site's documents never stay on screen.
/// </summary>
public sealed partial class ClientReportViewerViewModel
{
    public const int DocumentsSiteTab = 4;

    public BulkObservableCollection<ResourceItem> SharedDocuments { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoSharedDocuments), nameof(SharedDocumentCount))]
    private bool _sharedDocumentsRead;

    [ObservableProperty] private ResourceItem? _selectedSharedDocument;

    public bool HasNoSharedDocuments => FacilitySelected && SharedDocumentsRead && SharedDocuments.Count == 0;

    public int? SharedDocumentCount => SharedDocumentsRead ? SharedDocuments.Count : null;

    private int? _sharedDocumentsSiteId;

    /// <summary>A new site: forget the old site's documents.</summary>
    private void ResetSharedDocuments(int? siteId)
    {
        if (_sharedDocumentsSiteId == siteId) return;
        _sharedDocumentsSiteId = siteId;
        SharedDocuments.Clear();
        SelectedSharedDocument = null;
        SharedDocumentsRead = false;
    }

    private void LoadSharedDocuments()
    {
        if (_sharedDocumentsSiteId is not { } id || SharedDocumentsRead) return;
        _ = Loading.Run("the shared documents", () => DocumentShares.ForSite(id), documents =>
        {
            if (_sharedDocumentsSiteId != id) return;
            SharedDocuments.ReplaceAll(documents);
            SelectedSharedDocument = SharedDocuments.FirstOrDefault();
            SharedDocumentsRead = true;
        });
    }

    /// <summary>Reads the chosen shared document in the viewer.</summary>
    [RelayCommand]
    private async Task ReadSharedDocument(ResourceItem? document)
    {
        if ((document ?? SelectedSharedDocument) is not { } item) return;
        var outcome = await DocumentOpener.OpenAsync(Dialog, item);
        if (DocumentOpener.Problem(outcome) is { } problem) NotifyUser("Documents", problem, success: false);
    }
}
