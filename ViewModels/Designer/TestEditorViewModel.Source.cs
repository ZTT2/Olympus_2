using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Documents;

namespace Olympus_2.ViewModels;

// SUI.03: the source of a test's limits. The Reference box keeps free text ("AAPM TG-233"); Cite Document puts a Resources document
// and page in it instead, stored as the document page reference token (shared block #23), so the walkthrough, the test card and the
// report show "ACR CT Manual 2022 · p. 31" and the document's Used by list finds the test.
public sealed partial class TestEditorViewModel
{
    private IReadOnlyList<ResourceItem>? _referenceDocuments;

    /// <summary>The Resources documents that can be cited (those with a Uid), by title; read the first time the picker opens.</summary>
    public IReadOnlyList<ResourceItem> ReferenceDocuments => _referenceDocuments ??= LoadReferenceDocuments();

    private static IReadOnlyList<ResourceItem> LoadReferenceDocuments()
    {
        try
        {
            return ReferenceDataManager.GetResources().Where(d => !string.IsNullOrWhiteSpace(d.Uid))
                .OrderBy(d => d.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return Array.Empty<ResourceItem>();
        }
    }

    /// <summary>The document picked to cite.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(CiteReferenceDocumentCommand))] private ResourceItem? _citeDocument;

    /// <summary>The page typed beside the picked document; blank or unreadable means no page.</summary>
    [ObservableProperty] private string _citePage = string.Empty;

    /// <summary>The reference as people read it: the cited document and page, or the free text.</summary>
    public string ReferenceDisplay => DocumentReference.Readable(Test.Reference, ReferenceDocuments);

    /// <summary>True when the reference is a cited Resources document (the readable line shows under the box).</summary>
    public bool IsReferenceDocument => DocumentReference.Parse(Test.Reference) is not null;

    private bool CanCiteDocument() => CiteDocument is not null;

    /// <summary>Cite Document: the Reference becomes the picked document and page.</summary>
    [RelayCommand(CanExecute = nameof(CanCiteDocument))]
    private void CiteReferenceDocument()
    {
        var page = int.TryParse(CitePage.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out var p) && p > 0 ? p : (int?)null;
        if (DocumentReference.For(CiteDocument, page) is not { } reference) return;
        Reference = reference.Token;
        OnPropertyChanged(nameof(Reference));
        RaiseReferenceDisplay();
    }

    /// <summary>Clears a cited document so the box takes free text again.</summary>
    [RelayCommand]
    private void ClearCitedDocument()
    {
        if (!IsReferenceDocument) return;
        Reference = string.Empty;
        OnPropertyChanged(nameof(Reference));
        RaiseReferenceDisplay();
    }

    private void RaiseReferenceDisplay()
    {
        OnPropertyChanged(nameof(ReferenceDisplay));
        OnPropertyChanged(nameof(IsReferenceDocument));
    }
}
