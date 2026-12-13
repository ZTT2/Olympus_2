using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Documents;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A tag chip of the Library overview (RES.03): checking it shows only the documents with the tag.</summary>
public sealed record LibraryTagChip(string Name, bool IsOn, IRelayCommand Toggle);

/// <summary>A document collection on the Library overview (RES.03): its name, how many documents, and Open Collection.</summary>
public sealed record LibraryCollectionEntry(DocumentCollection Collection, IRelayCommand Open)
{
    public string Name => Collection.Name;
    public string CountText => Collection.Count.Plural("document");
}

/// <summary>A collection the open document can be added to (the reading view's Add to Collection menu).</summary>
public sealed record LibraryCollectionChoice(string Header, bool Contains, IRelayCommand Toggle);

/// <summary>
/// Document tags and collections in the Library (RES.03): tag chips over the overview filter its documents; the open document's tags
/// are typed in the reading view; collections are listed on the overview (Open Collection reads their documents in order in the
/// document viewer) and managed in the Collections dialog; Add to Collection puts the open document in one.
/// </summary>
public sealed partial class ResourceLibraryViewModel
{
    private Dictionary<int, List<string>> _documentTags = new();
    private List<DocumentCollection> _collections = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTagChips))]
    private IReadOnlyList<LibraryTagChip> _tagChips = Array.Empty<LibraryTagChip>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCollections))]
    private IReadOnlyList<LibraryCollectionEntry> _collectionEntries = Array.Empty<LibraryCollectionEntry>();

    [ObservableProperty] private IReadOnlyList<LibraryCollectionChoice> _collectionChoices = Array.Empty<LibraryCollectionChoice>();

    /// <summary>The tag whose documents the overview shows only; null for all.</summary>
    [ObservableProperty] private string? _tagFilter;

    /// <summary>The open document's tags as typed ("ACR, mammography").</summary>
    [ObservableProperty] private string? _articleTagsText;

    [ObservableProperty] private string? _collectionError;

    public bool HasTagChips => TagChips.Count > 0;
    public bool HasCollections => CollectionEntries.Count > 0;

    /// <summary>The open document's tags as pills.</summary>
    public IReadOnlyList<string> ArticleTags => Article?.Item is ResourceItem { Id: { } id } && _documentTags.TryGetValue(id, out var tags)
        ? tags : Array.Empty<string>();

    public bool CanEditDocuments => ClientAccess.CanEdit(GlobalConfig.currentUser) || GlobalConfig.currentUser is null;

    partial void OnTagFilterChanged(string? value)
    {
        if (_buildingFilters) return;
        RefreshAfterFilter();
    }

    /// <summary>A document passes the tag chip that is on.</summary>
    private bool PassesTag(ResourceItem document) => TagFilter is not { } tag ||
                                                     (document.Id is { } id && _documentTags.TryGetValue(id, out var tags) &&
                                                      tags.Contains(tag, StringComparer.CurrentCultureIgnoreCase));

    /// <summary>Reads the tags and collections again and builds the chips, the overview's collections and the Add to Collection menu.</summary>
    private void RebuildTagsAndCollections()
    {
        try
        {
            _documentTags = DocumentTags.All();
            _collections = DocumentCollections.All();
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn("Could not read the document tags and collections", e);
            _documentTags = new Dictionary<int, List<string>>();
            _collections = new List<DocumentCollection>();
        }
        var names = DocumentTags.Names(_documentTags);
        if (TagFilter is { } on && !names.Contains(on, StringComparer.CurrentCultureIgnoreCase)) TagFilter = null;
        TagChips = names.Select(n => new LibraryTagChip(n, string.Equals(n, TagFilter, StringComparison.CurrentCultureIgnoreCase),
            new RelayCommand(() => TagFilter = string.Equals(n, TagFilter, StringComparison.CurrentCultureIgnoreCase) ? null : n))).ToList();
        CollectionEntries = _collections.Select(c => new LibraryCollectionEntry(c, new RelayCommand(() => OpenCollection(c)))).ToList();
        RebuildArticleCollections();
    }

    /// <summary>After the open document changed: its tags in the box and the Add to Collection menu.</summary>
    private void RebuildArticleCollections()
    {
        ArticleTagsText = RecordTagsText();
        OnPropertyChanged(nameof(ArticleTags));
        CollectionChoices = Article?.Item is ResourceItem { Id: { } id }
            ? _collections.Select(c => new LibraryCollectionChoice(c.Name, c.ResourceIds.Contains(id), new RelayCommand(() => ToggleInCollection(c, id)))).ToList()
            : Array.Empty<LibraryCollectionChoice>();
    }

    private string RecordTagsText() => Models.Records.RecordTags.FormatInput(ArticleTags);

    /// <summary>Saves the open document's tags as typed.</summary>
    [RelayCommand]
    private void SaveTags()
    {
        CollectionError = null;
        if (Article?.Item is not ResourceItem { Id: { } id }) return;
        var tags = Models.Records.RecordTags.ParseInput(ArticleTagsText);
        if ((CollectionError = WriteOrError(() => DocumentTags.Set(id, tags), "Could not save the tags.")) is not null) return;
        RefreshAfterFilter();   // reads the tags again (RebuildOverview)
    }

    private void ToggleInCollection(DocumentCollection collection, int resourceId)
    {
        CollectionError = WriteOrError(() =>
        {
            if (collection.ResourceIds.Contains(resourceId)) DocumentCollections.Remove(collection.Id, resourceId);
            else DocumentCollections.Add(collection.Id, resourceId);
        }, "Could not change the collection.");
        RebuildTagsAndCollections();
    }

    /// <summary>Every document of every tab (what a collection resolves against).</summary>
    internal IReadOnlyList<ResourceItem> AllDocuments() => _page.Tabs.SelectMany(t => t.Resources).ToList();

    /// <summary>Reads a collection's documents one after another in the document viewer.</summary>
    private void OpenCollection(DocumentCollection collection)
    {
        CollectionError = null;
        var documents = DocumentCollections.Resolve(collection, AllDocuments());
        if (documents.Count == 0)
        {
            CollectionError = $"\"{collection.Name}\" has no documents yet. Open a document and use Add to Collection.";
            return;
        }
        _ = DocumentOpener.OpenCollectionAsync(_page.Dialog, collection.Name, documents);
    }

    /// <summary>The Collections dialog: create, rename, delete, and order each collection's documents.</summary>
    [RelayCommand]
    private void ManageCollections()
    {
        var manager = new DocumentCollectionsViewModel(_page.Dialog, AllDocuments(), Article?.Item as ResourceItem);
        _page.Dialog.CreateDialog(manager).WithSuccessCallback(_ => RebuildTagsAndCollections())
            .WithCancelCallback(RebuildTagsAndCollections).Dismissible().Show();
    }
}
