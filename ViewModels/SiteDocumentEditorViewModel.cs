using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Add Document and Edit Document for a site document (the site documents decision): a new document copies its file into
/// Olympus; editing changes the title, type, date, expiry date and notes, never the file.
/// </summary>
public partial class SiteDocumentEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Sites _site;
    private readonly SiteDocument? _existing;

    public SiteDocumentEditorViewModel(DialogManager dialog, Sites site, SiteDocument? existing = null)
    {
        _dialog = dialog;
        _site = site;
        _existing = existing;
        if (existing is null) return;
        _title = existing.Title;
        _documentType = existing.DocumentType;
        _documentDate = existing.DocumentDate;
        _expiryDate = existing.ExpiryDate;
        _notes = existing.Notes;
    }

    public bool IsNew => _existing is null;
    public string DialogTitle => IsNew ? "Add Document" : "Edit Document";
    public string PrimaryText => IsNew ? "Add Document" : "Save Document";

    public string Subtitle => IsNew
        ? $"Keep a document for {_site.Name}: a certificate, a summary, a letter. The file is copied into Olympus and shared with your practice's other computers, so it must hold no patient names or other patient identifiers."
        : $"Change the details of this document of {_site.Name}. To replace the file, add the new one and delete this one.";

    public IReadOnlyList<string> DocumentTypes => SiteDocumentTypes.All;

    [ObservableProperty] private string? _title;
    [ObservableProperty] private string _documentType = SiteDocumentTypes.All[0];
    /// <summary>The date on the document; null for none.</summary>
    [ObservableProperty] private DateTime? _documentDate = DateTime.Today;
    /// <summary>Expires on: the day the document stops being valid; null for none (optional).</summary>
    [ObservableProperty] private DateTime? _expiryDate;
    [ObservableProperty] private string? _notes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileDisplay))]
    private string? _file;

    public string FileDisplay => _existing is { } d ? Path.GetFileName(d.FilePath ?? "") : File ?? "No file chosen";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    [ObservableProperty] private string? _fileError;
    [ObservableProperty] private string? _titleError;

    partial void OnFileChanged(string? value) => FileError = null;
    partial void OnTitleChanged(string? value) => TitleError = null;

    public SiteDocument? Result { get; private set; }

    /// <summary>Q5: an image pasted from the clipboard is used as the file (a new file only).</summary>
    [RelayCommand]
    private void PasteImage(PastedImage? image)
    {
        if (image is not null && IsNew) UseFile(image.WriteTemporaryFile());
    }

    /// <summary>Uses a file chosen outside the picker (tests, drag and drop).</summary>
    public void UseFile(string path)
    {
        File = path;
        if (string.IsNullOrWhiteSpace(Title)) Title = Path.GetFileNameWithoutExtension(path);
    }

    [RelayCommand]
    private async Task BrowseFile(Control? anchor)
    {
        if (!IsNew || TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the document file",
            AllowMultiple = false,
            FileTypeFilter = AttachableFileTypes.PickerFilter()
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) UseFile(path);
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = FileError = TitleError = null;
        if (IsNew && File is null)
        {
            ValidationMessage = FileError = "Choose the document file.";
            return;
        }

        var document = new SiteDocument
        {
            Id = _existing?.Id,
            SiteId = _site.SiteID ?? 0,
            Title = Title?.Trim(),
            DocumentType = DocumentType,
            DocumentDate = DocumentDate?.Date,
            ExpiryDate = ExpiryDate?.Date,
            Notes = Notes,
            FilePath = _existing?.FilePath,
            AddedBy = _existing?.AddedBy,
            AddedDate = _existing?.AddedDate
        };

        ValidationMessage = IsNew
            ? Attempt(() => SiteDocumentManager.Add(document, File!), "Could not add the document.")
            : Attempt(() => SiteDocumentManager.Update(document), "Could not save the document.");
        if (ValidationMessage is not null)
        {
            if (string.IsNullOrWhiteSpace(document.Title)) TitleError = ValidationMessage;
            return;
        }

        Result = document;
        if (SheetClose is { } close) close(true);
        else _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        if (SheetClose is { } close) close(false);
        else _dialog.Close(this);
    }

    /// <summary>
    /// Set when the editor is shown in the Site Workspace's side sheet (SWS-01) instead of as a dialog: it closes the sheet, true
    /// after a save.
    /// </summary>
    public Action<bool>? SheetClose { get; set; }
}
