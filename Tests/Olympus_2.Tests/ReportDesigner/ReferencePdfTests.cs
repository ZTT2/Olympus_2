using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Reporting;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ReportDesigner;

/// <summary>The reference PDF drawn over the designer's sheets (RPT.11), kept per template on this computer.</summary>
public sealed class ReferencePdfTests : AdminDatabaseTests
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Olympus", "ReferencePdfTests-" + Guid.NewGuid().ToString("N"));

    public override void Dispose()
    {
        TemplateDraftViewModel.TimerFactory = null;
        try
        {
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }
        catch (IOException)
        {
            // a picture may still hold the file for a moment; the temp folder is cleaned later
        }
        base.Dispose();
    }

    private static ReportDesignerViewModel OpenDesigner(int? templateId = null)
    {
        TemplateDraftViewModel.TimerFactory = () => new FakeTimer();
        var id = templateId ?? ReportTemplateManager.CreateTemplate("Reference " + Guid.NewGuid().ToString("N")[..6], "Any", null).Id;
        var draft = ReportTemplateManager.GetVersions(id).FirstOrDefault(v => v.State == "Draft") ?? ReportTemplateManager.CreateDraft(id, null);
        return new ReportDesignerViewModel(new TemplateDraftViewModel(draft.Id),
            new ReportPreviewSeams { ListSessions = _ => Array.Empty<PreviewSessionChoice>(), CreateViewer = _ => null });
    }

    /// <summary>A real two-page PDF: two text blocks with a page break between them.</summary>
    private string TwoPagePdf()
    {
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = "Company page one" } });
        layout.Body.Add(new ReportBlock { Type = "pageBreak", Id = "b2", Props = new JsonObject() });
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b3", Props = new JsonObject { ["text"] = "Company page two" } });
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "house-style.pdf");
        File.WriteAllBytes(path, ReportRenderer.Render(layout, ReportTestContext.Sample(), new RenderOptions()));
        return path;
    }

    [Fact]
    public void The_stored_choice_reads_back_and_keeps_page_and_opacity_in_range()
    {
        var written = TemplateUnderlays.Write(new TemplateUnderlay(@"C:\Brand\report.pdf", 0, 2.0, false));
        Assert.Equal(new TemplateUnderlay(@"C:\Brand\report.pdf", 1, TemplateUnderlays.MaxOpacity, false), TemplateUnderlays.Parse(written));
        Assert.Null(TemplateUnderlays.Parse("not json"));
        Assert.Null(TemplateUnderlays.Parse("""{"page":2}"""));
        Assert.Equal(TemplateUnderlays.DefaultOpacity, TemplateUnderlays.Parse("""{"path":"a.pdf"}""")!.Opacity);
        Assert.StartsWith(TemplateUnderlays.KeyPrefix, TemplateUnderlays.KeyFor(7));
    }

    [AvaloniaFact]
    public async Task Choosing_a_PDF_draws_its_page_keeps_it_for_the_template_and_Remove_forgets_it()
    {
        var path = TwoPagePdf();
        int templateId;
        using (var designer = OpenDesigner())
        {
            templateId = designer.Draft.TemplateId;
            Assert.False(designer.HasUnderlay);
            designer.PickUnderlayFile = () => Task.FromResult<string?>(path);

            await designer.ChooseUnderlayCommand.ExecuteAsync(null);

            Assert.True(designer.HasUnderlay);
            Assert.Equal("house-style.pdf", designer.UnderlayFileName);
            Assert.Equal(2, designer.UnderlayPageCount);
            Assert.Equal("Page 1 of 2", designer.UnderlayPageText);
            Assert.NotNull(designer.ShownUnderlay);
            await designer.NextUnderlayPageCommand.ExecuteAsync(null);
            Assert.Equal(2, designer.UnderlayPage);
            designer.UnderlayOpacity = 50;
            designer.ShowUnderlay = false;
            Assert.Null(designer.ShownUnderlay);   // hidden, not forgotten
            Assert.NotNull(designer.UnderlayPicture);
        }

        Assert.Equal(new TemplateUnderlay(path, 2, 0.5, false), TemplateUnderlays.Read(templateId));

        using (var reopened = OpenDesigner(templateId))
        {
            for (var i = 0; i < 100 && reopened.UnderlayPicture is null; i++) await Task.Delay(20, TestContext.Current.CancellationToken);
            Assert.Equal(2, reopened.UnderlayPage);
            Assert.False(reopened.ShowUnderlay);
            Assert.Equal(50, reopened.UnderlayOpacity);
            Assert.NotNull(reopened.UnderlayPicture);

            reopened.RemoveUnderlayCommand.Execute(null);
            Assert.False(reopened.HasUnderlay);
            Assert.Null(reopened.UnderlayPicture);
        }

        Assert.Null(TemplateUnderlays.Read(templateId));
    }

    [AvaloniaFact]
    public async Task A_missing_file_says_so_and_keeps_the_choice()
    {
        using var designer = OpenDesigner();
        await designer.LoadUnderlayAsync(Path.Combine(_folder, "gone.pdf"), 1);

        Assert.True(designer.HasUnderlay);
        Assert.Null(designer.UnderlayPicture);
        Assert.StartsWith("The reference PDF is no longer at", designer.UnderlayError);
    }
}
