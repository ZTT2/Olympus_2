using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;

namespace Olympus_2.ViewModels;

// The side panel's Header tab: the tag rows of the slice shown and their filter.
public sealed partial class DicomViewerViewModel
{
    private List<DicomTagRow> _allHeaderRows = new();
    private string? _headerPath;

    public ObservableCollection<DicomTagRow> HeaderRows { get; } = new();
    public bool HasNoHeaderRows => HeaderRows.Count == 0;

    [ObservableProperty] private string _headerFilter = string.Empty;

    /// <summary>Reads a file's header rows (replaceable, e.g. to count reads).</summary>
    public Func<string, IReadOnlyList<DicomTagRow>> HeaderReader { get; set; } = DicomFileReader.ReadTags;

    /// <summary>The header read for the active pane's current slice.</summary>
    public Task HeaderTask { get; private set; } = Task.CompletedTask;

    // ------------------------------------------------------------------ header

    private System.Threading.CancellationTokenSource? _headerDelay;

    /// <summary>Header reads wait until scrolling pauses (150 ms), so fast scrolling reads one file, not hundreds.</summary>
    private void RefreshHeader()
    {
        var pane = ActivePane;
        string? path = null;
        if (pane.Series is { } s && pane.SliceCount > 0) path = s.FrameAt(Math.Clamp(pane.SliceIndex, 0, pane.SliceCount - 1)).Header.FilePath;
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
            catch (Exception e) when (e is FellowOakDicom.DicomException or System.IO.IOException or UnauthorizedAccessException)
            {
                LogService.Warn("[Olympus] Could not read the DICOM header.", e);
                rows = new List<DicomTagRow> { new("", "Could not read the header", "", e.Message) };
            }
        }
        if (path != _headerPath) return;
        _allHeaderRows = rows;
        ApplyHeaderFilter();
    }

    partial void OnHeaderFilterChanged(string value) => ApplyHeaderFilter();

    private void ApplyHeaderFilter()
    {
        var f = HeaderFilter.Trim();
        HeaderRows.Clear();
        foreach (var r in _allHeaderRows)
        {
            if (f.Length == 0 || r.Tag.Contains(f, StringComparison.OrdinalIgnoreCase) || r.Name.Contains(f, StringComparison.OrdinalIgnoreCase)
                || r.Value.Contains(f, StringComparison.OrdinalIgnoreCase))
                HeaderRows.Add(r);
        }
    }

    /// <summary>Called when the side panel's selected tab changes.</summary>
    private void HeaderViewChanged() { }
}
