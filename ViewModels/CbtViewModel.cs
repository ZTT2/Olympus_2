using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Services;
using Olympus_2.Services.Sync;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The CBT page (sidebar Education and training › CBT; administrators, physicists and trainees): the shared CBT library of written
/// and video content, in two libraries, Medical and Physics (D285, D286). A library and each section is a page: one ordered list
/// where sections (rows that open their own page, with no depth limit) and content blocks mix in any order. The breadcrumb at the
/// top shows where the page is. Search, Recently viewed and Browse (the tree of every section) are expandable panels above the
/// page; the View switch shows the page as a list (Page) or as shelves of tiles, one per section (Shelves). Videos play inside
/// Olympus. Administrators and physicists add, edit, order (drag or arrows) and delete; trainees read.
/// </summary>
public sealed partial class CbtViewModel : PageViewModel, IDisposable
{
    public const string Lead = "Shared training library: written and video content in Medical and Physics.";

    /// <summary>The most search results shown.</summary>
    public const int MaxSearchResults = 50;

    /// <summary>Where the page was last, so the next visit opens there (the page is new on every visit).</summary>
    private static (string? Library, int? SectionId) _last;

    /// <summary>Which of the three panels are open, kept for the session.</summary>
    private static (bool Search, bool Recent, bool Browse) _panels = (true, false, false);

    private List<CbtNode> _all = new();
    private List<(string Library, int? SectionId)> _recent;
    private readonly Action<IReadOnlyCollection<string>, IReadOnlyCollection<string>> _syncHandler;
    private bool _disposed;

    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;

    protected override ToastManager? Toasts => Toast;

    public CbtViewModel()
    {
        PageName = ApplicationPageNames.Cbt;
        Dialog = new DialogManager();
        Dialog.Register<CbtItemEditorView, CbtItemEditorViewModel>();
        Dialog.Register<DocumentViewerView, DocumentViewerViewModel>();
        Dialog.Register<VideoPlayerView, VideoPlayerViewModel>();
        Toast = new ToastManager();
        var user = GlobalConfig.currentUser;
        // Nobody signed in is the test suite, which may write (ClientAccess.EnsureCanEdit); in the app the page is reached signed in.
        CanEdit = user is null || ClientAccess.CanEdit(user);
        (_library, _sectionId) = _last;
        (_isSearchOpen, _isRecentOpen, _isBrowseOpen) = _panels;
        _isShelves = CbtViewStore.LoadShelves();
        _recent = CbtViewStore.LoadRecent();
        _syncHandler = (tables, _) =>
        {
            if (tables.Contains("CbtNodes", StringComparer.OrdinalIgnoreCase)) Dispatcher.UIThread.Post(ReloadAfterSync);
        };
        AppSyncNotifier.Changed += _syncHandler;
        Reload();
    }

    /// <summary>Administrators and physicists change the library; trainees read it.</summary>
    public bool CanEdit { get; }

    /// <summary>The library shown, or null on the CBT start page (the two library cards).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome), nameof(IsInLibrary), nameof(ShowPage), nameof(ShowShelves), nameof(ShowAddBar))]
    private string? _library;

    /// <summary>The section shown, or null at the top of <see cref="Library"/>.</summary>
    [ObservableProperty] private int? _sectionId;

    public bool IsHome => Library is null;
    public bool IsInLibrary => Library is not null;

    [ObservableProperty] private string _title = "CBT";
    [ObservableProperty] private string _pageLead = Lead;

    public BulkObservableCollection<CbtCrumb> Crumbs { get; } = new();
    public BulkObservableCollection<CbtItemViewModel> Items { get; } = new();

    /// <summary>The Browse panel: both libraries and every section, opened along the path to the page shown.</summary>
    public BulkObservableCollection<CbtOutlineItem> Outline { get; } = new();

    /// <summary>The Shelves view: the page's own content first ("On this page"), then one shelf per section on the page.</summary>
    public BulkObservableCollection<CbtShelf> Shelves { get; } = new();

    public BulkObservableCollection<CbtSearchResult> SearchResults { get; } = new();
    public BulkObservableCollection<CbtRecentPage> Recent { get; } = new();

    /// <summary>The start page's two cards.</summary>
    public BulkObservableCollection<CbtLibraryCard> Libraries { get; } = new();

    /// <summary>The Browse line of the page shown (kept in step with navigation; choosing a line navigates).</summary>
    [ObservableProperty] private CbtOutlineItem? _selectedOutline;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyState), nameof(ShowEmptyReadOnly), nameof(ShowAddBar))]
    private bool _isEmpty;

    /// <summary>An empty library or section, for an account that can add.</summary>
    public bool ShowEmptyState => IsEmpty && CanEdit && !IsSearching;

    /// <summary>An empty library or section, for a trainee.</summary>
    public bool ShowEmptyReadOnly => IsEmpty && !CanEdit && !IsSearching;

    public string EmptyTitle => SectionId is null ? $"{Library} has no content yet" : "This section is empty";

    public string EmptyHint => CanEdit
        ? "Add a section to organise the library, or add text, a video, a picture, a file or a link."
        : "An administrator or physicist adds the content.";

    // ------------------------------------------------------------------ view switch and panels

    /// <summary>Shelves (option 8) instead of the page list; remembered for the account.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPageView), nameof(ShowPage), nameof(ShowShelves), nameof(ShowAddBar))]
    private bool _isShelves;

    public bool IsPageView
    {
        get => !IsShelves;
        set => IsShelves = !value;
    }

    partial void OnIsShelvesChanged(bool value) => CbtViewStore.SaveShelves(value);

    public bool ShowPage => IsInLibrary && !IsShelves && !IsSearching;
    public bool ShowShelves => IsInLibrary && IsShelves && !IsSearching;

    /// <summary>The Add bar under the page's blocks (Page view, an account that can add, a page with blocks).</summary>
    public bool ShowAddBar => ShowPage && CanEdit && !IsEmpty;

    [ObservableProperty] private bool _isSearchOpen;
    [ObservableProperty] private bool _isRecentOpen;
    [ObservableProperty] private bool _isBrowseOpen;

    partial void OnIsSearchOpenChanged(bool value) => _panels.Search = value;
    partial void OnIsRecentOpenChanged(bool value) => _panels.Recent = value;
    partial void OnIsBrowseOpenChanged(bool value) => _panels.Browse = value;

    // ------------------------------------------------------------------ search

    /// <summary>Words to find in titles, text, file names and web addresses of both libraries (every word must match).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearching), nameof(ShowPage), nameof(ShowShelves), nameof(ShowAddBar), nameof(ShowEmptyState),
        nameof(ShowEmptyReadOnly), nameof(ShowHome))]
    private string? _searchText;

    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);

    /// <summary>The start page's library cards (hidden while results show).</summary>
    public bool ShowHome => IsHome && !IsSearching;

    [ObservableProperty] private string _searchSummary = string.Empty;

    partial void OnSearchTextChanged(string? value) => RunSearch();

    [RelayCommand]
    private void ClearSearch() => SearchText = null;

    private void RunSearch()
    {
        var terms = (SearchText ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length == 0)
        {
            SearchResults.ReplaceAll([]);
            SearchSummary = string.Empty;
            return;
        }
        var byId = _all.ToDictionary(n => n.Id);
        var phrase = string.Join(' ', terms);
        var found = _all.Where(n => terms.All(t => SearchTextOf(n).Contains(t, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(n => n.Title.Contains(phrase, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        SearchResults.ReplaceAll(found.Take(MaxSearchResults).Select(n => ResultOf(n, byId)));
        SearchSummary = found.Count switch
        {
            0 => "Nothing matches. Try fewer or shorter words.",
            > MaxSearchResults => $"The first {MaxSearchResults} of {found.Count} matches",
            _ => found.Count.Plural("match", "matches")
        };
    }

    private static string SearchTextOf(CbtNode n) => string.Join(' ', n.Title,
        n.Kind == CbtKinds.Text ? CbtMarkdown.PlainText(n.Body ?? string.Empty) : n.Body,
        n.FilePath is { } f ? Path.GetFileName(f) : null, n.Url);

    private CbtSearchResult ResultOf(CbtNode n, IReadOnlyDictionary<int, CbtNode> byId)
    {
        // The page that shows it: a section opens itself; an attachment shows on its text's page; anything else on its section's page.
        var holder = n.IsAttachment && n.ParentId is { } textId && byId.TryGetValue(textId, out var text) ? text : n;
        int? page = n.IsSection ? n.Id : holder.ParentId;
        var where = new List<string> { n.Library };
        if (holder.ParentId is { } parent && byId.TryGetValue(parent, out var section)) where.AddRange(PathOf(section).Select(p => p.Title));
        if (n.IsAttachment && holder != n) where.Add(holder.Title);
        return new CbtSearchResult(n.Title, string.Join(" › ", where), n.IsAttachment ? "Attached file" : CbtItemViewModel.KindLabelOf(n.Kind),
            CbtItemViewModel.IconOf(n.Kind), n.Library, page);
    }

    [RelayCommand]
    private void OpenSearchResult(CbtSearchResult? result)
    {
        if (result is null) return;
        SearchText = null;
        Navigate(result.Library, result.SectionId);
    }

    // ------------------------------------------------------------------ loading

    private bool _syncingOutline;

    partial void OnSelectedOutlineChanged(CbtOutlineItem? value)
    {
        if (_syncingOutline || value is null || value.Matches(Library, SectionId)) return;
        Navigate(value.Library, value.SectionId);
    }

    /// <summary>Reads the whole library (one query) and shows the current page.</summary>
    [RelayCommand]
    public void Reload() =>
        _ = Loading.Run("the CBT library", () => CbtLibrary.GetAll(), all =>
        {
            _all = all;
            Show();
            RunSearch();
        });

    private void ReloadAfterSync()
    {
        if (!_disposed) Reload();
    }

    /// <summary>Opens a library's top page (null: the CBT start page).</summary>
    public void Navigate(string? library, int? sectionId)
    {
        Library = library;
        SectionId = library is null ? null : sectionId;
        Show();
    }

    /// <summary>Builds the breadcrumb, the panels and the blocks of the current page from the last read.</summary>
    private void Show()
    {
        // A section that is gone (deleted here or on another computer) falls back to the top of its library.
        if (Library is not null && SectionId is { } id && _all.All(n => n.Id != id || !n.IsSection))
            SectionId = null;
        var section = SectionId is { } sid ? _all.First(n => n.Id == sid) : null;
        if (section is not null && section.Library != Library) Library = section.Library;
        _last = (Library, SectionId);

        var path = section is null ? new List<CbtNode>() : PathOf(section);
        Title = section?.Title ?? Library ?? "CBT";
        PageLead = section is not null
            ? section.Body ?? CbtItemViewModel.CountText(Count(section.Id).Sections, Count(section.Id).Items)
            : Library is { } lib ? LibraryLead(lib) : Lead;

        var crumbs = new List<CbtCrumb> { new("CBT", null, null, Library is null) };
        if (Library is not null) crumbs.Add(new CbtCrumb(Library, Library, null, section is null));
        crumbs.AddRange(path.Select(p => new CbtCrumb(p.Title, p.Library, p.Id, p.Id == section!.Id)));
        Crumbs.ReplaceAll(crumbs);

        Libraries.ReplaceAll(CbtLibraries.All.Select(l =>
        {
            var all = _all.Where(n => n.Library == l && !n.IsAttachment).ToList();
            return new CbtLibraryCard(l, LibraryLead(l), CbtItemViewModel.CountText(all.Count(n => n.IsSection), all.Count(n => !n.IsSection)));
        }));

        if (Library is null)
        {
            Items.ReplaceAll([]);
            Shelves.ReplaceAll([]);
        }
        else
        {
            Items.ReplaceAll(ItemsUnder(Library, SectionId));
            Shelves.ReplaceAll(BuildShelves());
            foreach (var picture in Items.Concat(Shelves.SelectMany(s => s.Tiles)).Where(i => i.IsPicture)) _ = picture.LoadPictureAsync();
        }
        IsEmpty = Library is not null && Items.Count == 0;
        OnPropertyChanged(nameof(EmptyTitle));
        BuildOutline(path);
        RememberRecent();
    }

    /// <summary>The blocks of a page, in order, each text block with its attachments.</summary>
    private List<CbtItemViewModel> ItemsUnder(string library, int? sectionId)
    {
        var children = _all.Where(n => n.Library == library && n.ParentId == sectionId && !n.IsAttachment).ToList();
        var attachments = _all.Where(n => n.IsAttachment).ToLookup(n => n.ParentId);
        return children.Select((n, i) =>
        {
            var (s, c) = n.IsSection ? Count(n.Id) : (0, 0);
            return new CbtItemViewModel(n, s, c, i == 0, i == children.Count - 1, n.Kind == CbtKinds.Text ? attachments[n.Id] : null);
        }).ToList();
    }

    private List<CbtShelf> BuildShelves()
    {
        var shelves = new List<CbtShelf>();
        var here = Items.Where(i => i.IsContent).ToList();
        if (here.Count > 0) shelves.Add(new CbtShelf("On this page", null, here));
        foreach (var section in Items.Where(i => i.IsSection))
            shelves.Add(new CbtShelf(section.Title, section.Id, ItemsUnder(section.Node.Library, section.Id)));
        return shelves;
    }

    private static string LibraryLead(string library) => library == CbtLibraries.Medical
        ? "Clinical knowledge: patient care, safety, anatomy and protocols."
        : "Physics: imaging physics, dose, quality control and radiation safety.";

    /// <summary>The sections from the top of the library down to <paramref name="section"/>, from the last read.</summary>
    private List<CbtNode> PathOf(CbtNode section)
    {
        var byId = _all.ToDictionary(n => n.Id);
        var path = new List<CbtNode>();
        var seen = new HashSet<int>();
        for (CbtNode? n = section; n is not null && seen.Add(n.Id) && path.Count < CbtLibrary.MaxDepth;
             n = n.ParentId is { } p ? byId.GetValueOrDefault(p) : null)
            path.Insert(0, n);
        return path;
    }

    /// <summary>How many sections and content items are anywhere under a section (attached files are part of their text).</summary>
    private (int Sections, int Items) Count(int sectionId)
    {
        var under = CbtLibrary.Subtree(_all, sectionId).Where(n => n.Id != sectionId && !n.IsAttachment).ToList();
        return (under.Count(n => n.IsSection), under.Count(n => !n.IsSection));
    }

    private void BuildOutline(IReadOnlyList<CbtNode> path)
    {
        var open = path.Select(p => p.Id).ToHashSet();
        var sections = _all.Where(n => n.IsSection).ToLookup(n => (n.Library, n.ParentId));
        CbtOutlineItem? current = null;

        CbtOutlineItem Make(CbtNode n, int depth, HashSet<int> seen)
        {
            var item = new CbtOutlineItem(n.Title, n.Library, n.Id, depth) { IsExpanded = open.Contains(n.Id) };
            if (n.Id == SectionId) current = item;
            if (depth < CbtLibrary.MaxDepth)
                foreach (var child in sections[(n.Library, n.Id)])
                    if (seen.Add(child.Id)) item.Children.Add(Make(child, depth + 1, seen));
            return item;
        }

        var roots = CbtLibraries.All.Select(l =>
        {
            var root = new CbtOutlineItem(l, l, null, 0) { IsExpanded = true };
            if (Library == l && SectionId is null) current = root;
            var seen = new HashSet<int>();
            foreach (var top in sections[(l, (int?)null)])
                if (seen.Add(top.Id)) root.Children.Add(Make(top, 1, seen));
            return root;
        }).ToList();

        _syncingOutline = true;
        try
        {
            Outline.ReplaceAll(roots);
            SelectedOutline = current;
        }
        finally
        {
            _syncingOutline = false;
        }
    }

    /// <summary>Puts the page shown first in Recently viewed (kept for the account) and lists the others that still exist.</summary>
    private void RememberRecent()
    {
        if (Library is { } library)
        {
            var page = (library, SectionId);
            if (_recent.Count == 0 || _recent[0] != page)
            {
                _recent.Remove(page);
                _recent.Insert(0, page);
                if (_recent.Count > CbtViewStore.RecentCount) _recent.RemoveRange(CbtViewStore.RecentCount, _recent.Count - CbtViewStore.RecentCount);
                CbtViewStore.SaveRecent(_recent);
            }
        }
        var byId = _all.Where(n => n.IsSection).ToDictionary(n => n.Id);
        Recent.ReplaceAll(_recent
            .Where(p => p != (Library, SectionId))
            .Where(p => p.SectionId is null || byId.TryGetValue(p.SectionId.Value, out var s) && s.Library == p.Library)
            .Select(p =>
            {
                if (p.SectionId is not { } id) return new CbtRecentPage(p.Library, "Library", p.Library, null, LucideIconKindFor(p.Library));
                var trail = PathOf(byId[id]);
                var where = string.Join(" › ", new[] { p.Library }.Concat(trail.Take(trail.Count - 1).Select(t => t.Title)));
                return new CbtRecentPage(byId[id].Title, where, p.Library, id, LucideIconKind.FolderOpen);
            }));
        OnPropertyChanged(nameof(HasRecent));
    }

    private static LucideIconKind LucideIconKindFor(string library) =>
        library == CbtLibraries.Medical ? LucideIconKind.Stethoscope : LucideIconKind.Atom;

    public bool HasRecent => Recent.Count > 0;

    // ------------------------------------------------------------------ navigation

    [RelayCommand]
    private void OpenLibrary(string? library) => Navigate(library, null);

    [RelayCommand]
    private void OpenCrumb(CbtCrumb? crumb)
    {
        if (crumb is null || crumb.IsCurrent) return;
        Navigate(crumb.Library, crumb.SectionId);
    }

    /// <summary>Goes one step up the breadcrumb (Alt+Up).</summary>
    [RelayCommand]
    private void GoUp()
    {
        if (Crumbs.Count < 2) return;
        var up = Crumbs[^2];
        Navigate(up.Library, up.SectionId);
    }

    /// <summary>Opens a section row's page.</summary>
    [RelayCommand]
    private void OpenSection(CbtItemViewModel? item)
    {
        if (item is { IsSection: true }) Navigate(item.Node.Library, item.Id);
    }

    [RelayCommand]
    private void OpenRecent(CbtRecentPage? page)
    {
        if (page is not null) Navigate(page.Library, page.SectionId);
    }

    /// <summary>A shelf's heading opens that section's page.</summary>
    [RelayCommand]
    private void OpenShelf(CbtShelf? shelf)
    {
        if (shelf?.SectionId is { } id && Library is { } library) Navigate(library, id);
    }

    /// <summary>A shelf tile: a section opens; a video plays; a picture, file or link opens; text shows on its page in the Page view.</summary>
    [RelayCommand]
    private async Task OpenTile(Control? anchor)
    {
        if (ItemOf(anchor) is not { } item) return;
        switch (item.Kind)
        {
            case CbtKinds.Section:
                Navigate(item.Node.Library, item.Id);
                break;
            case CbtKinds.Video:
                await Play(anchor);
                break;
            case CbtKinds.Picture:
            case CbtKinds.File:
                await OpenFile(anchor);
                break;
            case CbtKinds.Link:
                await OpenUrlOf(item, anchor);
                break;
            default:
                IsShelves = false;
                Navigate(item.Node.Library, item.Node.ParentId);
                break;
        }
    }

    // ------------------------------------------------------------------ content

    /// <summary>A video: plays its file inside Olympus (the video player), or opens its web address in the browser.</summary>
    [RelayCommand]
    private async Task Play(Control? anchor)
    {
        if (ItemOf(anchor) is not { IsVideo: true } item) return;
        if (!item.HasFile)
        {
            await OpenUrlOf(item, anchor);
            return;
        }
        if (ExistingFile(item.Node, item.FileMissing) is { } file) await PlayFile(item.Title, file, anchor);
    }

    /// <summary>
    /// Plays a video file in the video player; when the player cannot start on this computer, in the computer's own player.
    /// </summary>
    private async Task PlayFile(string title, string file, Control? anchor)
    {
        if (VideoEngine.TryGet() is { } engine)
        {
            Dialog.CreateDialog(new VideoPlayerViewModel(Dialog, engine, title, file)).Dismissible().Show();
            return;
        }
        await OpenInProgram(file, anchor);
    }

    /// <summary>A file block (and a picture): a PDF or a picture shows in Olympus; other files open in their program.</summary>
    [RelayCommand]
    private async Task OpenFile(Control? anchor)
    {
        if (ItemOf(anchor) is not { } item || ExistingFile(item.Node, item.FileMissing) is not { } file) return;
        await OpenStoredFile(item.Title, file, anchor);
    }

    /// <summary>An attachment chip under a text block.</summary>
    [RelayCommand]
    private async Task OpenAttachment(Control? anchor)
    {
        if (anchor?.DataContext is not CbtAttachmentViewModel attachment || ExistingFile(attachment.Node, attachment.FileMissing) is not { } file)
            return;
        if (attachment.IsVideo) await PlayFile(attachment.FileName, file, anchor);
        else await OpenStoredFile(attachment.FileName, file, anchor);
    }

    private async Task OpenStoredFile(string title, string file, Control? anchor)
    {
        var kind = DocumentTypes.KindOf(file);
        if (kind is DocumentKind.Pdf or DocumentKind.Image)
        {
            var viewer = new DocumentViewerViewModel(Dialog, title, file);
            Dialog.CreateDialog(viewer).Dismissible().Show();
            _ = viewer.LoadAsync();
            return;
        }
        await OpenInProgram(file, anchor);
    }

    [RelayCommand]
    private async Task OpenLink(Control? anchor)
    {
        if (ItemOf(anchor) is { } item) await OpenUrlOf(item, anchor);
    }

    /// <summary>A web link inside text (the text view passes the address).</summary>
    [RelayCommand]
    private async Task OpenTextLink(string? url)
    {
        if (!CbtLibrary.IsWebAddress(url) || !await LauncherService.OpenUrlAsync(null, url))
            NotifyUser("CBT", "The web address could not be opened.", success: false);
    }

    /// <summary>The item's file on this computer, or null after telling the user why not.</summary>
    private string? ExistingFile(CbtNode node, bool missing)
    {
        if (node.ResolvedFile is { } file && File.Exists(file)) return file;
        NotifyUser("CBT", missing
            ? "The file is not on this computer yet. Sync brings it down; try again after the next sync."
            : "The file could not be found.", success: false);
        return null;
    }

    private async Task OpenInProgram(string file, Control? anchor)
    {
        var result = await LauncherService.OpenFileAsync(anchor, file);
        if (result == OpenFileResult.Opened) return;
        var message = result == OpenFileResult.NotAllowed
            ? "Olympus does not open this type of file. You can find it in its folder."
            : "The file could not be opened.";
        NotifyUser("CBT", message, "Show in folder", () => _ = LauncherService.ShowInFolderAsync(anchor, file));
    }

    private async Task OpenUrlOf(CbtItemViewModel item, Control? anchor)
    {
        if (!await LauncherService.OpenUrlAsync(anchor, item.Url))
            NotifyUser("CBT", "The web address could not be opened.", success: false);
    }

    private static CbtItemViewModel? ItemOf(Control? anchor) => anchor?.DataContext as CbtItemViewModel;

    // ------------------------------------------------------------------ editing

    /// <summary>Adds an item of a kind at the end of the page (the Add menu, the Add bar and the empty state's buttons).</summary>
    [RelayCommand]
    private void Add(string? kind)
    {
        if (!CanEdit || Library is null || !CbtKinds.All.Contains(kind)) return;
        OpenEditor(new CbtItemEditorViewModel(Dialog, Library, SectionId, kind!), added: true);
    }

    [RelayCommand]
    private void Edit(Control? anchor)
    {
        if (!CanEdit || ItemOf(anchor) is not { } item) return;
        OpenEditor(new CbtItemEditorViewModel(Dialog, item.Node, item.Attachments.Select(a => a.Node)), added: false);
    }

    /// <summary>Edits the section the page shows (its title and description).</summary>
    [RelayCommand]
    private void EditSection()
    {
        if (!CanEdit || SectionId is not { } id || _all.FirstOrDefault(n => n.Id == id) is not { } section) return;
        OpenEditor(new CbtItemEditorViewModel(Dialog, section), added: false);
    }

    private void OpenEditor(CbtItemEditorViewModel editor, bool added)
    {
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                if (editor.Result is not { } saved) return;
                Reload();
                NotifyUser("CBT", $"{CbtItemViewModel.KindLabelOf(saved.Kind)} {(added ? "added" : "saved")}");
            })
            .Show();
    }

    [RelayCommand]
    private void MoveUp(Control? anchor) => MoveBy(anchor, -1);

    [RelayCommand]
    private void MoveDown(Control? anchor) => MoveBy(anchor, +1);

    private void MoveBy(Control? anchor, int offset)
    {
        if (!CanEdit || ItemOf(anchor) is not { } item) return;
        if (Try("CBT", () => CbtLibrary.Move(item.Id, offset), failure: "Could not move the item.")) Reload();
    }

    /// <summary>A block dragged to a new place on the page (0 first). The view works the place out from where it is dropped.</summary>
    public void MoveToPlace(CbtItemViewModel item, int place)
    {
        if (!CanEdit) return;
        var moved = false;
        if (Try("CBT", () => moved = CbtLibrary.MoveToPlace(item.Id, place), failure: "Could not move the item.") && moved) Reload();
    }

    [RelayCommand]
    private void Delete(Control? anchor)
    {
        if (!CanEdit || ItemOf(anchor) is not { } item) return;
        ConfirmDelete(item.Node, item.Attachments.Count);
    }

    /// <summary>Deletes the section the page shows, then shows the page above it.</summary>
    [RelayCommand]
    private void DeleteSection()
    {
        if (!CanEdit || SectionId is not { } id || _all.FirstOrDefault(n => n.Id == id) is not { } section) return;
        ConfirmDelete(section, 0);
    }

    private void ConfirmDelete(CbtNode node, int attachments)
    {
        var (sections, items) = node.IsSection ? Count(node.Id) : (0, 0);
        var message = node.IsSection && sections + items > 0
            ? $"Delete the section \"{node.Title}\" and everything in it ({CbtItemViewModel.CountText(sections, items)})? This cannot be undone."
            : attachments > 0
                ? $"Delete \"{node.Title}\" and its {attachments.Plural("attached file")}? This cannot be undone."
                : $"Delete \"{node.Title}\"? This cannot be undone.";
        var dialog = Dialog;
        dialog.CreateDialog($"Delete {CbtItemViewModel.KindLabelOf(node.Kind)}", message)
            .WithPrimaryButton("Delete", () =>
                {
                    dialog.Close(true);
                    if (!Try("CBT", () => CbtLibrary.Delete(node.Id), $"{CbtItemViewModel.KindLabelOf(node.Kind)} deleted",
                            "Could not delete the item.")) return;
                    if (node.Id == SectionId) SectionId = node.ParentId;
                    Reload();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => dialog.Close(false))
            .Dismissible()
            .Show();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        AppSyncNotifier.Changed -= _syncHandler;
    }

    /// <summary>Forgets where the page was and which panels were open (tests).</summary>
    internal static void ResetLastLocation()
    {
        _last = (null, null);
        _panels = (true, false, false);
    }
}

/// <summary>A card of the CBT start page: one library, with its counts.</summary>
public sealed record CbtLibraryCard(string Library, string Lead, string Counts)
{
    public LucideIconKind IconKind => Library == CbtLibraries.Medical ? LucideIconKind.Stethoscope : LucideIconKind.Atom;
}

/// <summary>One shelf of the Shelves view: the page's own content, or one section's items as tiles.</summary>
/// <param name="SectionId">The section the shelf shows (its heading opens it), or null for the page's own content.</param>
public sealed record CbtShelf(string Title, int? SectionId, IReadOnlyList<CbtItemViewModel> Tiles)
{
    public bool OpensSection => SectionId is not null;
    public bool IsEmpty => Tiles.Count == 0;
}

/// <summary>One search result: an item, where it is, and the page that shows it.</summary>
public sealed record CbtSearchResult(string Title, string Where, string KindLabel, LucideIconKind IconKind, string Library, int? SectionId);

/// <summary>One recently viewed page: a library's top page or a section.</summary>
public sealed record CbtRecentPage(string Title, string Where, string Library, int? SectionId, LucideIconKind IconKind);
