using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;

namespace Olympus_2.ViewModels;

/// <summary>One line of the tag list: a group heading or a tag.</summary>
public abstract record HeaderItem;

/// <summary>A group heading in the tag list.</summary>
/// <param name="Title">The group name, for example "Acquisition".</param>
/// <param name="Count">The number of tags listed under the group (top-level tags, or matches while a filter is set).</param>
/// <param name="IsExpanded">True when the group's tags are listed.</param>
public sealed record HeaderGroupItem(string Title, int Count, bool IsExpanded) : HeaderItem;

/// <summary>One tag line in the tag list.</summary>
/// <param name="Row">The tag, its name, VR and value.</param>
/// <param name="IsExpanded">For a sequence, true when its items are listed; false otherwise.</param>
public sealed record HeaderTagItem(DicomTagRow Row, bool IsExpanded) : HeaderItem;

// The side panel's Header tab: the header summary of the slice shown, and the tag list on demand.
public sealed partial class DicomViewerViewModel
{
    private List<DicomTagRow> _allHeaderRows = new();

    // The path the tags held in _allHeaderRows were read for.
    private string? _headerPath;

    private readonly HashSet<string> _collapsedHeaderGroups = new() { "Private" };
    // The sequences opened in the tag list, by tag path (the tag texts from the top-level sequence down), so they stay
    // open when another slice's tags are read.
    private readonly HashSet<string> _expandedHeaderSequences = new();

    // The tag path of every row of _allHeaderRows.
    private Dictionary<DicomTagRow, string> _headerPaths = new(ReferenceEqualityComparer.Instance);

    private IReadOnlyList<HeaderSummarySection> _headerSummary = Array.Empty<HeaderSummarySection>();

    /// <summary>Every tag row that matches the filter (all rows when there is no filter).</summary>
    public ObservableCollection<DicomTagRow> HeaderRows { get; } = new();

    /// <summary>The lines of the tag list: group headings and the tags under them, as shown.</summary>
    public ObservableCollection<HeaderItem> HeaderItems { get; } = new();

    public bool HasNoHeaderRows => HeaderRows.Count == 0;

    [ObservableProperty] private string _headerFilter = string.Empty;

    /// <summary>True when the tag list (rather than the header summary) is asked for.</summary>
    [ObservableProperty] private bool _showAllTags;

    /// <summary>The header summary of the slice shown: sections of the values usually needed. Empty with no image.</summary>
    public IReadOnlyList<HeaderSummarySection> HeaderSummary
    {
        get => _headerSummary;
        private set
        {
            if (!SetProperty(ref _headerSummary, value)) return;
            OnPropertyChanged(nameof(HasHeaderSummary));
            OnPropertyChanged(nameof(HeaderSummaryText));
        }
    }

    /// <summary>True when the header summary has sections to show.</summary>
    public bool HasHeaderSummary => HeaderSummary.Count > 0;

    /// <summary>The header summary as plain text, for copying.</summary>
    public string HeaderSummaryText => DicomHeaderSummary.ToText(HeaderSummary);

    /// <summary>True when the tag list is shown instead of the header summary: all tags asked for, or a filter typed.</summary>
    public bool IsTagListShown => ShowAllTags || HeaderFilter.Trim().Length > 0;

    /// <summary>True when the tag list is on screen: the Header tab is selected and the tag list is shown.</summary>
    public bool IsTagListOnScreen => SelectedSideTab == SidePanelTab.Header && IsTagListShown;

    /// <summary>"214 tags", or "12 of 214 tags" while a filter is set.</summary>
    public string HeaderCountText
    {
        get
        {
            var total = _allHeaderRows.Count;
            return HeaderFilter.Trim().Length == 0 ? $"{total} tags" : $"{HeaderRows.Count} of {total} tags";
        }
    }

    /// <summary>Reads a file's header rows (replaceable, e.g. to count reads).</summary>
    public Func<string, IReadOnlyList<DicomTagRow>> HeaderReader { get; set; } = DicomFileReader.ReadTags;

    /// <summary>The tag read for the active pane's current slice.</summary>
    public Task HeaderTask { get; private set; } = Task.CompletedTask;

    /// <summary>Reports in the status line whether the header summary was copied.</summary>
    public void NotifySummaryCopied(bool copied) => StatusText = copied ? "Summary copied." : "Could not copy the summary.";

    [RelayCommand]
    private void ToggleAllTags() => ShowAllTags = !ShowAllTags;

    [RelayCommand]
    private void ToggleHeaderGroup(HeaderGroupItem? item)
    {
        // While a filter is set the groups are always open, so a click has nothing to toggle.
        if (item is null || HeaderFilter.Trim().Length > 0) return;
        if (!_collapsedHeaderGroups.Remove(item.Title)) _collapsedHeaderGroups.Add(item.Title);
        RebuildHeaderItems();
    }

    [RelayCommand]
    private void ToggleHeaderSequence(HeaderTagItem? item)
    {
        if (item is null || HeaderFilter.Trim().Length > 0) return;
        var path = PathOf(item.Row);
        if (!_expandedHeaderSequences.Remove(path)) _expandedHeaderSequences.Add(path);
        RebuildHeaderItems();
    }

    // ------------------------------------------------------------------ header

    private System.Threading.CancellationTokenSource? _headerDelay;

    /// <summary>
    /// Rebuilds the header summary (Header tab only) and reads the tags of the slice shown (tag list on screen only).
    /// Tag reads wait until scrolling pauses (150 ms), so fast scrolling reads one file, not hundreds.
    /// </summary>
    private void RefreshHeader()
    {
        var pane = ActivePane;
        DicomHeader? header = null;
        var index = 0;
        if (pane.Series is { } s && pane.SliceCount > 0)
        {
            // An MPR pane counts planes, not stored slices: its header is the series' slice nearest in number.
            index = Math.Clamp(pane.SliceIndex, 0, Math.Min(pane.SliceCount, s.FrameCount) - 1);
            header = s.FrameAt(index).Header;
        }

        if (SelectedSideTab == SidePanelTab.Header)
        {
            HeaderSummary = header is null
                ? Array.Empty<HeaderSummarySection>()
                : DicomHeaderSummary.Build(header, index + 1, pane.SliceCount, pane.PositionText);
        }

        if (!IsTagListOnScreen) return;
        var path = header?.FilePath;
        if (path == _headerPath) return;
        _headerPath = path;
        _headerDelay?.Cancel();
        var cts = new System.Threading.CancellationTokenSource();
        _headerDelay = cts;
        HeaderTask = DelayedHeaderAsync(path, cts.Token);
    }

    private async Task DelayedHeaderAsync(string? path, System.Threading.CancellationToken ct)
    {
        try
        {
            await Task.Delay(150, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        await LoadHeaderAsync(path);
    }

    private async Task LoadHeaderAsync(string? path)
    {
        List<DicomTagRow> rows;
        if (path is null) rows = new List<DicomTagRow>();
        else
        {
            try
            {
                var reader = HeaderReader;
                rows = await Task.Run(() => reader(path).ToList());
            }
            catch (Exception e)
            {
                // Any failure shows the error row, so the rows of the previous file can never stay on screen.
                LogService.Warn("Could not read the DICOM header.", e);
                rows = new List<DicomTagRow> { new("", "Could not read the header", "", e.Message) { Group = "Header" } };
            }
        }
        if (path != _headerPath) return;
        _allHeaderRows = rows;
        _headerPaths = ComputePaths(rows);
        ApplyHeaderFilter();
    }

    partial void OnHeaderFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsTagListShown));
        OnPropertyChanged(nameof(IsTagListOnScreen));
        ApplyHeaderFilter();
        RefreshHeader();
    }

    partial void OnShowAllTagsChanged(bool value)
    {
        OnPropertyChanged(nameof(IsTagListShown));
        OnPropertyChanged(nameof(IsTagListOnScreen));
        RefreshHeader();
    }

    private static bool Matches(DicomTagRow r, string f) =>
        r.Tag.Contains(f, StringComparison.OrdinalIgnoreCase) || r.Name.Contains(f, StringComparison.OrdinalIgnoreCase)
        || r.Value.Contains(f, StringComparison.OrdinalIgnoreCase);

    private void ApplyHeaderFilter()
    {
        var f = HeaderFilter.Trim();
        HeaderRows.Clear();
        foreach (var r in _allHeaderRows)
        {
            if (f.Length == 0 || Matches(r, f)) HeaderRows.Add(r);
        }
        RebuildHeaderItems();
    }

    private void RebuildHeaderItems()
    {
        var f = HeaderFilter.Trim();
        var items = new List<HeaderItem>();
        var groups = _allHeaderRows.Select(r => r.Group).Distinct().ToList();
        if (f.Length > 0)
        {
            foreach (var g in groups)
            {
                var matches = _allHeaderRows.Where(r => r.Group == g && Matches(r, f)).ToList();
                if (matches.Count == 0) continue;
                items.Add(new HeaderGroupItem(g, matches.Count, true));
                items.AddRange(matches.Select(r => new HeaderTagItem(r, false)));
            }
        }
        else
        {
            foreach (var g in groups)
            {
                var rows = _allHeaderRows.Where(r => r.Group == g).ToList();
                var expanded = !_collapsedHeaderGroups.Contains(g);
                items.Add(new HeaderGroupItem(g, rows.Count(r => r.Depth == 0), expanded));
                if (!expanded) continue;
                var ancestors = new List<DicomTagRow>();
                foreach (var r in rows)
                {
                    while (ancestors.Count > 0 && ancestors[^1].Depth >= r.Depth) ancestors.RemoveAt(ancestors.Count - 1);
                    if (ancestors.All(a => _expandedHeaderSequences.Contains(PathOf(a))))
                        items.Add(new HeaderTagItem(r, r.IsSequence && _expandedHeaderSequences.Contains(PathOf(r))));
                    if (r.IsSequence) ancestors.Add(r);
                }
            }
        }

        HeaderItems.Clear();
        foreach (var i in items) HeaderItems.Add(i);
        OnPropertyChanged(nameof(HeaderCountText));
    }

    private string PathOf(DicomTagRow row) => _headerPaths.TryGetValue(row, out var p) ? p : row.Tag;

    /// <summary>The tag path of each row: the tag texts from the top-level sequence down to the row.</summary>
    private static Dictionary<DicomTagRow, string> ComputePaths(List<DicomTagRow> rows)
    {
        var paths = new Dictionary<DicomTagRow, string>(ReferenceEqualityComparer.Instance);
        var stack = new List<(int Depth, string Path)>();
        var seen = new Dictionary<string, int>();
        foreach (var r in rows)
        {
            while (stack.Count > 0 && stack[^1].Depth >= r.Depth) stack.RemoveAt(stack.Count - 1);
            var path = stack.Count == 0 ? r.Tag : stack[^1].Path + "/" + r.Tag;
            if (r.IsSequence)
            {
                // The same sequence tag comes once per item of its parent sequence: number them, so each expands on its own.
                var n = seen.TryGetValue(path, out var count) ? count + 1 : 1;
                seen[path] = n;
                if (n > 1) path = $"{path}#{n}";
            }
            paths[r] = path;
            if (r.IsSequence) stack.Add((r.Depth, path));
        }
        return paths;
    }

    /// <summary>Called when the side panel's selected tab changes.</summary>
    private void HeaderViewChanged()
    {
        OnPropertyChanged(nameof(IsTagListOnScreen));
        RefreshHeader();
    }
}
