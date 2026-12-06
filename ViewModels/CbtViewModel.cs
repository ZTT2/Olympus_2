using System;
using System.Collections.Generic;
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
/// and video content, in two libraries, Medical and Physics (the CBT-library decision). A library and each section is a page of
/// ordered blocks; a section is a block too, and opens its own page, with no depth limit. The breadcrumb at the top and the outline
/// on the left show where the page is. Administrators and physicists add, edit, order and delete; trainees read.
/// </summary>
public sealed partial class CbtViewModel : PageViewModel, IDisposable
{
    public const string Lead = "Shared training library: written and video content in Medical and Physics.";

    /// <summary>Where the page was last, so the next visit opens there (the page is new on every visit).</summary>
    private static (string? Library, int? SectionId) _last;

    private List<CbtNode> _all = new();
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
        Toast = new ToastManager();
        var user = GlobalConfig.currentUser;
        // Nobody signed in is the test suite, which may write (ClientAccess.EnsureCanEdit); in the app the page is reached signed in.
        CanEdit = user is null || ClientAccess.CanEdit(user);
        (_library, _sectionId) = _last;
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
    [NotifyPropertyChangedFor(nameof(IsHome), nameof(IsInLibrary))]
    private string? _library;

    /// <summary>The section shown, or null at the top of <see cref="Library"/>.</summary>
    [ObservableProperty] private int? _sectionId;

    public bool IsHome => Library is null;
    public bool IsInLibrary => Library is not null;

    [ObservableProperty] private string _title = "CBT";
    [ObservableProperty] private string _pageLead = Lead;

    public BulkObservableCollection<CbtCrumb> Crumbs { get; } = new();
    public BulkObservableCollection<CbtItemViewModel> Items { get; } = new();
    public BulkObservableCollection<CbtOutlineItem> Outline { get; } = new();

    /// <summary>The start page's two cards.</summary>
    public BulkObservableCollection<CbtLibraryCard> Libraries { get; } = new();

    /// <summary>The outline line of the page shown (kept in step with navigation; choosing a line navigates).</summary>
    [ObservableProperty] private CbtOutlineItem? _selectedOutline;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyState), nameof(ShowEmptyReadOnly))]
    private bool _isEmpty;

    /// <summary>An empty library or section, for an account that can add.</summary>
    public bool ShowEmptyState => IsEmpty && CanEdit;

    /// <summary>An empty library or section, for a trainee.</summary>
    public bool ShowEmptyReadOnly => IsEmpty && !CanEdit;

    public string EmptyTitle => SectionId is null ? $"{Library} has no content yet" : "This section is empty";

    public string EmptyHint => CanEdit
        ? "Add a section to organise the library, or add text, a video, a picture, a file or a link."
        : "An administrator or physicist adds the content.";

    private bool _syncingOutline;

    partial void OnSelectedOutlineChanged(CbtOutlineItem? value)
    {
        if (_syncingOutline || value is null || value.Matches(Library, SectionId)) return;
        Navigate(value.Library, value.SectionId);
    }

    // ------------------------------------------------------------------ loading

    /// <summary>Reads the whole library (one query) and shows the current page.</summary>
    [RelayCommand]
    public void Reload() =>
        _ = Loading.Run("the CBT library", () => CbtLibrary.GetAll(), all =>
        {
            _all = all;
            Show();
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

    /// <summary>Builds the breadcrumb, the outline and the blocks of the current page from the last read.</summary>
    private void Show()
    {
        // A section that is gone (deleted here or on another computer) falls back to the nearest section that is still here.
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
            var top = _all.Where(n => n.Library == l).ToList();
            return new CbtLibraryCard(l, LibraryLead(l), CbtItemViewModel.CountText(top.Count(n => n.IsSection), top.Count(n => !n.IsSection)));
        }));

        if (Library is null) Items.ReplaceAll([]);
        else
        {
            var children = _all.Where(n => n.Library == Library && n.ParentId == SectionId).ToList();
            Items.ReplaceAll(children.Select((n, i) =>
            {
                var (s, c) = n.IsSection ? Count(n.Id) : (0, 0);
                return new CbtItemViewModel(n, s, c, i == 0, i == children.Count - 1);
            }));
            foreach (var picture in Items.Where(i => i.IsPicture)) _ = picture.LoadPictureAsync();
        }
        IsEmpty = Library is not null && Items.Count == 0;
        OnPropertyChanged(nameof(EmptyTitle));
        BuildOutline(path);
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

    /// <summary>How many sections and content items are anywhere under a section.</summary>
    private (int Sections, int Items) Count(int sectionId)
    {
        var under = CbtLibrary.Subtree(_all, sectionId).Where(n => n.Id != sectionId).ToList();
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

    // ------------------------------------------------------------------ navigation

    [RelayCommand]
    private void OpenLibrary(string? library) => Navigate(library, null);

    [RelayCommand]
    private void OpenCrumb(CbtCrumb? crumb)
    {
        if (crumb is null || crumb.IsCurrent) return;
        Navigate(crumb.Library, crumb.SectionId);
    }

    /// <summary>Goes one step up the breadcrumb (Alt+Up, Backspace).</summary>
    [RelayCommand]
    private void GoUp()
    {
        if (Crumbs.Count < 2) return;
        var up = Crumbs[^2];
        Navigate(up.Library, up.SectionId);
    }

    /// <summary>Opens a section card's page.</summary>
    [RelayCommand]
    private void OpenSection(CbtItemViewModel? item)
    {
        if (item is { IsSection: true }) Navigate(item.Node.Library, item.Id);
    }

    // ------------------------------------------------------------------ content

    /// <summary>A video: plays its file in this computer's player, or opens its web address.</summary>
    [RelayCommand]
    private async Task Play(Control? anchor)
    {
        if (ItemOf(anchor) is not { IsVideo: true } item) return;
        if (item.HasFile) await OpenFileOf(item, anchor);
        else await OpenUrlOf(item, anchor);
    }

    /// <summary>A file block: shows a PDF in Olympus; other files open in their program.</summary>
    [RelayCommand]
    private async Task OpenFile(Control? anchor)
    {
        if (ItemOf(anchor) is not { } item) return;
        if (item.IsPdf && item.Node.ResolvedFile is { } pdf && System.IO.File.Exists(pdf))
        {
            var viewer = new DocumentViewerViewModel(Dialog, item.Title, pdf);
            Dialog.CreateDialog(viewer).Dismissible().Show();
            _ = viewer.LoadAsync();
            return;
        }
        await OpenFileOf(item, anchor);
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

    private async Task OpenFileOf(CbtItemViewModel item, Control? anchor)
    {
        if (item.Node.ResolvedFile is not { } file || !System.IO.File.Exists(file))
        {
            NotifyUser("CBT", item.FileMissing
                ? "The file is not on this computer yet. Sync brings it down; try again after the next sync."
                : "The file could not be found.", success: false);
            return;
        }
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

    /// <summary>Adds an item of a kind at the end of the page (the Add menu and the empty state's buttons).</summary>
    [RelayCommand]
    private void Add(string? kind)
    {
        if (!CanEdit || Library is null || !CbtKinds.IsKnown(kind)) return;
        OpenEditor(new CbtItemEditorViewModel(Dialog, Library, SectionId, kind!), added: true);
    }

    [RelayCommand]
    private void Edit(Control? anchor)
    {
        if (!CanEdit || ItemOf(anchor) is not { } item) return;
        OpenEditor(new CbtItemEditorViewModel(Dialog, item.Node), added: false);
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

    [RelayCommand]
    private void Delete(Control? anchor)
    {
        if (!CanEdit || ItemOf(anchor) is not { } item) return;
        ConfirmDelete(item.Node);
    }

    /// <summary>Deletes the section the page shows, then shows the page above it.</summary>
    [RelayCommand]
    private void DeleteSection()
    {
        if (!CanEdit || SectionId is not { } id || _all.FirstOrDefault(n => n.Id == id) is not { } section) return;
        ConfirmDelete(section);
    }

    private void ConfirmDelete(CbtNode node)
    {
        var (sections, items) = node.IsSection ? Count(node.Id) : (0, 0);
        var message = node.IsSection && sections + items > 0
            ? $"Delete the section \"{node.Title}\" and everything in it ({CbtItemViewModel.CountText(sections, items)})? This cannot be undone."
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

    /// <summary>Forgets where the page was (tests).</summary>
    internal static void ResetLastLocation() => _last = (null, null);
}

/// <summary>A card of the CBT start page: one library, with its counts.</summary>
public sealed record CbtLibraryCard(string Library, string Lead, string Counts)
{
    public LucideIconKind IconKind => Library == CbtLibraries.Medical ? LucideIconKind.Stethoscope : LucideIconKind.Atom;
}