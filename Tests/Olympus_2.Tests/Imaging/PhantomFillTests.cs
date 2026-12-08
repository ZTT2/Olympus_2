using System.Globalization;
using Avalonia.Headless.XUnit;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Criteria;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Imaging;

/// <summary>The testing dialog's phantom reading fill (ADD-015 Phase 1): the Data menu command, its preview and what it enters.</summary>
public class PhantomFillTests
{
    private static SuitePage PhantomPage()
    {
        var file = PracticeDefaults.Files.Single(f => f.Modality == Modalities.CT).SuiteFile;
        return SuiteJson.ReadFile(PracticeDefaults.ReadResource(file)).Result.Definition!.Pages.Single(p => p.Id == "phantom");
    }

    private static StoredPhantomAnalysis Stored(string? family = null) => new(AcrCt464Analyzer.AnalyzerId, AcrCt464Analyzer.Acr2017Preset,
        new Dictionary<string, int>(), new Dictionary<string, double> { ["resolution"] = 6.5 }, new Dictionary<string, double>(), DateTime.UtcNow,
        new Dictionary<string, double> { [PhantomReadings.Mean("water")] = 1.25, [PhantomReadings.Mean("air")] = -990 }, family);

    private static (TestDatabase Db, TestSessionEditorViewModel Editor) Open()
    {
        var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var page = PhantomPage();
        page.Test = "a";
        var suite = new ResolvedSuite
        {
            Pages = new[] { page },
            Tests = new[] { new ResolvedTest(new SuiteTest { Id = "a", Name = "CT numbers", Formula = "mean({data.phantom.ctNumbers.water})" }, ResolvedOrigin.Base) },
        };
        var session = new TestSession { UnitId = unit.id!.Value, UnitType = "CT", Results = new() { new() { TestId = "a" } } };
        return (db, new TestSessionEditorViewModel(new DialogManager(), site, unit, suite, session, mode: SessionMode.Trial));
    }

    private static ImageSeries Series(string setting) => new() { Id = 7, Modality = "CT", Kind = SeriesKinds.Test, ScanSetting = setting };

    private static string Text(double v) => v.ToString("0.0", CultureInfo.CurrentCulture);

    [AvaloniaFact]
    public async Task The_Data_menu_fills_the_ticked_cells_of_the_family_row_after_the_preview()
    {
        var (db, editor) = Open();
        using var _ = db;
        editor.LinkedSeries.Add(Series("ACR – Adult abdomen"));
        editor.PhantomAnalysisOf = _ => Task.FromResult<StoredPhantomAnalysis?>(Stored());
        PhantomFillPreviewViewModel? shown = null;
        editor.ShowPhantomFillPreview = p =>
        {
            shown = p;
            p.ApplyCommand.Execute(null);
            return Task.FromResult(true);
        };

        await editor.FillFromPhantomAnalysisCommand.ExecuteAsync(null);

        Assert.NotNull(shown);
        Assert.Equal(ProtocolFamily.AdultAbdomen, shown.Sources.Single().Family.Family);   // guessed from the scan setting
        var keys = editor.InputPages[0].ToKeys();
        Assert.Equal(Text(1.25), keys["@phantom.ctNumbers.water#2"]);                         // row 2: Adult Abdomen
        Assert.Equal(Text(-990), keys["@phantom.ctNumbers.air#2"]);
        Assert.Contains("Entered", editor.InfoMessage, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Changing_the_family_in_the_preview_moves_the_values_and_cancel_enters_nothing()
    {
        var (db, editor) = Open();
        using var _ = db;
        editor.LinkedSeries.Add(Series("ACR"));
        editor.PhantomAnalysisOf = _ => Task.FromResult<StoredPhantomAnalysis?>(Stored(nameof(ProtocolFamily.AdultAbdomen)));
        editor.ShowPhantomFillPreview = p =>
        {
            Assert.Contains(p.Rows, r => r.Fill.TableId == "ctNumbers" && r.Fill.Row == 2);
            p.Sources[0].Family = p.Sources[0].Families.Single(f => f.Family == ProtocolFamily.AdultHead);
            Assert.Contains(p.Rows, r => r.Fill.TableId == "ctNumbers" && r.Fill.Row == 1);
            Assert.DoesNotContain(p.Rows, r => r.Fill.TableId == "ctNumbers" && r.Fill.Row == 2);
            p.CancelCommand.Execute(null);
            return Task.FromResult(false);
        };

        await editor.FillFromPhantomAnalysisCommand.ExecuteAsync(null);

        Assert.DoesNotContain(editor.InputPages[0].ToKeys().Keys, k => k.StartsWith("@phantom.ctNumbers", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task Without_a_linked_phantom_series_it_says_to_link_one()
    {
        var (db, editor) = Open();
        using var _ = db;
        editor.ShowPhantomFillPreview = _ => throw new InvalidOperationException("no preview without a series");
        await editor.FillFromPhantomAnalysisCommand.ExecuteAsync(null);
        Assert.Equal(TestSessionEditorViewModel.NoPhantomSeriesMessage, editor.InfoMessage);
    }

    [AvaloniaFact]
    public async Task A_series_whose_phantom_was_not_found_is_named_and_nothing_is_shown()
    {
        var (db, editor) = Open();
        using var _ = db;
        editor.LinkedSeries.Add(Series("ACR head"));
        editor.PhantomAnalysisOf = _ => Task.FromResult<StoredPhantomAnalysis?>(null);
        editor.ShowPhantomFillPreview = _ => throw new InvalidOperationException("no preview without an analysis");
        await editor.FillFromPhantomAnalysisCommand.ExecuteAsync(null);
        Assert.Contains("ACR head: the phantom was not found", editor.InfoMessage, StringComparison.Ordinal);
    }
}
