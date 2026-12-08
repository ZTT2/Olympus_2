using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Criteria;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels;

// The testing dialog's phantom reading fill (Data menu › Fill readings from phantom analysis…; the viewer's QA tab › Fill test readings…).
public partial class TestSessionEditorViewModel
{
    public const string NoPhantomSeriesMessage =
        "Link the phantom image series to this test first (Images tab), then fill its readings from the phantom analysis.";

    /// <summary>Shows the fill preview; set by the view (the testing dialog's inner dialog). True when the user applied it.</summary>
    public Func<PhantomFillPreviewViewModel, Task<bool>>? ShowPhantomFillPreview { get; set; }

    /// <summary>Gets the kept (or a fresh) phantom analysis of a linked series; tests replace it.</summary>
    public Func<ImageSeries, Task<StoredPhantomAnalysis?>> PhantomAnalysisOf { get; set; } = s => PhantomAnalysisRunner.StoredOrRunAsync(s);

    /// <summary>The linked test series a phantom analysis can read (an analyzer exists for the modality).</summary>
    private IEnumerable<ImageSeries> PhantomSeries => LinkedSeries.Where(s => s.Kind == SeriesKinds.Test && PhantomAnalysisRunner.AnalyzerFor(s.Modality) is not null);

    public bool CanFillFromPhantomAnalysis => CanEdit && HasInputPages;

    /// <summary>Fills readings from the phantom analyses of every linked phantom series (Data menu).</summary>
    [RelayCommand]
    private Task FillFromPhantomAnalysis() => FillFromPhantomAnalysisAsync(PhantomSeries.ToList());

    /// <summary>
    /// Fills readings from the phantom analyses of <paramref name="series"/> (glossary: Phantom reading fill): each analysis is read from
    /// beside its series (or run), the cells it would fill are shown in the preview, and only the ticked ones are entered, as one undo
    /// step per table. Nothing is saved until the dialog saves.
    /// </summary>
    public async Task FillFromPhantomAnalysisAsync(IReadOnlyList<ImageSeries> series)
    {
        if (!CanFillFromPhantomAnalysis) return;
        if (series.Count == 0)
        {
            InfoMessage = NoPhantomSeriesMessage;
            return;
        }
        var sources = new List<PhantomFillSource>();
        var notes = new List<string>();
        InfoMessage = series.Count == 1 ? "Analysing the phantom series…" : $"Analysing {series.Count} phantom series…";
        foreach (var s in series)
        {
            string name = SeriesName(s);
            var failure = await AttemptAsync(async () =>
            {
                if (await PhantomAnalysisOf(s) is not { } stored) notes.Add($"{name}: the phantom was not found, or its images are not on this computer.");
                else sources.Add(Source(s, name, stored));
            }, "the details are in the log.");
            if (failure is not null) notes.Add($"{name}: the analysis did not finish ({failure})");
        }
        InfoMessage = string.Empty;
        if (sources.Count == 0)
        {
            InfoMessage = string.Join(" ", notes);
            return;
        }
        var preview = new PhantomFillPreviewViewModel(sources, PlanPhantomFill, notes);
        if (ShowPhantomFillPreview is null || !await ShowPhantomFillPreview(preview) || preview.Result is not { } fills || !CanEdit) return;
        int written = ApplyPhantomFill(fills);
        InfoMessage = $"Entered {written.Plural("value")} from the phantom analysis" +
                      (preview.LeftUnticked > 0 ? $"; {preview.LeftUnticked} left as they were." : ".");
    }

    /// <summary>What <paramref name="sources"/> would fill on this session's pages as they stand now.</summary>
    public PhantomFillPlan PlanPhantomFill(IReadOnlyList<PhantomFillSource> sources) =>
        PhantomReadingMap.Plan(sources, InputPages.Select(p => p.Definition).ToList(), StoredPageText, CultureInfo.CurrentCulture);

    /// <summary>Enters <paramref name="fills"/> into the session's page tables; returns how many cells were written.</summary>
    public int ApplyPhantomFill(IReadOnlyList<PhantomCellFill> fills)
    {
        int written = 0;
        foreach (var group in fills.GroupBy(f => (f.PageId, f.TableId)))
            if (TableOf(group.Key.PageId, group.Key.TableId) is { } table)
                written += table.Write(group.Select(f => new CellWrite(f.Row, f.ColumnId, f.New)).ToList()).Written;
        return written;
    }

    private PageTableViewModel? TableOf(string pageId, string tableId) =>
        InputPages.FirstOrDefault(p => p.Definition.Id == pageId)?.Tables.FirstOrDefault(t => t.Definition.Id == tableId);

    private string? StoredPageText(string pageId, string tableId, string columnId, int row) => TableOf(pageId, tableId)?.Stored(row, columnId);

    private static string SeriesName(ImageSeries s) =>
        s.ScanSetting is { Length: > 0 } setting ? setting : s.SeriesDescription is { Length: > 0 } d ? d : $"Series {s.Id}";

    /// <summary>A kept analysis as a fill source: the family it was judged as, else the one its scan setting and description suggest.</summary>
    internal static PhantomFillSource Source(ImageSeries s, string name, StoredPhantomAnalysis stored)
    {
        var family = Enum.TryParse<ProtocolFamily>(stored.Family, out var f) ? f
            : stored.AnalyzerId == AcrCt464Analyzer.AnalyzerId ? AcrCt464Analyzer.GuessFamily($"{s.ScanSetting} {s.SeriesDescription}")
            : ProtocolFamily.MrBelowThreeTesla;
        return new PhantomFillSource(name, stored.AnalyzerId, family, stored.Measured, stored.Confirmed,
            stored.Readings ?? new Dictionary<string, double>(), s.SeriesDescription ?? s.ScanSetting);
    }
}
