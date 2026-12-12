using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Add or edit one CBT item (a section or a content block) on the CBT page. The kind decides the fields: a section has a description,
/// text has formatted text (Markdown or Typst) with a small toolbar and a
/// preview that comes first (the source opens on demand; a Typst text shows as white pages and its errors), a video has a file or a web address, a picture and a file have a file, a link has a
/// web address. A section has an icon (searched, or suggested from its title), a colour and an optional picture, with a live preview
/// of its card. A chosen file is copied into the CBT folder on Save.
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
        _isSourceOpen = true;   // nothing to preview yet
        _textTab = SideBySideTab;
        if (IsExercise) LoadExerciseChoices();
        LoadExtras(null);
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
        _icon = CbtIcons.Current(existing.Icon);
        _color = existing.Color;
        _isTypst = existing.IsTypst;
        _isSourceOpen = string.IsNullOrWhiteSpace(existing.Body);
        if (_isTypst) QueueTypstPreview(immediately: true);
        LoadPreviewPicture();
        if (IsExercise) LoadExerciseChoices();
        LoadExtras(existing);
    }

    public string Kind { get; }
    public bool IsNew => _existing is null;

    public bool IsSection => Kind == CbtKinds.Section;
    public bool IsText => Kind == CbtKinds.Text;
    public bool IsLink => Kind == CbtKinds.Link;

    /// <summary>Added as an addendum of another block (glossary: CBT addendum): the title says so.</summary>
    public bool IsAddendum { get; init; }

    /// <summary>The kinds that take a file: a video, a picture or a file.</summary>
    public bool TakesFile => CbtKinds.HasFile(Kind);

    /// <summary>The file field shows for a video, a picture, a file and a section (its optional picture).</summary>
    public bool ShowsFileField => TakesFile || IsSection;

    public string FileLabel => IsSection ? "Picture" : "File";

    public string FileHint => IsSection
        ? "Optional. The picture shows as a banner across the top of the section's card, with the icon over it, and in place of the icon on its row. It is copied into Olympus and syncs."
        : "The file is copied into Olympus and syncs to the other computers (up to 512 MB).";

    /// <summary>A video and a link have a web address (a video's is optional when it has a file).</summary>
    public bool TakesUrl => Kind is CbtKinds.Video or CbtKinds.Link;

    /// <summary>Every kind but text has a short description; text has the formatted text instead.</summary>
    public bool TakesDescription => !IsText;

    public string KindLabel => CbtItemViewModel.KindLabelOf(Kind);

    public string DialogTitle => (IsNew ? "Add " : "Edit ") + KindLabel + (IsAddendum ? " Addendum" : string.Empty);

    public string Subtitle => Kind switch
    {
        CbtKinds.Section => "A section opens its own page. It can hold content and further sections.",
        CbtKinds.Text => "Formatted text in Markdown, or in Typst for maths, tables and figures. The preview shows it as the page will.",
        CbtKinds.Audio => "Choose a sound recording (MP3, WAV, M4A â€¦). It plays in Olympus.",
        CbtKinds.Video => "Choose a video file (it is copied into Olympus and syncs) or enter a web address (YouTube, Vimeo â€¦).",
        CbtKinds.Picture => "Choose a picture. It shows on the page.",
        CbtKinds.Exercise => "A brief and one action, Start Exercise, that opens a Sim Rad study or a Sim Med scenario in Prepare.",
        CbtKinds.File => "Choose a document (PDF, Word, PowerPoint â€¦). PDFs open in Olympus.",
        _ => "A web page that opens in the browser."
    };

    public string TitlePlaceholder => Kind switch
    {
        CbtKinds.Section => "e.g. Contrast reactions",
        CbtKinds.Text => "e.g. Why safety checks matter",
        CbtKinds.Video => "e.g. Measuring CTDI with a pencil chamber",
        CbtKinds.Audio => "e.g. Q&A: AEC on portables",
        CbtKinds.Picture => "e.g. Phantom set-up on the table",
        CbtKinds.File => "e.g. Annual survey checklist",
        CbtKinds.Exercise => "e.g. Find the strength that keeps CNR above 1.0",
        _ => "e.g. ACR Appropriateness Criteria"
    };

    public string DescriptionLabel => IsSection ? "Description" : IsExercise ? "Brief" : "Caption";

    [ObservableProperty] private string? _title;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewBlocks), nameof(PreviewEmpty))]
    private string? _body;

    [ObservableProperty] private string? _url;

    // ------------------------------------------------------------------ a section's icon

    /// <summary>A section's icon (a <see cref="CbtIcons"/> name); null shows the folder.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IconChoices), nameof(SuggestedIcons), nameof(PreviewIconKind), nameof(PreviewHasIcon), nameof(PreviewShowsInitials), nameof(PreviewAccent))]
    private string? _icon;

    /// <summary>Words that narrow the icon list.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IconChoices), nameof(NoIconMatches))]
    private string? _iconSearch;

    /// <summary>The icons the search matches, the chosen one marked (a section only).</summary>
    public IReadOnlyList<CbtIconChoice> IconChoices => IsSection
        ? CbtIcons.Find(IconSearch).Select(e => new CbtIconChoice(e.Name, CbtItemViewModel.IconOf(
            new CbtNode(0, _library, null, CbtKinds.Section, string.Empty, Icon: e.Name)), e.Name == (Icon ?? "FolderOpen"))).ToList()
        : [];

    public bool NoIconMatches => IsSection && IconChoices.Count == 0;

    [RelayCommand]
    private void ChooseIcon(CbtIconChoice? choice)
    {
        if (choice is null) return;
        Icon = choice.Name == "FolderOpen" ? null : choice.Name;
    }

    /// <summary>The Markdown text as the page will show it, for the preview (a Markdown text item only).</summary>
    public IReadOnlyList<CbtTextBlock> PreviewBlocks => IsText && !IsTypst ? CbtMarkdown.Parse(Body) : [];

    public bool PreviewEmpty => IsText && string.IsNullOrWhiteSpace(Body);

    // ------------------------------------------------------------------ the text's format and preview (option 4F with 4B and 4J)

    /// <summary>The text is Typst (white pages, maths, tables, figures) rather than Markdown (glossary: CBT text format).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMarkdown), nameof(PreviewBlocks), nameof(ShowsMarkdownPreview), nameof(ShowsTypstPreview), nameof(FormatHint))]
    private bool _isTypst;

    public bool IsMarkdown
    {
        get => !IsTypst;
        set => IsTypst = !value;
    }

    partial void OnIsTypstChanged(bool value)
    {
        TypstErrors = [];
        TypstPages = [];
        TypstOutOfDate = false;
        if (value) QueueTypstPreview(immediately: true);
    }

    public string FormatHint => IsTypst
        ? "Typst: = Heading, *bold*, _italic_, - list, + numbered list, $ maths $, #table(â€¦), #image(\"attached file\"). The preview is a white page."
        : "Markdown: ## Heading, **bold**, *italic*, - list, 1. numbered list, [link text](https://â€¦).";

    public bool ShowsMarkdownPreview => IsText && !IsTypst;
    public bool ShowsTypstPreview => IsText && IsTypst;

    /// <summary>The source text box shows beside the preview (preview first: it opens on demand; open for a new, empty text).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourceButtonText))]
    private bool _isSourceOpen;

    public string SourceButtonText => IsSourceOpen ? "Hide Source" : "Edit Source";

    [RelayCommand]
    private void ToggleSource() => IsSourceOpen = !IsSourceOpen;

    /// <summary>The Typst text's pages: the last version that worked (kept while the text has errors).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTypstPages))]
    private IReadOnlyList<Bitmap> _typstPages = [];

    public bool HasTypstPages => TypstPages.Count > 0;

    /// <summary>The Typst text's errors, each under the line it belongs to (empty when the text works).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTypstErrors))]
    private IReadOnlyList<TypstError> _typstErrors = [];

    public bool HasTypstErrors => TypstErrors.Count > 0;

    /// <summary>The text has errors, so the preview shows the last version that worked.</summary>
    [ObservableProperty] private bool _typstOutOfDate;

    /// <summary>A Typst preview is being drawn.</summary>
    [ObservableProperty] private bool _isDrawingTypst;

    private CancellationTokenSource? _typstWait;

    /// <summary>How long typing must pause before the Typst preview is drawn again.</summary>
    internal static TimeSpan TypstPause { get; set; } = TimeSpan.FromMilliseconds(400);

    partial void OnBodyChanged(string? value)
    {
        if (IsText && IsTypst) QueueTypstPreview(immediately: false);
    }

    /// <summary>Draws the Typst preview after a pause in typing (at once when <paramref name="immediately"/>).</summary>
    private void QueueTypstPreview(bool immediately)
    {
        _typstWait?.Cancel();
        var wait = _typstWait = new CancellationTokenSource();
        _ = DrawTypstAsync(immediately ? TimeSpan.Zero : TypstPause, wait.Token);
    }

    private async Task DrawTypstAsync(TimeSpan pause, CancellationToken token)
    {
        try
        {
            if (pause > TimeSpan.Zero) await Task.Delay(pause, token);
        }
        catch (TaskCanceledException)
        {
            return;
        }
        if (token.IsCancellationRequested) return;
        IsDrawingTypst = true;
        var source = Body;
        var files = TypstFiles();
        var result = await Task.Run(() => TypstRenderer.Render(source, files), CancellationToken.None);
        if (token.IsCancellationRequested) return;
        ShowTypst(result);
        IsDrawingTypst = false;
    }

    /// <summary>Draws the Typst preview now and waits for it (tests).</summary>
    internal async Task DrawTypstNowAsync()
    {
        _typstWait?.Cancel();
        var files = TypstFiles();
        var source = Body;
        ShowTypst(await Task.Run(() => TypstRenderer.Render(source, files)));
    }

    private void ShowTypst(TypstResult result)
    {
        TypstErrors = result.Errors;
        TypstOutOfDate = !result.IsSuccess && TypstPages.Count > 0;
        if (result.IsSuccess) TypstPages = result.Pages.Select(CbtItemViewModel.Decode).Where(b => b is not null).Select(b => b!).ToList();
    }

    /// <summary>The files a Typst text can use by name: its attached files, saved and newly chosen.</summary>
    private List<(string Name, string Path)> TypstFiles() =>
        Attachments.Select(a => (a.Name, Path: a.NewPath ?? a.Saved?.ResolvedFile))
            .Where(a => a.Path is not null).Select(a => (a.Name, a.Path!)).ToList();

    // ------------------------------------------------------------------ a section's colour and the live card preview (5A, 5D, 5F, 5G, 5I)

    /// <summary>A section's colour (a <see cref="CbtColors"/> name); null: none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ColorChoices), nameof(PreviewAccent))]
    private string? _color;

    /// <summary>"No colour", then the theme's eight colours, the chosen one marked.</summary>
    public IReadOnlyList<CbtColorChoice> ColorChoices => IsSection
        ? new[] { new CbtColorChoice(null, CbtItemViewModel.BrushOf("MutedColor"), Color is null) }
            .Concat(CbtColors.All.Select(c => new CbtColorChoice(c, CbtItemViewModel.BrushOf(CbtColors.ResourceKey(c)!), c == Color))).ToList()
        : [];

    [RelayCommand]
    private void ChooseColor(CbtColorChoice? choice)
    {
        if (choice is not null) Color = choice.Name;
    }

    /// <summary>Icons that fit the title (the first row of the icon list).</summary>
    public IReadOnlyList<CbtIconChoice> SuggestedIcons => IsSection
        ? CbtIcons.Suggest(Title).Select(e => new CbtIconChoice(e.Name, CbtItemViewModel.IconOf(
            new CbtNode(0, _library, null, CbtKinds.Section, string.Empty, Icon: e.Name)), e.Name == Icon)).ToList()
        : [];

    public bool HasSuggestedIcons => SuggestedIcons.Count > 0;

    /// <summary>The section card as it will look, for the preview beside the fields.</summary>
    private CbtItemViewModel PreviewCard => new(new CbtNode(0, _library, null, CbtKinds.Section,
        string.IsNullOrWhiteSpace(Title) ? "Section" : Title.Trim(), Body, Icon: Icon, Color: Color));

    public string PreviewTitle => string.IsNullOrWhiteSpace(Title) ? "Section title" : Title.Trim();
    public string PreviewInitials => PreviewCard.Initials;
    public IBrush PreviewAccent => PreviewCard.AccentBrush;
    public Lucide.Avalonia.LucideIconKind PreviewIconKind => PreviewCard.IconKind;
    public bool PreviewHasIcon => PreviewCard.HasIcon;
    public bool PreviewShowsInitials => !PreviewHasIcon && PreviewPicture is null;

    /// <summary>The chosen picture, for the preview's banner (null: none, or not a picture).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewShowsInitials), nameof(PreviewHasPicture))]
    private Bitmap? _previewPicture;

    public bool PreviewHasPicture => PreviewPicture is not null;

    private void LoadPreviewPicture()
    {
        if (!IsSection) return;
        var file = NewFile ?? (StoredPath is null ? null : GlobalConfig.ResolveAssetFileIn(StoredPath, CbtLibrary.Folder));
        byte[]? bytes = null;
        try
        {
            if (file is not null && File.Exists(file) && new FileInfo(file).Length <= CbtLibrary.MaxFileBytes) bytes = File.ReadAllBytes(file);
        }
        catch (IOException e)
        {
            LogService.Warn($"Could not read the section picture '{file}': {e.Message}");
        }
        catch (System.UnauthorizedAccessException e)
        {
            LogService.Warn($"Could not read the section picture '{file}': {e.Message}");
        }
        PreviewPicture = CbtItemViewModel.Decode(bytes);
    }

    partial void OnNewFileChanged(string? value) => LoadPreviewPicture();

    partial void OnStoredPathChanged(string? value) => LoadPreviewPicture();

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

    partial void OnTitleChanged(string? value)
    {
        TitleError = null;
        if (!IsSection) return;
        foreach (var name in new[] { nameof(SuggestedIcons), nameof(HasSuggestedIcons), nameof(PreviewTitle), nameof(PreviewInitials), nameof(PreviewAccent) })
            OnPropertyChanged(name);
    }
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
        if (string.IsNullOrWhiteSpace(Title) && !IsSection) Title = Path.GetFileNameWithoutExtension(path);
    }

    [RelayCommand]
    private async Task BrowseFile(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var filter = Kind switch
        {
            CbtKinds.Video => AttachableFileTypes.PickerFilter("Videos", AttachableFileTypes.Videos),
            CbtKinds.Audio => AttachableFileTypes.PickerFilter("Sound recordings", AttachableFileTypes.Audio),
            CbtKinds.Picture or CbtKinds.Section => AttachableFileTypes.PickerFilter("Pictures", AttachableFileTypes.Images),
            _ => AttachableFileTypes.PickerFilter("Documents", CbtLibrary.AllowedExtensions(CbtKinds.File))
        };
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = IsSection ? "Choose a picture for the section" : $"Choose a {KindLabel.ToLowerInvariant()}",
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

    // Each button writes the mark of the text's format: Markdown, or Typst.
    [RelayCommand] private void Bold() => Wrap(IsTypst ? "*" : "**", IsTypst ? "*" : "**", "bold text");
    [RelayCommand] private void Italic() => Wrap(IsTypst ? "_" : "*", IsTypst ? "_" : "*", "italic text");
    [RelayCommand] private void Heading() => PrefixLines(IsTypst ? "= " : "## ");
    [RelayCommand] private void BulletList() => PrefixLines("- ");
    [RelayCommand] private void NumberedList() => PrefixLines(IsTypst ? "+ " : "1. ");
    [RelayCommand] private void InsertLink() => Wrap(IsTypst ? "#link(\"https://\")[" : "[", IsTypst ? "]" : "](https://)", "link text");

    // Typst only: maths, a table and a figure from an attached picture.
    [RelayCommand] private void InsertMaths() => Wrap("$ ", " $", "E = m c^2");
    [RelayCommand] private void InsertTable() => Wrap("#table(columns: 2, [", "], [Value],\n  [kV], [80],\n)", "Setting");
    [RelayCommand] private void InsertFigure() => Wrap("#figure(image(\"", "\", width: 80%), caption: [Caption])", Attachments.FirstOrDefault(a => IsPictureName(a.Name))?.Name ?? "attached-picture.png");

    private static bool IsPictureName(string name) =>
        AttachableFileTypes.Images.Contains(Path.GetExtension(name).TrimStart('.'), System.StringComparer.OrdinalIgnoreCase);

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
        if (IsExercise && ExerciseUrl is null)
        {
            ValidationMessage = ExerciseOpensSimMed ? "Choose the Sim Med scenario." : "Choose the Sim Rad study.";
            return;
        }
        if (Kind is CbtKinds.Picture or CbtKinds.File or CbtKinds.Audio && !HasFile)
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

        if (ExtrasProblem() is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        if (IsText && IsTypst && !string.IsNullOrWhiteSpace(Body) && TypstRenderer.Render(Body, TypstFiles()) is { IsSuccess: false } typst)
        {
            // A Typst text that does not compile is not saved (option 4J): the errors show under the text.
            TypstErrors = typst.Errors;
            IsSourceOpen = true;
            ValidationMessage = "The Typst text has errors, listed under the text. Fix them before saving.";
            return;
        }

        CbtNode? saved = null;
        var copied = new List<string>();
        ValidationMessage = Attempt(() =>
        {
            var path = StoredPath.NullIfBlank();
            if (ShowsFileField && NewFile is not null)
            {
                path = CbtLibrary.CopyIntoLibrary(NewFile, Kind);
                copied.Add(path);
            }
            var node = (_existing ?? new CbtNode(0, _library, _parentId, Kind, string.Empty)) with
            {
                Title = Title!.Trim(),
                Body = Body.NullIfBlank(),
                FilePath = ShowsFileField ? path : null,
                Url = IsExercise ? ExerciseUrl : TakesUrl ? Url.NullIfBlank() : null,
                Icon = IsSection ? Icon : null,
                Color = IsSection ? Color : null,
                Format = IsText && IsTypst ? CbtFormats.Typst : null,
                Chapters = Plays ? ChaptersText.NullIfBlank() : null
            };
            var id = _existing is null ? CbtLibrary.Add(node) : node.Id;
            if (_existing is not null) CbtLibrary.Update(node);
            if (IsText) SaveAttachments(id, copied);
            SaveExtras(id, copied);
            saved = CbtLibrary.Get(id);
        }, "Could not save the item.");
        if (ValidationMessage is not null)
        {
            if (copied.Count > 0) CbtLibrary.RemoveUnusedFiles(copied);
            return;
        }

        Result = saved;
        Close(saved: true);
    }

    [RelayCommand]
    private void Cancel() => Close(saved: false);
}

/// <summary>One attached file in the text editor's list: a saved attachment, or a file chosen to attach on Save.</summary>
public sealed record CbtEditorAttachment(string Name, CbtNode? Saved, string? NewPath)
{
    public bool IsNew => NewPath is not null;
    public string Hint => IsNew ? "Attached on Save" : "Attached";
}

/// <summary>One icon in a section editor's icon list (glossary: CBT section icon).</summary>
public sealed record CbtIconChoice(string Name, Lucide.Avalonia.LucideIconKind Kind, bool IsChosen);

/// <summary>One colour in a section editor's colour row (glossary: CBT section colour); a null name is "No colour".</summary>
public sealed record CbtColorChoice(string? Name, IBrush Brush, bool IsChosen)
{
    public string Tip => Name ?? "No colour";
}
