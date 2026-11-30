using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Data;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The section Comments boxes and the per-row Pass / Fail text columns of the fluoroscopy, CT, cabinet and dental reports: a comment typed
/// in a section's one-row text table prints under that section, and the verdict columns print Pass, Fail or N/A as text.
/// </summary>
public class PracticeSectionCommentsTests
{
    /// <summary>The golden case with extra one-row text entries (page.table.column -> text).</summary>
    private static JsonElement WithEntries(string folder, string caseId, params (string Key, string Text)[] entries)
    {
        var node = JsonNode.Parse(PracticeHarness.Case(folder, caseId).GetRawText())!;
        var tables = node["tables"]?.AsObject() ?? (node["tables"] = new JsonObject()).AsObject();
        foreach (var (key, text) in entries) tables[key] = new JsonArray(text);
        using var doc = JsonDocument.Parse(node.ToJsonString());
        return doc.RootElement.Clone();
    }

    private static string Text(string folder, string template, string modality, JsonElement c)
    {
        var run = PracticeHarness.Evaluate(folder, c);
        var (_, pages) = PracticeHarness.Render(folder, template, modality, run);
        return string.Join("\n", pages);
    }

    [Fact]
    public void A_fluoroscopy_report_prints_the_section_comments_and_the_row_verdicts()
    {
        var c = WithEntries("fluoro", "fl-carm-01", ("checklists.commentsGeneral.text", "Both pedals checked."), ("generator.commentsKvp.text", "Station 60 kV repeated."),
            ("maxRate.comments.text", "Lead sheet over the receptor."), ("imageQuality.comments.text", "Mesh imaged at 48 kV."));
        var text = Text("fluoro", "fluoro-c-arm.olympus-template.json", Modalities.FluoroCArm, c);
        foreach (var comment in new[] { "Both pedals checked.", "Station 60 kV repeated.", "Lead sheet over the receptor.", "Mesh imaged at 48 kV." })
            Assert.Contains(comment, text);
        Assert.Contains("Comments", text);
        Assert.Contains("Pass / Fail", text);                       // the per-row verdict columns
        var withoutComments = Text("fluoro", "fluoro-c-arm.olympus-template.json", Modalities.FluoroCArm, PracticeHarness.Case("fluoro", "fl-carm-01"));
        Assert.DoesNotContain("Both pedals checked.", withoutComments);
    }

    [Fact]
    public void A_CT_report_prints_the_section_comments_and_the_row_verdicts()
    {
        var c = WithEntries("ct", "ct-05", ("comments.sections.thickness", "Slices measured twice."), ("comments.sections.beam", "Beam width at 64 x 0.6."),
            ("comments.sections.alignment", "Lasers within 1 mm."));
        var text = Text("ct", "ct.olympus-template.json", Modalities.CT, c);
        foreach (var comment in new[] { "Slices measured twice.", "Beam width at 64 x 0.6.", "Lasers within 1 mm." })
            Assert.Contains(comment, text);
        Assert.Contains("Within 5 HU", text);                       // the uniformity verdict column
        Assert.Contains("Within ACR Values", text);                 // the CT number verdict column
    }

    [Fact]
    public void A_cabinet_report_prints_the_cleaning_comments()
    {
        var c = WithEntries("cabinet", "cab-01", ("cleaning.comments.text", "Chamber floor wiped with IPA."));
        var text = Text("cabinet", "xray-cabinet.olympus-template.json", Modalities.XRayCabinet, c);
        Assert.Contains("Chamber floor wiped", text);
        Assert.Contains("Survey Criteria", text);
    }

    [Fact]
    public void A_dental_report_prints_the_section_comments_and_the_row_verdicts()
    {
        var c = WithEntries("dental", "dental-nomad-2026", ("technique.commentsKvp.text", "Second station repeated."), ("linearity.comments.text", "Fixed-mA unit."));
        var text = Text("dental", "dental-intraoral.olympus-template.json", Modalities.DentalIntraoral, c);
        Assert.Contains("Second station repeated.", text);
        Assert.Contains("Fixed-mA unit.", text);
        Assert.Contains("Pass / Fail", text);
    }
}
