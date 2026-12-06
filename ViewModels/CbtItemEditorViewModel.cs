using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Add or edit one CBT item (a section or a content block) on the CBT page. The kind decides the fields: a section has a description,
/// text has formatted text with a small toolbar, a video has a file or a web address, a picture and a file have a file, a link has a
/// web address. A chosen file is copied into the CBT folder on Save.
/// </summary>
public partial class CbtItemEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly CbtNode? _existing;
    private readonly string _library;
    private readonly int? _parentId;

    /// <summary>Add a new item of <paramref name="kind"/> at the end of the section <paramref name="parentId"/> (null: top of the library).</summary>
    public CbtItemEditorViewModel(DialogManager dialog, string library, int? parentId, string kind)
    {
        _dialog = dialog;
        _library = library;
        _parentId = parentId;
        Kind = kind;
    }

    /// <summary>Edit an existing item (a text block with its attached files).</summary>
    public CbtItemEditorViewModel(DialogManager dialog, CbtNode existing, IEnumerable<CbtNode>? attachments = null)
    {
        foreach (var a in attachments ?? []) Attachments.Add(new CbtEditorAttachment(a.Title, a, null));
        _dialog = dialog;
        _existing = existing;
        _library = existing.Library;
        _parentId = existing.ParentId;
        Kind = existing.Kind;
        _title = existing.Title;
        _body = existing.Body;
        _url = existing.Url;
        _storedPath = existing.FilePath;
    }

    public string Kind { get; }
    public bool IsNew => _existing is null;

    public bool IsSection => Kind == CbtKinds.Section;
    public bool IsText => Kind == CbtKinds.Text;
    public bool IsLink => Kind == CbtKinds.Link;

    /// <summary>The kinds that take a file: a video, a picture or a file.</summary>
    public bool TakesFile => CbtKinds.HasFile(Kind);

    /// <summary>A video and a link have a web address (a video's is optional when it has a file).</summary>
    public bool TakesUrl => Kind is CbtKinds.Video or CbtKinds.Link;

    /// <summary>Every kind but text has a short description; text has the formatted text instead.</summary>
    public bool TakesDescription => !IsText;

    public string KindLabel => CbtItemViewModel.KindLabelOf(Kind);

    public string DialogTitle => (IsNew ? "Add " : "Edit ") + KindLabel;

    public string Subtitle => Kind switch
    {
        CbtKinds.Section => "A section opens its own page. It can hold content and further sections.",
        CbtKinds.Text => "Formatted text: headings, bold, italic, lists and web links.",
        CbtKinds.Video => "Choose a video file (it is copied into Olympus and syncs) or enter a web address (YouTube, Vimeo …).",
        CbtKinds.Picture => "Choose a picture. It shows on the page.",
        CbtKinds.File => "Choose a document (PDF, Word, PowerPoint …). PDFs open in Olympus.",
        _ => "A web page that opens in the browser."
    };

    public string TitlePlaceholder => Kind switch
    {
        CbtKinds.Section => "e.g. Contrast reactions",
        CbtKinds.Text => "e.g. Why safety checks matter",
        CbtKinds.Video => "e.g. Measuring CTDI with a pencil chamber",
        CbtKinds.Picture => "e.g. Phantom set-up on the table",
        CbtKinds.File => "e.g. Annual survey checklist",
        _ => "e.g. ACR Appropriateness Criteria"
    };

    public string DescriptionLabel => IsSection ? "Description" : "Caption";

    [ObservableProperty] private string? _title;
    [ObservableProperty] private string? _body;
    [ObservableProperty] private string? _url;

    /// <summary>A newly chosen file (full path on this computer); null keeps the stored file.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileDisplay), nameof(HasFile))]
    private string? _newFile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileDisplay), nameof(HasFile))]
    private string? _storedPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    [ObservableProperty] private string? _titleError;
    [ObservableProperty] private string? _urlError;

    partial void OnTitleChanged(string? value) => TitleError = null;
    partial void OnUrlChanged(string? value) => UrlError = null;

    public bool HasFile => NewFile is not null || !string.IsNullOrWhiteSpace(StoredPath);
    public string FileDisplay => NewFile is { } f ? Path.GetFileName(f) : StoredPath is { } s ? Path.GetFileName(s) : "No file chosen";

    /// <summary>The text box's selection, kept by the view so the toolbar can wrap it (start, length).</summary>
    public (int Start, int Length) Selection { get; set; }

    /// <summary>Asks the view to put the caret and selection here after a toolbar edit.</summary>
    public event System.Action<int, int>? SelectionRequested;

    /// <summary>The saved item, set when Save succeeds.</summary>
    public CbtNode? Result { get; private set; }

    /// <summary>Uses a file chosen outside the picker (tests, drag and drop).</summary>
    public void UseFile(string path)
    {
        NewFile = path;
        if (string.IsNullOrWhiteSpace(Title)) Title = Path.GetFileNameWithoutExtension(path);
    }

    [RelayCommand]
    private async Task BrowseFile(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var filter = Kind switch
        {
            CbtKinds.Video => AttachableFileTypes.PickerFilter("Videos", AttachableFileTypes.Videos),
            CbtKinds.Picture => AttachableFileTypes.PickerFilter("Pictures", AttachableFileTypes.Images),
            _ => AttachableFileTypes.PickerFilter("Documents", CbtLibrary.AllowedExtensions(CbtKinds.File))
        };
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Choose a {KindLabel.ToLowerInvariant()}",
            AllowMultiple = false,
            FileTypeFilter = filter
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) UseFile(path);
    }

    [RelayCommand]
    private void ClearFile()
    {
        NewFile = null;
        StoredPath = null;
    }

    // ------------------------------------------------------------------ a text block's attached files

    /// <summary>The text's attached files: the saved ones still kept and the newly chosen ones (glossary: CBT attachment).</summary>
    public System.Collections.ObjectModel.ObservableCollection<CbtEditorAttachment> Attachments { get; } = new();

    /// <summary>Saved attachments taken off the list, deleted on Save.</summary>
    private readonly List<CbtNode> _removedAttachments = new();

    /// <summary>Adds files chosen outside the picker (tests, drag and drop).</summary>
    public void AttachFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths) Attachments.Add(new CbtEditorAttachment(Path.GetFileName(path), null, path));
    }

    [RelayCommand]
    private async Task AddAttachments(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Attach files",
            AllowMultiple = true,
            FileTypeFilter = AttachableFileTypes.PickerFilter("Documents, pictures and videos", CbtLibrary.AllowedExtensions(CbtKinds.Attachment))
        });
        var paths = new List<string>();
        foreach (var file in files)
            if (file.TryGetLocalPath() is { } path) paths.Add(path);
        AttachFiles(paths);
    }

    [RelayCommand]
    private void RemoveAttachment(CbtEditorAttachment? attachment)
    {
        if (attachment is null || !Attachments.Remove(attachment)) return;
        if (attachment.Saved is { } saved) _removedAttachments.Add(saved);
    }

    /// <summary>Deletes the attachments taken off the list and adds the new ones under the text (inside Save's attempt).</summary>
    private void SaveAttachments(int textId, List<string> copied)
    {
        foreach (var removed in _removedAttachments) CbtLibrary.Delete(removed.Id);
        foreach (var added in Attachments.Where(a => a.NewPath is not null))
        {
            var stored = CbtLibrary.CopyIntoLibrary(added.NewPath!, CbtKinds.Attachment);
            copied.Add(stored);
            CbtLibrary.Add(new CbtNode(0, _library, textId, CbtKinds.Attachment, added.Name, FilePath: stored));
        }
    }

    // ------------------------------------------------------------------ the text toolbar

    [RelayCommand] private void Bold() => Wrap("**", "**", "bold text");
    [RelayCommand] private void Italic() => Wrap("*", "*", "italic text");
    [RelayCommand] private void Heading() => PrefixLines("## ");
    [RelayCommand] private void BulletList() => PrefixLines("- ");
    [RelayCommand] private void NumberedList() => PrefixLines("1. ");
    [RelayCommand] private void InsertLink() => Wrap("[", "](https://)", "link text");

    /// <summary>Wraps the selection (or a placeholder) in marks and selects the text inside them.</summary>
    internal void Wrap(string before, string after, string placeholder)
    {
        var text = Body ?? string.Empty;
        var (start, length) = Clamp(text);
        var inner = length > 0 ? text.Substring(start, length) : placeholder;
        Body = text[..start] + before + inner + after + text[(start + length)..];
        SelectionRequested?.Invoke(start + before.Length, inner.Length);
    }

    /// <summary>Puts a mark at the start of every line the selection touches (a heading or a list).</summary>
    internal void PrefixLines(string prefix)
    {
        var text = Body ?? string.Empty;
        var (start, length) = Clamp(text);
        var lineStart = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
        var end = start + length;
        var lines = text[lineStart..end].Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var mark = prefix == "1. " ? $"{i + 1}. " : prefix;
            if (!lines[i].StartsWith(mark, System.StringComparison.Ordinal)) lines[i] = mark + lines[i];
        }
        var replaced = string.Join('\n', lines);
        Body = text[..lineStart] + replaced + text[end..];
        SelectionRequested?.Invoke(lineStart + replaced.Length, 0);
    }

    private (int Start, int Length) Clamp(string text)
    {
        var start = System.Math.Clamp(Selection.Start, 0, text.Length);
        var length = System.Math.Clamp(Selection.Length, 0, text.Length - start);
        return (start, length);
    }

    // ------------------------------------------------------------------ save

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = TitleError = UrlError = null;
        if (string.IsNullOrWhiteSpace(Title))
        {
            ValidationMessage = TitleError = "Enter a title.";
            return;
        }
        if (TakesUrl && !string.IsNullOrWhiteSpace(Url) && !CbtLibrary.IsWebAddress(Url.Trim()))
        {
            ValidationMessage = UrlError = "Enter a web address that starts with https:// (or http://).";
            return;
        }
        if (Kind == CbtKinds.Link && string.IsNullOrWhiteSpace(Url))
        {
            ValidationMessage = UrlError = "Enter the web address.";
            return;
        }
        if (Kind == CbtKinds.Video && !HasFile && string.IsNullOrWhiteSpace(Url))
        {
            ValidationMessage = "Choose a video file or enter a web address.";
            return;
        }
        if (Kind is CbtKinds.Picture or CbtKinds.File && !HasFile)
        {
            ValidationMessage = $"Choose a {KindLabel.ToLowerInvariant()}.";
            return;
        }
        if (NewFile is not null && !File.Exists(NewFile))
        {
            ValidationMessage = "The chosen file no longer exists.";
            return;
        }
        if (Attachments.FirstOrDefault(a => a.NewPath is { } p && !File.Exists(p)) is { } gone)
        {
            ValidationMessage = $"The attached file {gone.Name} no longer exists. Remove it from the list.";
            return;
        }

        CbtNode? saved = null;
        var copied = new List<string>();
        ValidationMessage = Attempt(() =>
        {
            var path = StoredPath.NullIfBlank();
            if (TakesFile && NewFile is not null)
            {
                path = CbtLibrary.CopyIntoLibrary(NewFile, Kind);
                copied.Add(path);
            }
            var node = (_existing ?? new CbtNode(0, _library, _parentId, Kind, string.Empty)) with
            {
                Title = Title!.Trim(),
                Body = Body.NullIfBlank(),
                FilePath = TakesFile ? path : null,
                Url = TakesUrl ? Url.NullIfBlank() : null
            };
            var id = _existing is null ? CbtLibrary.Add(node) : node.Id;
            if (_existing is not null) CbtLibrary.Update(node);
            if (IsText) SaveAttachments(id, copied);
            saved = CbtLibrary.Get(id);
        }, "Could not save the item.");
        if (ValidationMessage is not null)
        {
            if (copied.Count > 0) CbtLibrary.RemoveUnusedFiles(copied);
            return;
        }

        Result = saved;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}

/// <summary>One attached file in the text editor's list: a saved attachment, or a file chosen to attach on Save.</summary>
public sealed record CbtEditorAttachment(string Name, CbtNode? Saved, string? NewPath)
{
    public bool IsNew => NewPath is not null;
    public string Hint => IsNew ? "Attached on Save" : "Attached";
}
