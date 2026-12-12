using System.Text.Json.Nodes;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Reporting;

/// <summary>RPT.18: dose reports and annual summaries laid out by a template of their template kind.</summary>
public sealed class ReportDocumentsTests
{
    private static string Text(byte[] pdf) => string.Join("\n", PdfText.PageTexts(pdf));

    private static string Render(string kind, SampleScenario scenario) =>
        Text(ReportRenderer.Render(ReportDocumentLayouts.For(kind), ReportDocumentSamples.For(kind, scenario)!, new RenderOptions(ClientCopy: true)));

    [Fact]
    public void Dose_tokens_take_their_values_from_the_dose_report()
    {
        var context = ReportDocumentSamples.For(ReportKinds.DoseReport, SampleScenario.Typical)!;

        Assert.Equal("Jordan Avery · MRN 000123456", ReportTokens.Expand("{dose.patient}", context));
        Assert.Equal("CT", ReportTokens.Expand("{dose.examType}", context));
        Assert.Equal("Riverside Imaging Center", ReportTokens.Expand("{dose.site}", context));
    }

    [Fact]
    public void A_document_token_is_empty_in_a_test_report_and_drops_its_optional_segment()
    {
        var context = new ReportContext();

        Assert.Equal("Before  after", ReportTokens.Expand("Before {annual.site} after", context));
        Assert.Equal("Before", ReportTokens.Expand("Before[[ for {dose.patient}]]", context));
    }

    [Fact]
    public void The_document_tokens_are_known_to_the_unknown_token_check()
    {
        Assert.Empty(ReportTokenNames.UnknownTokens("{dose.mrn} {annual.overdue}"));
        Assert.Equal("dose.mrn", Assert.Single(ReportTokenNames.UnknownTokens("{dose.mnr}")).Suggestion);
    }

    [Fact]
    public void The_dose_report_layout_prints_the_report()
    {
        var text = Render(ReportKinds.DoseReport, SampleScenario.Typical);

        Assert.Contains("PATIENT DOSIMETRY REPORT · CONFIDENTIAL", text);
        Assert.Contains("Jordan Avery · MRN 000123456", text);
        Assert.Contains("RESULTS", text);
        Assert.Contains("FOLLOW-UP PLAN", text);
        Assert.Contains("Medical physicist: Dana Whitfield, MS, DABR", text);
        Assert.DoesNotContain("{dose.", text);
    }

    [Fact]
    public void The_annual_summary_layout_prints_the_units_and_sessions_and_says_when_there_are_none()
    {
        var typical = Render(ReportKinds.AnnualSummary, SampleScenario.Typical);
        Assert.Contains("ANNUAL SITE SUMMARY", typical);
        Assert.Contains("Siemens SOMATOM go.Up", typical);
        Assert.Contains("TEST SESSIONS IN THE PERIOD (3)", typical);
        Assert.DoesNotContain("{annual.", typical);

        var empty = Render(ReportKinds.AnnualSummary, SampleScenario.NothingRecorded);
        Assert.Contains("No units at this site in the period.", empty);
        Assert.Contains("No completed test sessions in the period.", empty);
    }

    [Theory]
    [InlineData(ReportKinds.DoseReport)]
    [InlineData(ReportKinds.AnnualSummary)]
    public void Every_scenario_renders_with_the_built_in_layout(string kind)
    {
        foreach (var scenario in Enum.GetValues<SampleScenario>())
            Assert.NotEmpty(Render(kind, scenario));
    }

    [Theory]
    [InlineData(ReportKinds.DoseReport)]
    [InlineData(ReportKinds.AnnualSummary)]
    public void The_built_in_layout_has_no_problems_in_its_own_kind(string kind) =>
        Assert.Empty(TemplateValidator.Validate(ReportDocumentLayouts.For(kind), kind, null));

    [Fact]
    public void A_document_table_in_a_test_report_template_is_a_warning()
    {
        var problems = TemplateValidator.Validate(ReportDocumentLayouts.For(ReportKinds.DoseReport), "CT", null);

        Assert.Contains(problems, p => p.Code == "R603" && p.Severity == ProblemSeverity.Warning && p.Message.Contains("dose.facts"));
        Assert.DoesNotContain(problems, p => p.Severity == ProblemSeverity.Error);
    }

    [Fact]
    public void A_template_kind_is_a_scope_but_no_modality()
    {
        Assert.Equal(ReportKinds.DoseReport, ReportKinds.Canonical("dose REPORT"));
        Assert.Equal("CT", ReportKinds.Canonical("CT"));
        Assert.Null(ReportKinds.Canonical("Shielding"));
        Assert.DoesNotContain(ReportKinds.AnnualSummary, Olympus_2.Data.Modalities.All);
        Assert.Null(TemplateDraftViewModelSuite());
    }

    private static object? TemplateDraftViewModelSuite() => Olympus_2.ViewModels.TemplateDraftViewModel.ResolveSuite(ReportKinds.DoseReport);
}

/// <summary>RPT.18: the dose report and annual summary PDFs fall back to the built-in PDF until a template of their kind is published.</summary>
public sealed class ReportDocumentsPublishedTests : AdminDatabaseTests
{
    private const string Marker = "LAID OUT BY THE PRACTICE TEMPLATE";

    private static void Publish(string kind)
    {
        var layout = ReportDocumentLayouts.For(kind);
        layout.Body.Insert(0, new ReportBlock { Type = "text", Id = "b900", Props = new JsonObject { ["text"] = Marker } });
        var template = ReportTemplateManager.CreateTemplate(kind + " layout", kind, null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        ReportTemplateManager.SaveDraft(draft.Id, layout);
        Assert.True(ReportTemplateManager.Publish(draft.Id, "First").Published);
    }

    private static string Text(byte[] pdf) => string.Join("\n", PdfText.PageTexts(pdf));

    [Fact]
    public void A_dose_report_prints_the_built_in_pdf_until_a_dose_report_template_is_published()
    {
        var display = ReportDocumentSamples.DoseReportOf(SampleScenario.Typical);
        var before = Text(ReportDocuments.DoseReportPdf(display));
        Assert.Contains("PATIENT DOSIMETRY REPORT · CONFIDENTIAL", before);
        Assert.DoesNotContain(Marker, before);

        Publish(ReportKinds.DoseReport);

        var after = Text(ReportDocuments.DoseReportPdf(display));
        Assert.Contains(Marker, after);
        Assert.Contains("Jordan Avery · MRN 000123456", after);
    }

    [Fact]
    public void An_annual_summary_uses_only_a_published_annual_summary_template()
    {
        var data = ReportDocumentSamples.AnnualSummaryOf(SampleScenario.Typical);
        Publish(ReportKinds.DoseReport);
        Assert.DoesNotContain(Marker, Text(ReportDocuments.AnnualSummaryPdf(data)));

        Publish(ReportKinds.AnnualSummary);

        var after = Text(ReportDocuments.AnnualSummaryPdf(data));
        Assert.Contains(Marker, after);
        Assert.Contains("Siemens SOMATOM go.Up", after);
    }

    [Fact]
    public async Task The_annual_summary_preview_lists_the_sites_and_builds_the_chosen_sites_summary()
    {
        EquipmentManager.AddSite(new Sites { Name = "Harbor Clinic", FacilityName = "X", AddressLine1 = "x", City = "x", State = "x", ZIP = "x", Shortcode = "HC" });

        var choice = Assert.Single(Olympus_2.ViewModels.ReportPreviewViewModel.ListCompleteSessions(ReportKinds.AnnualSummary),
            c => c.Label.StartsWith("Harbor Clinic", StringComparison.Ordinal));
        Assert.Equal(ReportKinds.AnnualSummary, choice.Kind);

        var context = await Olympus_2.ViewModels.ReportPreviewViewModel.BuildContextFor(choice, ReportDocumentLayouts.For(ReportKinds.AnnualSummary),
            TestContext.Current.CancellationToken);
        Assert.Equal("Harbor Clinic", ReportTokens.Expand("{annual.site}", context));
        Assert.Equal("0", ReportTokens.Expand("{annual.units}", context));
    }

    [Fact]
    public void A_template_kind_template_stays_out_of_the_test_report_scopes()
    {
        var template = ReportTemplateManager.CreateTemplate("Dose layout", "dose report", null);

        Assert.Equal(ReportKinds.DoseReport, template.Scope);
        Assert.Contains(ReportKinds.AnnualSummary, new Olympus_2.ViewModels.NewTemplateEditorViewModel(Array.Empty<Olympus_2.ViewModels.NewTemplateSource>(), null).Scopes);
    }
}
