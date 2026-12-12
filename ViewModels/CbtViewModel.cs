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
/// top shows where the page is. The header has ⋯ (Edit section, Delete section, Reload) and Add (Ctrl+N, a menu of the kinds); the
/// filter bar under it searches (with a This section chip and a Kind chip) and holds the View switch, which shows the page as a list (Page) or as section cards over a list of content rows with a side panel
/// that previews the chosen item and maps its addenda (Cards, D288). A content block can have addenda (any kind but a section),
/// shown under it as rows that open in place. The Browse rail at the left holds both libraries' sections as a tree; Recently viewed
/// is a row of chips on the start page. Click selects a row in both views; Enter or a double click opens it (CBT-07). Videos and sound recordings play inside Olympus. A text is Markdown or Typst. Administrators and physicists add, edit, order (drag or arrows) and delete; trainees read.
/// </summary>
public sealed partial class CbtViewModel : PageViewModel, IDisposable
{
    public const string Lead = "Shared training library: written and video content in Medical and Physics.";

    /// <summary>The most search results shown.</summary>
    public const int MaxSearchResults = 50;

    /// <summary>Where the page was last, so the next visit opens there (the page is new on every visit).</summary>
    private static (string? Library, int? SectionId) _last;

    /// <summary>The Browse rail is open (else a thin strip), kept for the session.</summary>
    private static bool _railOpen = true;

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
        _isRailOpen = _railOpen;
        _isCards = CbtViewStore.LoadCards();
        _showDescriptions = CbtViewStore.LoadDescriptions();
        _isPanelOpen = CbtViewStore.LoadPanel();
        _recent = CbtViewStore.LoadRecent();
        _syncHandler = (tables, _) =>
        {
            if (tables.Contains("CbtNodes", StringComparer.OrdinalIgnoreCase) || tables.Contains("CbtProgress", StringComparer.OrdinalIgnoreCase)) Dispatcher.UIThread.Post(ReloadAfterSync);
        };
        AppSyncNotifier.Changed += _syncHandler;
        SetUpFilters();
        StartVisit();
        Sheet.PropertyChanged += (_, _) => NotifyLandsHere();
        Reload();
    }

    /// <summary>Administrators and physicists change the library; trainees read it.</summary>
    public bool CanEdit { get; }

    /// <summary>The library shown, or null on the CBT start page (the two library cards).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowAddMenuCommand))]
    [NotifyPropertyChangedFor(nameof(IsHome), nameof(IsInLibrary), nameof(ShowPage), nameof(ShowCards), nameof(ShowAddBar), nameof(ShowHome))]
    private string? _library;

    /// <summary>The section shown, or null at the top of <see cref="Library"/>.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEditSection))] private int? _sectionId;

    /// <summary>The header's ⋯ offers Edit Section and Delete Section (a section page, an account that can edit).</summary>
    public bool CanEditSection => CanEdit && SectionId is not null;

    public bool IsHome => Library is null;
    public bool IsInLibrary => Library is not null;

    [ObservableProperty] private string _title = "CBT";
    [ObservableProperty] private string _pageLead = Lead;

    public BulkObservableCollection<CbtCrumb> Crumbs { get; } = new();
    public BulkObservableCollection<CbtItemViewModel> Items { get; } = new();

    /// <summary>The Browse panel: both libraries and every section, opened along the path to the page shown.</summary>
    public BulkObservableCollection<CbtOutlineItem> Outline { get; } = new();

    /// <summary>The Cards view's section cards: the sections on the page, in order.</summary>
    public BulkObservableCollection<CbtItemViewModel> SectionCards { get; } = new();

    /// <summary>The Cards view's content rows: the content blocks on the page, in order.</summary>
    public BulkObservableCollection<CbtItemViewModel> ContentRows { get; } = new();

    public bool HasSectionCards => SectionCards.Count > 0;
    public bool HasContentRows => ContentRows.Count > 0;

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

    /// <summary>Cards (option 1C of the second CBT mockups) instead of the page list; remembered for the account.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPageView), nameof(ShowPage), nameof(ShowCards), nameof(ShowAddBar))]
    private bool _isCards;

    public bool IsPageView
    {
        get => !IsCards;
        set => IsCards = !value;
    }


    public bool ShowPage => IsInLibrary && !IsCards && !IsSearching;
    public bool ShowCards => IsInLibrary && IsCards && !IsSearching;

    /// <summary>The Cards view shows one description line under each content row; remembered for the account.</summary>
    [ObservableProperty] private bool _showDescriptions;

    partial void OnShowDescriptionsChanged(bool value) => CbtViewStore.SaveDescriptions(value);

    // ------------------------------------------------------------------ the Cards view's side panel (option 3A)

    /// <summary>The side panel is open (else a thin strip that opens it); remembered for the account.</summary>
    [ObservableProperty] private bool _isPanelOpen;

    partial void OnIsPanelOpenChanged(bool value) => CbtViewStore.SavePanel(value);

    [RelayCommand]
    private void TogglePanel() => IsPanelOpen = !IsPanelOpen;

    /// <summary>The content row the side panel shows (its preview, details and map of addenda).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Inspected), nameof(HasInspected), nameof(IsInspectingAddendum))]
    private CbtItemViewModel? _inspectedRow;

    /// <summary>The addendum of <see cref="InspectedRow"/> the panel shows instead, chosen on its map; null for the row itself.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Inspected), nameof(IsInspectingAddendum))]
    private CbtItemViewModel? _inspectedAddendum;

    /// <summary>What the side panel previews: the chosen addendum, or the chosen row.</summary>
    public CbtItemViewModel? Inspected => InspectedAddendum ?? InspectedRow;

    public bool HasInspected => InspectedRow is not null;
    public bool IsInspectingAddendum => InspectedAddendum is not null;

    partial void OnInspectedRowChanged(CbtItemViewModel? oldValue, CbtItemViewModel? newValue)
    {
        if (newValue is not null) Selected = newValue;
        InspectedAddendum = null;
        if (IsCards) newValue?.LoadWhenSeen();   // the side panel shows it
    }

    /// <summary>A line of the panel's map of addenda: the panel shows that addendum.</summary>
    [RelayCommand]
    private void InspectAddendum(CbtItemViewModel? addendum)
    {
        if (addendum is null || InspectedRow is null || !InspectedRow.Addenda.Contains(addendum)) return;
        InspectedAddendum = addendum;
    }

    /// <summary>Back from an addendum to the row it belongs to.</summary>
    [RelayCommand]
    private void InspectRow() => InspectedAddendum = null;

    /// <summary>A content row is clicked: it is selected (and the side panel shows it); Enter or a double click opens it (CBT-07).</summary>
    [RelayCommand]
    private void ChooseRow(Control? anchor)
    {
        if (ItemOf(anchor) is { } item) Selected = item;
    }

    /// <summary>The side panel's Open button: opens what the panel shows.</summary>
    [RelayCommand]
    private async Task OpenInspected(Control? anchor)
    {
        if (Inspected is { } item) await OpenItemOf(item, anchor);
    }

    /// <summary>The Add bar under the page's blocks (Page view, an account that can add, a page with blocks).</summary>
    public bool ShowAddBar => ShowPage && CanEdit && !IsEmpty;

    /// <summary>The Browse rail: open shows the tree, closed a thin strip (CBT-03).</summary>
    [ObservableProperty] private bool _isRailOpen;

    partial void OnIsRailOpenChanged(bool value) => _railOpen = value;

    [RelayCommand]
    private void ToggleRail() => IsRailOpen = !IsRailOpen;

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
        _ = Loading.Run("the CBT library", () =>
        {
            var all = CbtLibrary.GetAll();
            var extras = CbtExtras.Read(all);
            return (All: all, Index: BuildIndex(all, extras), Done: CbtProgress.DoneByCurrentUserIfAny(), Extras: extras);
        }, read =>
        {
            _all = read.All;
            _index = read.Index;
            _done = read.Done;
            _extras = read.Extras;
            RefreshTagChip();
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

        var inspected = InspectedRow?.Id;
        var selected = _selectAfterShow ?? Selected?.Id;
        _selectAfterShow = null;
        var inspectedAddendum = InspectedAddendum?.Id;
        Items.ReplaceAll(Library is null ? [] : ItemsUnder(Library, SectionId));
        SectionCards.ReplaceAll(Items.Where(i => i.IsSection));
        ContentRows.ReplaceAll(Items.Where(i => i.IsContent));
        OnPropertyChanged(nameof(HasSectionCards));
        OnPropertyChanged(nameof(HasContentRows));
        // The side panel keeps the item it showed when it is still on the page (after a save or a sync), else shows the first one.
        InspectedRow = ContentRows.FirstOrDefault(i => i.Id == inspected) ?? ContentRows.FirstOrDefault();
        InspectedAddendum = InspectedRow?.Addenda.FirstOrDefault(a => a.Id == inspectedAddendum);
        Selected = Items.Concat(Items.SelectMany(i => i.Addenda)).FirstOrDefault(i => i.Id == selected) ?? InspectedRow ?? Items.FirstOrDefault();
        // Section badges load at once (small); pictures and Typst pages load when their block comes near view (CBT-05).
        foreach (var item in Items.Where(i => i.IsSection && i.HasFile)) _ = item.LoadPictureAsync();
        IsEmpty = Library is not null && Items.Count == 0;
        OnPropertyChanged(nameof(EmptyTitle));
        BuildOutline(path);
        RememberRecent();
        ApplyProgress();
        ApplyExtras();
    }

    /// <summary>The blocks of a page, in order, each text block with its attachments and each content block with its addenda.</summary>
    private List<CbtItemViewModel> ItemsUnder(string library, int? sectionId)
    {
        var children = _all.Where(n => n.Library == library && n.ParentId == sectionId && !n.IsAttachment).ToList();
        var attachments = _all.Where(n => n.IsAttachment).ToLookup(n => n.ParentId);
        var addenda = _all.Where(n => CbtKinds.IsBlock(n.Kind) && n.ParentId is not null).ToLookup(n => n.ParentId);
        return children.Select((n, i) =>
        {
            var (s, c) = n.IsSection ? Count(n.Id) : (0, 0);
            List<CbtNode> own = n.IsSection ? [] : addenda[n.Id].ToList();
            var addendumItems = own.Select((a, j) => new CbtItemViewModel(a, 0, 0, j == 0, j == own.Count - 1,
                HoldsFiles(a) ? attachments[a.Id] : null, isAddendum: true));
            return new CbtItemViewModel(n, s, c, i == 0, i == children.Count - 1, HoldsFiles(n) ? attachments[n.Id] : null,
                addendumItems);
        }).ToList();
    }

    /// <summary>A text holds attached files; a video or sound holds its caption file (CBT.05).</summary>
    internal static bool HoldsFiles(CbtNode n) => n.Kind == CbtKinds.Text || CbtKinds.Plays(n.Kind);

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
        // The rail's counts: the content items on a section's page and on every page under it.
        var content = _all.Where(n => !n.IsSection && !n.IsAttachment && n.ParentId is not null).GroupBy(n => n.ParentId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());
        int ContentOf(int id) => content.GetValueOrDefault(id);
        CbtOutlineItem? current = null;

        CbtOutlineItem Make(CbtNode n, int depth, HashSet<int> seen)
        {
            var item = new CbtOutlineItem(n.Title, n.Library, n.Id, depth) { IsExpanded = open.Contains(n.Id), ItemCount = ContentOf(n.Id) };
            if (n.Id == SectionId) current = item;
            if (depth < CbtLibrary.MaxDepth)
                foreach (var child in sections[(n.Library, n.Id)])
                    if (seen.Add(child.Id)) item.Children.Add(Make(child, depth + 1, seen));
            item.ItemCount += item.Children.Sum(c => c.ItemCount);
            return item;
        }

        var roots = CbtLibraries.All.Select(l =>
        {
            var root = new CbtOutlineItem(l, l, null, 0) { IsExpanded = true };
            if (Library == l && SectionId is null) current = root;
            var seen = new HashSet<int>();
            foreach (var top in sections[(l, (int?)null)])
                if (seen.Add(top.Id)) root.Children.Add(Make(top, 1, seen));
            root.ItemCount = root.Children.Sum(c => c.ItemCount) + _all.Count(n => n.Library == l && n.ParentId is null && !n.IsSection);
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
                return new CbtRecentPage(byId[id].Title, where, p.Library, id, CbtItemViewModel.IconOf(byId[id]));
            }));
        OnPropertyChanged(nameof(HasRecent));
        OnPropertyChanged(nameof(ShowRecent));
    }

    private static LucideIconKind LucideIconKindFor(string library) =>
        library == CbtLibraries.Medical ? LucideIconKind.Stethoscope : LucideIconKind.Atom;

    public bool HasRecent => Recent.Count > 0;

    /// <summary>Recently viewed: a row of chips on the start page.</summary>
    public bool ShowRecent => ShowHome && HasRecent;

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

    /// <summary>
    /// Opens an item (a content row's double click, a closed side panel's click): a section opens; a video or sound plays; a picture,
    /// file or link opens; a text shows on its page in the Page view.
    /// </summary>
    [RelayCommand]
    private async Task OpenItem(Control? anchor)
    {
        if (ItemOf(anchor) is { } item) await OpenItemOf(item, anchor);
    }

    private async Task OpenItemOf(CbtItemViewModel item, Control? anchor)
    {
        switch (item.Kind)
        {
            case CbtKinds.Section:
                Navigate(item.Node.Library, item.Id);
                break;
            case CbtKinds.Video:
            case CbtKinds.Audio:
                await PlayItem(item, anchor);
                break;
            case CbtKinds.Picture:
            case CbtKinds.File:
                if (ExistingFile(item.Node, item.FileMissing) is { } file) await OpenStoredFile(item.Title, file, anchor);
                break;
            case CbtKinds.Link:
                await OpenUrlOf(item, anchor);
                break;
            case CbtKinds.Exercise:
                StartExerciseOf(item);
                break;
            default:
                // A text reads on its page; an addendum's page is its block's.
                var page = item.IsAddendum && _all.FirstOrDefault(n => n.Id == item.Node.ParentId) is { } block ? block.ParentId : item.Node.ParentId;
                IsCards = false;
                Navigate(item.Node.Library, page);
                break;
        }
    }

    // ------------------------------------------------------------------ content

    /// <summary>A video or a sound recording: plays its file inside Olympus, or opens a video's web address in the browser.</summary>
    [RelayCommand]
    private async Task Play(Control? anchor)
    {
        if (ItemOf(anchor) is { } item) await PlayItem(item, anchor);
    }

    private async Task PlayItem(CbtItemViewModel item, Control? anchor, int startAtSeconds = 0)
    {
        if (!item.IsVideo && !item.IsAudio) return;
        if (!item.HasFile)
        {
            await OpenUrlOf(item, anchor);
            return;
        }
        if (ExistingFile(item.Node, item.FileMissing) is { } file)
            await PlayFile(item.Title, file, anchor, item.IsAudio, () => MarkWatched(item), item, startAtSeconds);
    }

    /// <summary>
    /// Plays a video or sound file in the player (with the item's captions and chapters, from <paramref name="startAtSeconds"/>); when
    /// the player cannot start on this computer, in the computer's own player.
    /// </summary>
    private async Task PlayFile(string title, string file, Control? anchor, bool isAudio = false, Action? watched = null,
        CbtItemViewModel? item = null, int startAtSeconds = 0)
    {
        if (VideoEngine.TryGet() is { } engine)
        {
            var captions = item?.CaptionFile?.Node.ResolvedFile is { } captionFile ? CbtCaptions.Read(captionFile) : [];
            Dialog.CreateDialog(new VideoPlayerViewModel(Dialog, engine, title, file, isAudio)
            {
                Watched = watched,
                Captions = captions,
                Chapters = item?.Chapters ?? [],
                StartAtSeconds = startAtSeconds
            }).Dismissible().Show();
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

    // A content block's Add Addendum menu: one command per kind (a menu line passes only the block).
    [RelayCommand] private void AddTextAddendum(CbtItemViewModel? item) => AddAddendum(item, CbtKinds.Text);
    [RelayCommand] private void AddVideoAddendum(CbtItemViewModel? item) => AddAddendum(item, CbtKinds.Video);
    [RelayCommand] private void AddAudioAddendum(CbtItemViewModel? item) => AddAddendum(item, CbtKinds.Audio);
    [RelayCommand] private void AddPictureAddendum(CbtItemViewModel? item) => AddAddendum(item, CbtKinds.Picture);
    [RelayCommand] private void AddFileAddendum(CbtItemViewModel? item) => AddAddendum(item, CbtKinds.File);
    [RelayCommand] private void AddLinkAddendum(CbtItemViewModel? item) => AddAddendum(item, CbtKinds.Link);

    /// <summary>Adds an addendum of a kind under a content block on the page (glossary: CBT addendum).</summary>
    public void AddAddendum(CbtItemViewModel? item, string kind)
    {
        if (!CanEdit || item is not { CanHaveAddenda: true } || !CbtKinds.IsBlock(kind)) return;
        OpenEditor(new CbtItemEditorViewModel(Dialog, item.Node.Library, item.Id, kind) { IsAddendum = true }, added: true);
    }

    [RelayCommand]
    private void Edit(Control? anchor) => EditItem(ItemOf(anchor));

    private void EditItem(CbtItemViewModel? item)
    {
        if (!CanEdit || item is null) return;
        Selected = item;   // the edited row keeps its primary edge beside the sheet
        OpenEditor(new CbtItemEditorViewModel(Dialog, item.Node, item.Attachments.Select(a => a.Node)), added: false);
    }

    /// <summary>Edits the section the page shows (its title and description).</summary>
    [RelayCommand]
    private void EditSection()
    {
        if (!CanEdit || SectionId is not { } id || _all.FirstOrDefault(n => n.Id == id) is not { } section) return;
        OpenEditor(new CbtItemEditorViewModel(Dialog, section), added: false);
    }

    /// <summary>The Add and Edit side sheet (CBT-06): the page stays in view, the edited row selected.</summary>
    public SideSheetState<CbtItemEditorViewModel> Sheet { get; } = new();

    /// <summary>The row to select when the page shows next: the one just saved.</summary>
    private int? _selectAfterShow;

    private void OpenEditor(CbtItemEditorViewModel editor, bool added)
    {
        if (Sheet.Editor is { IsDirty: true }) return;   // a changed editor is never thrown away by another Add or Edit
        if (Sheet.IsOpen) Sheet.Close(saved: false);
        editor.Closer = saved => Sheet.Close(saved);
        editor.TrackChanges();
        Sheet.Open(editor, (e, saved) =>
        {
            if (!saved || e.Result is not { } result) return;
            _selectAfterShow = result.Id;
            Reload();
            NotifyUser("CBT", e.IsAddendum && added ? "Addendum added" : $"{CbtItemViewModel.KindLabelOf(result.Kind)} {(added ? "added" : "saved")}");
        });
    }

    [RelayCommand]
    private void MoveUp(Control? anchor) => MoveBy(anchor, -1);

    [RelayCommand]
    private void MoveDown(Control? anchor) => MoveBy(anchor, +1);

    private void MoveBy(Control? anchor, int offset) => MoveItem(ItemOf(anchor), offset);

    private void MoveItem(CbtItemViewModel? item, int offset)
    {
        if (!CanEdit || item is null || (offset < 0 ? !item.CanMoveUp : !item.CanMoveDown)) return;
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
    private void Delete(Control? anchor) => DeleteItem(ItemOf(anchor));

    [RelayCommand]
    private void DeleteItem(CbtItemViewModel? item)
    {
        if (!CanEdit || item is null) return;
        ConfirmDelete(item.Node, item.Attachments.Count, item.Addenda.Count);
    }

    /// <summary>Deletes the section the page shows, then shows the page above it.</summary>
    [RelayCommand]
    private void DeleteSection()
    {
        if (!CanEdit || SectionId is not { } id || _all.FirstOrDefault(n => n.Id == id) is not { } section) return;
        ConfirmDelete(section, 0, 0);
    }

    private void ConfirmDelete(CbtNode node, int attachments, int addenda)
    {
        var (sections, items) = node.IsSection ? Count(node.Id) : (0, 0);
        var message = node.IsSection && sections + items > 0
            ? $"Delete the section \"{node.Title}\" and everything in it ({CbtItemViewModel.CountText(sections, items)})? This cannot be undone."
            : attachments + addenda > 0
                ? $"Delete \"{node.Title}\" and its {string.Join(" and ", new[] { attachments > 0 ? attachments.Plural("attached file") : null, addenda > 0 ? addenda.Plural("addendum", "addenda") : null }.Where(s => s is not null))}? This cannot be undone."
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
        _railOpen = true;
    }
}
