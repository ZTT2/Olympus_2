using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.ViewModels;
using ShadUI;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Reporting;

/// <summary>The combined (site visit) test report PDF: each session renders with its own template version, one after another.</summary>
public sealed class CombinedReportTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly ReportTemplateManager _manager = new();
    private readonly Sites _site;
    private readonly Units _unit;

    public CombinedReportTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        (_site, _unit) = _db.AddSiteAndUnit();
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static ReportBlock Text(string text, string id, bool internalOnly = false)
    {
        var block = new ReportBlock { Type = "text", Id = id, Props = new JsonObject { ["text"] = text } };
        if (internalOnly) block.Tags.Add("internal");
        return block;
    }

    /// <summary>Publishes a template version whose body is the given blocks; returns the version id.</summary>
    private int Publish(string name, params ReportBlock[] body)
    {
        var template = _manager.CreateTemplate(name, "Any", null);
        var draft = _manager.CreateDraft(template.Id, null);
        _manager.SaveDraft(draft.Id, new ReportLayout { Body = body.ToList() });
        Assert.True(_manager.Publish(draft.Id, "Setup").Published);
        return draft.Id;
    }

    private (Sites, Units, TestSession) Session(int? templateVersionId, string testName)
    {
        var session = new TestSession
        {
            UnitId = _unit.id!.Value, UnitType = _unit.Modality!, TestType = "Annual survey", Physicist = "Tester",
            TestDate = new DateTime(2026, 3, 2), Status = TestSession.Complete, ProtocolName = "Sample", ProtocolVersion = 1,
            TemplateVersionID = templateVersionId,
            Results = { new TestResult { TestId = "t1", TestName = testName, Section = "General", ResultValue = 1, Status = TestStatus.Pass, SortOrder = 1 } }
        };
        TestManager.SaveSession(session);
        return (_site, _unit, session);
    }

    private static int PageWith(IReadOnlyList<string> pages, string text) => pages.ToList().FindIndex(p => p.Contains(text));

    [Fact]
    public async Task Each_session_prints_its_own_template_in_order_and_starts_on_a_new_page()
    {
        var first = Publish("First template", Text("ALPHA-TEMPLATE-TEXT", "b1"));
        var second = Publish("Second template", Text("BETA-TEMPLATE-TEXT", "b1"));

        var pdf = await TestReportService.GenerateCombinedPdfAsync(
            [Session(first, "Test one"), Session(second, "Test two")], "Site visit", new RenderOptions(ClientCopy: true), CancellationToken.None);

        var pages = PdfText.PageTexts(pdf);
        var alpha = PageWith(pages, "ALPHA-TEMPLATE-TEXT");
        var beta = PageWith(pages, "BETA-TEMPLATE-TEXT");
        Assert.Equal(0, alpha);
        Assert.True(beta > alpha, "The second session's text comes on a later page than the first's.");
        Assert.DoesNotContain("BETA-TEMPLATE-TEXT", pages[alpha]);
        Assert.DoesNotContain("ALPHA-TEMPLATE-TEXT", pages[beta]);
        Assert.Equal(-1, pages.Skip(alpha + 1).ToList().FindIndex(p => p.Contains("ALPHA-TEMPLATE-TEXT")));
    }

    [Fact]
    public async Task A_session_without_a_template_version_renders_Standard_in_the_same_document()
    {
        var custom = Publish("Custom template", Text("CUSTOM-TEMPLATE-TEXT", "b1"));

        var pdf = await TestReportService.GenerateCombinedPdfAsync(
            [Session(custom, "Custom test"), Session(null, "Standard test")], "Site visit", new RenderOptions(ClientCopy: true), CancellationToken.None);

        var pages = PdfText.PageTexts(pdf);
        var customPage = PageWith(pages, "CUSTOM-TEMPLATE-TEXT");
        var standardPage = PageWith(pages, "Standard test");
        Assert.Equal(0, customPage);
        Assert.True(standardPage > customPage, "Standard prints the second session's test on a later page.");
        Assert.DoesNotContain("CUSTOM-TEMPLATE-TEXT", pages[standardPage]);
    }

    [Fact]
    public async Task An_internal_block_is_left_out_when_the_copy_is_a_client_copy()
    {
        var version = Publish("With internal", Text("PUBLIC-NOTE", "b1"), Text("INTERNAL-NOTE", "b2", internalOnly: true));
        var reports = new[] { Session(version, "Test one") };

        var client = string.Join(" ", PdfText.PageTexts(
            await TestReportService.GenerateCombinedPdfAsync(reports, "Site visit", new RenderOptions(ClientCopy: true), CancellationToken.None)));
        var full = string.Join(" ", PdfText.PageTexts(
            await TestReportService.GenerateCombinedPdfAsync(reports, "Site visit", new RenderOptions(ClientCopy: false), CancellationToken.None)));

        Assert.Contains("PUBLIC-NOTE", client);
        Assert.DoesNotContain("INTERNAL-NOTE", client);
        Assert.Contains("INTERNAL-NOTE", full);
    }

    [AvaloniaFact]
    public async Task The_site_visit_view_models_own_export_leaves_an_internal_block_out()
    {
        var version = Publish("Visit with internal", Text("PUBLIC-VISIT-NOTE", "b1"), Text("INTERNAL-VISIT-NOTE", "b2", internalOnly: true));
        var (site, unit, session) = Session(version, "Test one");
        var visit = new SiteVisitViewModel(new DialogManager(), site, _ => { });

        var pdf = await visit.CreateVisitPdfAsync([(unit, session)]);

        var text = string.Join(" ", PdfText.PageTexts(pdf));
        Assert.Contains("PUBLIC-VISIT-NOTE", text);
        Assert.DoesNotContain("INTERNAL-VISIT-NOTE", text);
    }

    [Fact]
    public async Task An_empty_list_throws_ArgumentException()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => TestReportService.GenerateCombinedPdfAsync(
            [], "Site visit", new RenderOptions(ClientCopy: true), CancellationToken.None));
    }
}
