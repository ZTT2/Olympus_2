using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Documents;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A document in the Collections dialog's list, in reading order, with Move Up, Move Down and Remove.</summary>
public sealed record CollectionDocumentRow(string Title, string Detail, bool CanMoveUp, bool CanMoveDown, IRelayCommand MoveUp,
    IRelayCommand MoveDown, IRelayCommand Remove);

/// <summary>
/// The Collections dialog (RES.03; glossary: document collection): create, rename and delete document collections, and set the order
/// of each one's documents. Open Collection reads the chosen one in the document viewer. Staff only (the Library offers it to them).
/// </summary>
public sealed partial class DocumentCollectionsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly IReadOnlyList<ResourceItem> _documents;
    private readonly ResourceItem? _current;

    public DocumentCollectionsViewModel(DialogManager dialog, IReadOnlyList<ResourceItem> documents, ResourceItem? current)
    {
        _dialog = dialog;
        _documents = documents;
        _current = current is { Id: not null } ? current : null;
        Reload(null);
    }

    public string DialogTitle => "Collections";

    public string Subtitle => "Named sets of documents in reading order, such as an annual ACR packet. Open Collection reads them one after another.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCollections))]
    private IReadOnlyList<DocumentCollection> _collections = Array.Empty<DocumentCollection>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(AddCurrentText), nameof(CanAddCurrent))]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand), nameof(DeleteCommand), nameof(OpenCommand), nameof(AddCurrentCommand))]
    private DocumentCollection? _selected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDocuments))]
    private IReadOnlyList<CollectionDocumentRow> _documentRows = Array.Empty<CollectionDocumentRow>();

    [ObservableProperty] private string? _newName;
    [ObservableProperty] private string? _renameText;
    [ObservableProperty] private string? _message;

    /// <summary>Delete was clicked once: the second click deletes.</summary>
    [ObservableProperty] private bool _confirmingDelete;

    public bool HasCollections => Collections.Count > 0;
    public bool HasSelection => Selected is not null;
    public bool HasDocuments => DocumentRows.Count > 0;

    /// <summary>The document open in the Library can be added to the chosen collection.</summary>
    public bool CanAddCurrent => _current is { Id: { } id } && Selected is { } s && !s.ResourceIds.Contains(id);

    public string AddCurrentText => _current is null ? string.Empty : $"Add \"{TitleOf(_current)}\"";

    public string DeleteText => ConfirmingDelete ? "Delete It: Documents Stay" : "Delete Collection";

    partial void OnConfirmingDeleteChanged(bool value) => OnPropertyChanged(nameof(DeleteText));

    partial void OnSelectedChanged(DocumentCollection? value)
    {
        ConfirmingDelete = false;
        RenameText = value?.Name;
        BuildRows();
    }

    private void Reload(int? select)
    {
        try
        {
            Collections = DocumentCollections.All();
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn("Could not read the document collections", e);
            Message = "Could not read the collections.";
            Collections = Array.Empty<DocumentCollection>();
        }
        Selected = Collections.FirstOrDefault(c => c.Id == (select ?? Selected?.Id)) ?? Collections.FirstOrDefault();
        BuildRows();
        OnPropertyChanged(nameof(CanAddCurrent));
    }

    private void BuildRows()
    {
        if (Selected is not { } collection)
        {
            DocumentRows = Array.Empty<CollectionDocumentRow>();
            return;
        }
        var documents = DocumentCollections.Resolve(collection, _documents);
        DocumentRows = documents.Select((d, i) => new CollectionDocumentRow(TitleOf(d),
            string.Join(" · ", new[] { d.Modality, d.SubType, d.FileType }.Where(s => !string.IsNullOrWhiteSpace(s) && s != "—")),
            i > 0, i < documents.Count - 1,
            new RelayCommand(() => Change(() => DocumentCollections.Move(collection.Id, d.Id!.Value, -1))),
            new RelayCommand(() => Change(() => DocumentCollections.Move(collection.Id, d.Id!.Value, 1))),
            new RelayCommand(() => Change(() => DocumentCollections.Remove(collection.Id, d.Id!.Value))))).ToList();
    }

    private void Change(Action write)
    {
        Message = Attempt(write, "Could not change the collection.");
        Reload(Selected?.Id);
    }

    [RelayCommand]
    private void Create()
    {
        var id = 0;
        Message = Attempt(() => id = DocumentCollections.Create(NewName ?? string.Empty), "Could not add the collection.");
        if (Message is not null) return;
        NewName = null;
        if (_current?.Id is { } document) Attempt(() => DocumentCollections.Add(id, document), "Could not add the document.");
        Reload(id);
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Rename()
    {
        if (Selected is not { } collection) return;
        Change(() => DocumentCollections.Rename(collection.Id, RenameText ?? string.Empty));
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Delete()
    {
        if (Selected is not { } collection) return;
        if (!ConfirmingDelete)
        {
            ConfirmingDelete = true;
            return;
        }
        Message = Attempt(() => DocumentCollections.Delete(collection.Id), "Could not delete the collection.");
        Reload(null);
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void AddCurrent()
    {
        if (Selected is not { } collection || _current?.Id is not { } id) return;
        Change(() => DocumentCollections.Add(collection.Id, id));
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Open()
    {
        if (Selected is not { } collection) return;
        var documents = DocumentCollections.Resolve(collection, _documents);
        if (documents.Count == 0)
        {
            Message = "This collection has no documents yet.";
            return;
        }
        _dialog.Close(this, new CloseDialogOptions { Success = true });
        _ = DocumentOpener.OpenCollectionAsync(_dialog, collection.Name, documents);
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this, new CloseDialogOptions { Success = true });

    private static string TitleOf(ResourceItem document) => string.IsNullOrWhiteSpace(document.Title) ? document.FileName : document.Title.Trim();
}
