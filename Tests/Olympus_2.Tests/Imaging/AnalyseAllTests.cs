using System.Linq;
using Avalonia.Headless.XUnit;
using Lucide.Avalonia;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.PhantomAnalysis;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Imaging;

/// <summary>Analyse all imported series at once (DCM.09).</summary>
public class AnalyseAllTests
{
    [Theory]
    [InlineData("CT", "ACR Head", null, true)]
    [InlineData("CT", "Localizer", "ACR 464 QA", true)]
    [InlineData("CT", "Daily water", null, true)]
    [InlineData("CT", "Chest routine", "CT CHEST", false)]
    [InlineData("SR", "ACR", null, false)]   // no analysis for the modality
    public void A_series_looks_like_a_phantom_when_its_descriptions_name_one(string modality, string description, string? study, bool expected) =>
        Assert.Equal(expected, PhantomTriage.LooksLikePhantom(modality, description, study));

    private static PhantomAnalysisLine Line(StudyStateChip? verdict) =>
        new("t", "T", "1", "", "", "", null, new Olympus.PhantomQa.QaWindow("W", 1, 0), verdict);

    [Fact]
    public void The_chip_counts_fails_then_near_limit_results()
    {
        var pass = new StudyStateChip("Pass", LucideIconKind.CircleCheck, StudyStates.Pass);
        var fail = new StudyStateChip("Fail", LucideIconKind.CircleX, StudyStates.Fail);
        var warn = new StudyStateChip("Pass (must only)", LucideIconKind.TriangleExclamationPoint, StudyStates.Warning);
        Assert.Equal("2 failed", PhantomTriage.Summary([Line(fail), Line(fail), Line(warn), Line(pass)]).Label);
        Assert.Equal("1 near limit", PhantomTriage.Summary([Line(warn), Line(pass)]).Label);
        Assert.Same(PhantomTriage.PassedChip, PhantomTriage.Summary([Line(pass), Line(null)]));
        Assert.Same(PhantomTriage.AnalysedChip, PhantomTriage.Summary([Line(null)]));
    }

    [AvaloniaFact]
    public async Task An_import_analyses_the_phantom_series_and_marks_its_row()
    {
        using var acr = PhantomAnalysisTabTests.AcrSeries();
        using var vm = new DicomViewerViewModel { AnalyseAfterImport = true };
        await vm.ImportPathsAsync([acr.Path]);
        await vm.AnalyseAllTask;
        var chip = vm.Series.Single().AnalysisChip;
        Assert.NotNull(chip);
        Assert.NotSame(PhantomTriage.QueuedChip, chip);
        Assert.NotSame(PhantomTriage.FailedToRunChip, chip);
        Assert.NotSame(PhantomTriage.SkippedChip, chip);
    }

    [AvaloniaFact]
    public async Task With_the_switch_off_an_import_analyses_nothing_until_Analyse_All()
    {
        using var acr = PhantomAnalysisTabTests.AcrSeries();
        using var plain = new TempFolder();
        SyntheticDicom.WriteCtSeries(plain.Path, 2, size: 16, seriesDescription: "Head routine", seriesUid: "1.2.3.4.5.99");
        using var vm = new DicomViewerViewModel { AnalyseAfterImport = false };
        await vm.ImportPathsAsync([acr.Path, plain.Path]);
        await vm.AnalyseAllTask;
        Assert.All(vm.Series, s => Assert.Null(s.AnalysisChip));

        await vm.AnalyseAllCommand.ExecuteAsync(null);
        Assert.NotNull(vm.Series.Single(s => s.Series.Description == "ACR Head").AnalysisChip);
        Assert.Null(vm.Series.Single(s => s.Series.Description == "Head routine").AnalysisChip);   // not a phantom
    }
}
