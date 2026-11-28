using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Reporting;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Perf;

/// <summary>
/// WP-20 baseline for the Report Templates properties pane (WP-22c, A21-01): one property edit on a draft of a 40-block body.
/// Explicit: the default `dotnet test` skips it. Run:
///
///     dotnet Tests/Olympus_2.Tests/bin/Release/net10.0/Olympus_2.Tests.dll -explicit only -class "Olympus_2.Tests.Perf.BaselineReportTemplatesTests" -parallel none -diagnostics
/// </summary>
public sealed class BaselineReportTemplatesTests : AdminDatabaseTests
{
    public override void Dispose()
    {
        TemplateDraftViewModel.TimerFactory = null;
        base.Dispose();
    }

    [AvaloniaFact(Explicit = true)]
    public void Properties_pane_one_property_edit()
    {
        TemplateDraftViewModel.TimerFactory = () => new FakeTimer();
        var layout = new ReportLayout();
        for (var i = 0; i < 40; i++)
            layout.Body.Add(new ReportBlock { Type = "text", Id = "b" + i, Props = new JsonObject { ["text"] = "Block " + i } });
        var template = ReportTemplateManager.CreateTemplate("Baseline", "Any", null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        ReportTemplateManager.SaveDraft(draft.Id, layout);
        var host = new TemplateDraftViewModel(draft.Id) { SelectedBlockId = "b5" };
        using var pane = new BlockPropertiesViewModel(host);
        var field = pane.Fields.Single(f => f.Name == "text");

        var n = 0;
        var reloads = pane.ReloadCount;
        Baseline.Measure("WP-22c", "Report Templates properties pane: one property edit", () => field.Text = "Edited " + n++);
        Baseline.Report($"BASELINE WP-22c reloads per edit={(pane.ReloadCount - reloads) / (double)(n)}");
        host.Stop();
    }
}
