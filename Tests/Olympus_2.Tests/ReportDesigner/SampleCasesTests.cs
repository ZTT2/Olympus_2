using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ReportDesigner;

/// <summary>The Sample cases tab of the report designer (RPT.09): the draft rendered with every sample scenario, one page at a time.</summary>
public sealed class SampleCasesTests : AdminDatabaseTests
{
    private static ReportDesignerViewModel OpenDesigner()
    {
        TemplateDraftViewModel.TimerFactory = () => new FakeTimer();
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "heading", Id = "b1", Props = new JsonObject { ["text"] = "{site.name}" } });
        layout.Body.Add(new ReportBlock { Type = "notes", Id = "b2", Props = new JsonObject() });
        var template = ReportTemplateManager.CreateTemplate("Cases " + Guid.NewGuid().ToString("N")[..6], "CT", null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        ReportTemplateManager.SaveDraft(draft.Id, layout);
        return new ReportDesignerViewModel(new TemplateDraftViewModel(draft.Id),
            new ReportPreviewSeams { ListSessions = _ => Array.Empty<PreviewSessionChoice>(), CreateViewer = _ => null });
    }

    public override void Dispose()
    {
        TemplateDraftViewModel.TimerFactory = null;
        base.Dispose();
    }

    [AvaloniaFact]
    public async Task Refresh_renders_every_scenario_and_shows_its_first_page()
    {
        using var designer = OpenDesigner();
        Assert.Equal(new[] { SampleScenario.Typical, SampleScenario.AllPass, SampleScenario.NothingRecorded, SampleScenario.LongText },
            designer.SampleCases.Select(c => c.Scenario));
        Assert.False(designer.HasSampleCases);

        await designer.RefreshSampleCasesCommand.ExecuteAsync(null);

        Assert.True(designer.HasSampleCases);
        Assert.False(designer.IsRenderingSampleCases);
        Assert.All(designer.SampleCases, c =>
        {
            Assert.True(c.PageCount >= 1, c.Name);
            Assert.True(c.HasPicture, c.Name);
            Assert.False(c.IsBusy);
            Assert.Empty(c.Message);
        });
        Assert.Equal(1, designer.ComparePage);
        Assert.False(designer.PreviousComparePageCommand.CanExecute(null));
        Assert.StartsWith("Page 1 of ", designer.ComparePageText);
    }

    [AvaloniaFact]
    public async Task An_edit_after_the_render_marks_the_cases_out_of_date_and_a_refresh_clears_it()
    {
        using var designer = OpenDesigner();
        designer.Draft.SelectedBlockId = "b2";
        Assert.False(designer.SampleCasesOutOfDate);   // nothing rendered yet: nothing to be out of date

        await designer.RefreshSampleCasesCommand.ExecuteAsync(null);
        Assert.True(designer.AddPageCommand.CanExecute(null));
        designer.AddPageCommand.Execute(null);
        Assert.True(designer.SampleCasesOutOfDate);

        await designer.RefreshSampleCasesCommand.ExecuteAsync(null);
        Assert.False(designer.SampleCasesOutOfDate);
    }
}
