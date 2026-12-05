using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>
///     Redesign C1, stage 1: on Tests and Outline the selected test opens in the editor beside the outline, each outline test shows
///     its sample result, and the toolbar's Preview switch pushes the physicist's preview in beside the editor.
/// </summary>
public sealed class SuiteSplitEditorTests : AdminDatabaseTests
{
    public override void Dispose()
    {
        SuiteDraftViewModel.SampleResultsEnabled = false;
        base.Dispose();
    }

    private static TestSuite Ct()
    {
        var suite = SuiteManager.GetSuites().First(s => s.Modality == "CT");
        if (SuiteManager.GetDraft(suite.Id) is { } old) SuiteManager.DeleteDraft(old.Id);
        return suite;
    }

    private static async Task<TestSuitesViewModel> OpenAsync()
    {
        var suite = Ct();
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        await page.OpenSuiteCommand.ExecuteAsync(null);
        return page;
    }

    [AvaloniaFact]
    public void Every_test_of_a_suite_gets_a_sample_result()
    {
        var suite = Ct();
        var definition = SuiteDefinition.FromJson(SuiteManager.GetLatestPublished(suite.Id)!.Definition);

        var samples = SuiteSampleResults.Compute(definition, "CT");

        Assert.NotEmpty(definition.Tests);
        foreach (var test in definition.Tests) Assert.True(samples.ContainsKey(test.Id), $"no sample result for {test.Id}");
        Assert.Contains(samples.Values, r => r.Status is TestStatus.Pass or TestStatus.Fail or TestStatus.Recorded);
    }

    [AvaloniaFact]
    public void A_suite_that_cannot_be_worked_out_gives_no_chips_and_does_not_throw()
    {
        var broken = new SuiteDefinition { Tests = { new SuiteTest { Id = "x", Name = "X", Formula = "{nope" } } };

        var samples = SuiteSampleResults.Compute(broken, "CT");

        Assert.NotNull(samples);
    }

    [AvaloniaFact]
    public async Task Opening_a_draft_fills_the_outline_chips_when_sample_results_are_on()
    {
        SuiteDraftViewModel.SampleResultsEnabled = true;
        using var page = await OpenAsync();
        var draft = page.Draft!;

        Assert.NotEmpty(draft.SampleResults);
        var first = draft.Definition.Tests[0];
        Assert.Same(draft.SampleResults[first.Id], draft.Outline.SampleOf(first.Id));
    }

    [AvaloniaFact]
    public async Task Sample_results_stay_off_by_default()
    {
        using var page = await OpenAsync();

        Assert.Empty(page.Draft!.SampleResults);
        Assert.Null(page.Draft.Outline.SampleOf(page.Draft.Definition.Tests[0].Id));
    }

    [AvaloniaFact]
    public async Task The_selected_test_opens_in_the_editor_beside_the_outline_and_Preview_pushes_in()
    {
        using var page = await OpenAsync();
        var window = new Window { Width = 1600, Height = 900, Content = page };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var editor = window.GetVisualDescendants().OfType<TestEditorScroll>().Single();
        Assert.True(editor.IsEffectivelyVisible);
        Assert.Same(page.Draft!.Editor, editor.DataContext);
        var preview = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PreviewPane");
        Assert.True(page.ShowsPreviewSwitch);
        Assert.False(preview.IsVisible);

        page.IsPreviewPaneOpen = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(preview.IsEffectivelyVisible);
        Assert.Same(page.Draft.Editor!.Preview, preview.GetVisualDescendants().OfType<LivePreviewPane>().Single().DataContext);

        // No test selected: the suite header editor shows, and the preview has nothing to show.
        page.Draft.SelectedTest = null;
        Dispatcher.UIThread.RunJobs();
        Assert.False(preview.IsVisible);

        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Scope);
        Assert.False(page.ShowsPreviewSwitch);
        window.Close();
    }
}
