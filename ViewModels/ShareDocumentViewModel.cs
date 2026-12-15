using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Documents;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A site in Share with Sites, with its tick.</summary>
public sealed partial class ShareSiteChoice(int siteId, string name, bool isChecked) : ObservableObject
{
    public int SiteId { get; } = siteId;
    public string Name { get; } = name;
    [ObservableProperty] private bool _isChecked = isChecked;
}

/// <summary>
/// Share with Sites (RES.14): the client sites a Resources document is shared with. Their client accounts read it, read-only, in the
/// Client Report Viewer's Documents tab. Staff only.
/// </summary>
public sealed partial class ShareDocumentViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ResourceItem _document;

    public ShareDocumentViewModel(DialogManager dialog, ResourceItem document, IReadOnlyList<Sites> sites, IReadOnlySet<int> shared)
    {
        _dialog = dialog;
        _document = document;
        // An archived site stays in the list of a document that is shared with it: Save writes the whole list.
        Sites = sites.Where(s => s.SiteID is { } id && (!s.IsArchived || shared.Contains(id)))
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => new ShareSiteChoice(s.SiteID!.Value, (s.Name ?? "(no name)") + (s.IsArchived ? " (archived)" : ""), shared.Contains(s.SiteID!.Value))).ToList();
    }

    public string DialogTitle => "Share with Sites";
    public string Subtitle => $"Client accounts of the ticked sites can read \"{_document.Title}\" in their Client Report Viewer. They can't change it.";

    public IReadOnlyList<ShareSiteChoice> Sites { get; }

    [ObservableProperty] private string? _validationMessage;

    public bool Saved { get; private set; }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = Attempt(() => DocumentShares.SetSites(_document, Sites.Where(s => s.IsChecked).Select(s => s.SiteId)),
            "Could not change the sharing.");
        if (ValidationMessage is not null) return;
        Saved = true;
        _dialog.Close(this);
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
