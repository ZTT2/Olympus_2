using System.Linq;
using System.Text;
using Avalonia.Headless.XUnit;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Criteria;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.PhantomAnalysis;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Imaging;

/// <summary>The QA tab's Accreditation worksheet group (DCM.20) on a painted ACR CT series.</summary>
public class PhantomAnalysisWorksheetTabTests
{
    private static async Task<DicomViewerViewModel> OpenAsync(TempFolder t)
    {
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync([t.Path]);
        vm.OpenInPane(vm.Series.Single());
        await vm.ActivePane.LoadTask;
        vm.SelectedSideTab = SidePanelTab.PhantomAnalysis;
        await vm.PhantomAnalysis.WorkTask;
        return vm;
    }

    [AvaloniaFact]
    public async Task Accept_for_worksheet_snapshots_the_series_and_the_worksheet_saves_as_PDF_and_CSV()
    {
        using var t = PhantomAnalysisTabTests.AcrSeries();
        using var vm = await OpenAsync(t);
        var tab = vm.PhantomAnalysis;
        Assert.True(tab.HasResults, tab.ErrorText ?? tab.EmptyText);
        Assert.True(tab.HasWorksheet);
        Assert.False(tab.CreateWorksheetPdfCommand.CanExecute(null));   // nothing accepted yet

        await tab.AcceptForWorksheetCommand.ExecuteAsync(null);
        var row = Assert.Single(tab.WorksheetSeries);
        Assert.Equal("Adult Head", row.Label);
        Assert.Equal(tab.Worksheet!.Modules.Count, row.Pills.Count);
        Assert.Equal(4, row.Series.Images.Count);   // one slice per module, with its ROIs
        Assert.All(row.Series.Images, i => Assert.True(i.Png.Length > 100));
        Assert.Null(row.Series.ResultOf("slice-width")!.Value);   // the wire count waits for the user
        Assert.False(row.Pills.Single(p => p.Text.StartsWith("Module 1", StringComparison.Ordinal)).IsOk);

        tab.ManualRows.Single().ConfirmCommand.Execute(null);
        await tab.AcceptForWorksheetCommand.ExecuteAsync(null);
        row = Assert.Single(tab.WorksheetSeries);   // the same label replaces the earlier one
        Assert.NotNull(row.Series.ResultOf("slice-width")!.Value);

        var written = new Dictionary<string, byte[]>();
        tab.WorksheetLetterhead = () => ReportLetterhead.None;
        tab.SaveWorksheetFile = async (_, _, suggested, _, produce) =>
        {
            written[System.IO.Path.GetExtension(suggested)] = await produce();
            return suggested;
        };
        await tab.CreateWorksheetPdfCommand.ExecuteAsync(null);
        await tab.ExportWorksheetCsvCommand.ExecuteAsync(null);
        var pages = PdfText.PageTexts(written[".pdf"]);
        Assert.Equal(1 + tab.Worksheet.Modules.Count, pages.Count);
        Assert.Contains("Adult Head", pages[0]);
        string csv = Encoding.UTF8.GetString(written[".csv"]);
        Assert.StartsWith("﻿Module,Series,", csv);
        Assert.Contains("ct-number:bone", tab.Worksheet.Modules.SelectMany(m => m.Fields).Select(f => f.Result));
        Assert.Contains(",ct-bone,", csv);

        row.RemoveCommand.Execute(null);
        Assert.Empty(tab.WorksheetSeries);
        Assert.False(tab.ExportWorksheetCsvCommand.CanExecute(null));
    }

    [Fact]
    public void MRI_series_are_labelled_T1_or_T2_and_CT_series_by_protocol_family()
    {
        var none = new Dictionary<string, double>();
        Assert.Equal("Adult Head", PhantomAnalysisViewModel.WorksheetLabel("CT", "Adult Head", "ACR Head", none));
        Assert.Equal("ACR T2", PhantomAnalysisViewModel.WorksheetLabel("MR", "", "ACR AX T2", none));
        Assert.Equal("ACR T1", PhantomAnalysisViewModel.WorksheetLabel("MR", "", "ACR_T1_SE", none));
        Assert.Equal("ACR T2", PhantomAnalysisViewModel.WorksheetLabel("MR", "", "Site axial", new Dictionary<string, double> { [PhantomReadings.EchoTimeMs] = 80 }));
        Assert.Equal("Site axial", PhantomAnalysisViewModel.WorksheetLabel("MR", "", "Site axial", none));
    }

    [Fact]
    public void The_snapshot_keeps_the_shown_verdicts_and_the_confirmed_values()
    {
        var window = new QaWindow("W", 400, 0);
        var metrics = new List<QaMetric>
        {
            new("ct-number:bone", "CT number", "Bone", "HU", 900, null, 900, string.Empty, null, null, window),
            new("ct-number:air", "CT number", "Air", "HU", -950, null, -950, string.Empty, null, null, window),
            new("noise", "Noise", "Noise", "HU", 4, null, 4, string.Empty, null, null, window),
            new("cnr", "Low contrast", "CNR", "", null, null, null, string.Empty, "Needs module 2", null, window),
            new("slice-width", "Slice width", "Width", "mm", 5.1, 5, null, string.Empty, null, null, window, Manual: true),
        };
        var result = new PhantomAnalysisResult(new PhantomFit([], 0, false, []), [], metrics);
        var lines = PhantomAnalysisLines.Build(metrics, null, new Dictionary<string, double>(), CriteriaTables.Get(CriteriaTables.AcrCt2017),
            ProtocolFamily.AdultHead, BaselineTolerances.Default).SelectMany(g => g.Lines).ToList();
        var snapshot = PhantomAnalysisViewModel.Snapshot(result, new Dictionary<string, double>(), lines, hasCriteria: true);
        AcceptedResult Of(string test) => snapshot.Single(r => r.Test == test);
        Assert.Equal(WorksheetVerdict.Pass, Of("ct-number:bone").Verdict);
        Assert.Equal(WorksheetVerdict.Fail, Of("ct-number:air").Verdict);
        Assert.Null(Of("noise").Verdict);   // no limit, no baseline
        Assert.Equal(WorksheetVerdict.Missing, Of("cnr").Verdict);
        Assert.Equal(WorksheetVerdict.Confirm, Of("slice-width").Verdict);
        Assert.Null(Of("slice-width").Value);

        var confirmed = new Dictionary<string, double> { ["slice-width"] = 5.5 };
        var after = PhantomAnalysisViewModel.Snapshot(result, confirmed, lines, hasCriteria: true);
        Assert.Equal(5.5, after.Single(r => r.Test == "slice-width").Value);
        Assert.Equal(GroundTruthLines.Chip(CriteriaOutcome.Pass).Label, lines.Single(l => l.Test == "ct-number:bone").Verdict!.Label);
    }
}
