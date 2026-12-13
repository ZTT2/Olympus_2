using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Reporting;

/// <summary>
/// The facts of one sample test session that the canvas summaries quote: counts, names and the overall result status.
/// The caller builds it from the sample test session; Models/ never reads the database. Every member defaults to zero or null.
/// </summary>
/// <param name="TestCount">The number of tests in the sample test session.</param>
/// <param name="FailedCount">The number of tests with a failed result status.</param>
/// <param name="ReadingCount">The number of readings recorded in the sample test session.</param>
/// <param name="KeyImageCount">The number of key images of the sample test session.</param>
/// <param name="InstrumentCount">The number of test equipment items listed on the sample test session.</param>
/// <param name="FollowUpCount">The number of follow-ups of the sample test session.</param>
/// <param name="OpenFollowUpCount">The number of follow-ups still open.</param>
/// <param name="SiteName">The site name of the sample test session.</param>
/// <param name="UnitLabel">The label of the unit under test.</param>
/// <param name="PhysicistName">The name of the physicist on the sample test session.</param>
/// <param name="ResultText">The overall result status as written, for example "Pass".</param>
/// <param name="SessionDate">The date of the sample test session.</param>
public sealed record SampleFacts(
    int TestCount = 0,
    int FailedCount = 0,
    int ReadingCount = 0,
    int KeyImageCount = 0,
    int InstrumentCount = 0,
    int FollowUpCount = 0,
    int OpenFollowUpCount = 0,
    string? SiteName = null,
    string? UnitLabel = null,
    string? PhysicistName = null,
    string? ResultText = null,
    DateTime? SessionDate = null);

/// <summary>
/// One-line summaries of report blocks for the report designer canvas (spec §7.1). Each line is the catalogue label,
/// a separator and a detail built from the block's own properties and, when given, the sample test session facts.
/// Without a sample, only the block's setup is described; no numbers are invented. Models/ code: pure, never throws.
/// </summary>
public static class BlockSummaries
{
    private const int MaxLength = 80;
    private const int MaxTextLength = 40;
    private const string Separator = " · ";
    private const string Ellipsis = "…";

    /// <summary>
    /// One short line for a block: "&lt;Label&gt; · &lt;detail&gt;", single line, at most 80 characters.
    /// Unknown block types give "Unknown block 'x'". A null <paramref name="sample"/> describes the setup only.
    /// </summary>
    /// <param name="block">The block to summarise.</param>
    /// <param name="sample">The sample test session facts, or null when no sample is chosen.</param>
    /// <returns>The summary line for the canvas card.</returns>
    public static string Summarize(ReportBlock block, SampleFacts? sample)
    {
        if (block is null) return Finish("Unknown block ''");
        var description = BlockCatalogue.Find(block.Type);
        if (description is null) return Finish($"Unknown block '{block.Type}'");

        string detail;
        try
        {
            detail = Detail(block, description.Type, sample);
        }
        catch (Exception)
        {
            detail = string.Empty;
        }

        return Finish(detail.Length == 0 ? description.Label : description.Label + Separator + detail);
    }

    private static string Detail(ReportBlock block, string type, SampleFacts? sample) => type switch
    {
        "text" => Snippet(block.Str("text")),
        "heading" => Snippet(block.Str("text")),
        "image" => ImageName(block.Str("image")),
        "columns" => block.Numbers("widths").Count.Plural("column"),
        "letterhead" => sample?.SiteName is { Length: > 0 } site ? site : "practice brand",
        "infoPanel" => InfoPanel(block),
        "instruments" => sample is null
            ? "lists the test equipment"
            : sample.InstrumentCount == 0 ? "none listed" : $"{sample.InstrumentCount} listed",
        "resultBadge" => ResultBadge(block, sample),
        "summaryTable" => SummaryTable(block, sample),
        "readings" => Readings(block, sample),
        "formula" => Formula(block),
        "chart" => Chart(block),
        "keyImages" => KeyImages(block, sample),
        "followUps" => FollowUps(block, sample),
        "notes" => block.Str("source") == "suite" ? "suite notes" : "test session notes",
        "signature" => Signature(block),
        "spacer" => $"{Points(block.Num("height") ?? 12)} pt",
        "rule" => $"{Points(block.Num("thickness") ?? 0.75)} pt, {Collapse(block.Str("color"))}",
        "pageBreak" => block.Str("orientation") is "portrait" or "landscape" ? $"Starts {block.Str("orientation")} pages" : "Starts a new page",
        "contents" => $"headings to level {(int)(block.Num("levels") ?? 2)}" + (block.Flag("pageNumbers", true) ? ", with page numbers" : ""),
        "findings" => sample is null ? "writes the findings from the results" : sample.FailedCount == 0 ? "all pass wording" : $"{sample.FailedCount} need attention",
        "failedTests" => sample is null ? "a section per failed test" : sample.FailedCount.Plural("section"),
        "sinceLastVisit" => "new fails, recovered tests, follow-ups",
        "verifyQr" => block.Str("content") == "code" ? "verification code" : "link and verification code",
        "documentTable" => $"the {block.Str("table") ?? "dose.results"} table",
        "snippet" => Snippet(block.Str("snippet")) is { Length: > 0 } name ? name : "no shared text chosen",
        "pageData" => PageData(block),
        "dataChart" => DataChart(block),
        "coverPage" => CoverPage(block),
        _ => string.Empty,
    };

    private static string InfoPanel(ReportBlock block)
    {
        var rows = block.Rows("rows").Count.Plural("row");
        var title = Collapse(block.Str("title"));
        return title.Length == 0 ? rows : $"{title}, {rows}";
    }

    private static string ResultBadge(ReportBlock block, SampleFacts? sample)
    {
        var showCounts = block.Flag("showCounts");
        if (sample is null) return showCounts ? "overall result, with counts" : "overall result";
        var result = Collapse(sample.ResultText);
        var text = result.Length == 0 ? "no result yet" : result;
        return showCounts ? $"{text}, {sample.TestCount} tests, {sample.FailedCount} failed" : text;
    }

    private static string SummaryTable(ReportBlock block, SampleFacts? sample)
    {
        if (sample is null)
        {
            var columns = block.Strings("columns");
            return columns.Count == 0 ? "no columns chosen" : $"columns: {string.Join(", ", columns)}";
        }

        var filter = block.Str("filter") ?? "all";
        if (filter == "failed") return $"{sample.FailedCount} failed of {sample.TestCount} tests";
        if (filter == "section")
        {
            var section = Collapse(block.Str("section"));
            return section.Length == 0 ? "one section" : $"section {section}";
        }

        return $"{sample.TestCount} tests, {sample.FailedCount} failed";
    }

    private static string Readings(ReportBlock block, SampleFacts? sample)
    {
        var names = block.Strings("sections").Select(Collapse).Where(n => n.Length > 0).ToList();
        if (names.Count == 0 && Collapse(block.Str("sections")) is { Length: > 0 } single) names.Add(single);
        var scope = names.Count == 0 ? "all tests" : string.Join(", ", names);
        return sample is null ? scope : $"{scope}, {sample.ReadingCount.Plural("reading")}";
    }

    private static string Formula(ReportBlock block)
    {
        var test = Collapse(block.Str("testId"));
        var work = block.Flag("showWork") ? ", work shown" : string.Empty;
        return (test.Length == 0 ? "no test chosen" : test) + work;
    }

    private static string Chart(ReportBlock block)
    {
        var sessions = $"last {(int)(block.Num("sessions") ?? 10)} test sessions";
        if (block.Str("kind") == "passRate") return $"pass rate, {sessions}";
        var test = Collapse(block.Str("testId"));
        return (test.Length == 0 ? "history" : $"{test} history") + $", {sessions}";
    }

    private static string PageData(ReportBlock block)
    {
        var page = Collapse(block.Str("page"));
        var table = Collapse(block.Str("table"));
        if (page.Length == 0 || table.Length == 0) return "no table chosen";
        return $"{page}.{table}, {block.Strings("columns").Count.Plural("column")}";
    }

    private static string DataChart(ReportBlock block)
    {
        var kind = block.Str("kind") switch
        {
            "line" => "line chart",
            "bar" => "bar chart",
            "numberLine" => "number line",
            "gauge" => "gauge",
            _ => "scatter chart"
        };
        return $"{kind}, {block.Strings("series").Count.Plural("series", "series")}";
    }

    private static string CoverPage(ReportBlock block)
    {
        var title = Snippet(block.Str("title"));
        return title == "no text yet" ? "own page before the report" : title;
    }

    private static string KeyImages(ReportBlock block, SampleFacts? sample)
    {
        var perRow = $"{(int)(block.Num("perRow") ?? 2)} per row";
        return sample is null ? perRow : $"{sample.KeyImageCount.Plural("image")}, {perRow}";
    }

    private static string FollowUps(ReportBlock block, SampleFacts? sample)
    {
        var all = block.Str("filter") == "all";
        if (sample is null) return all ? "all follow-ups" : "open follow-ups";
        return all
            ? sample.FollowUpCount.Plural("follow-up")
            : sample.OpenFollowUpCount.Plural("open follow-up");
    }

    private static string Signature(ReportBlock block)
    {
        var lines = block.Strings("lines").Count.Plural("line");
        return block.Flag("showSigned", true) ? $"{lines}, signature when signed" : lines;
    }

    private static string Snippet(string? text)
    {
        var clean = Collapse(text);
        if (clean.Length == 0) return "no text yet";
        return clean.Length <= MaxTextLength ? clean : clean.Substring(0, MaxTextLength - 1).TrimEnd() + Ellipsis;
    }

    private static string ImageName(string? path)
    {
        var clean = Collapse(path);
        if (clean.Length == 0) return "no image chosen";
        return clean.Split('/', '\\').LastOrDefault(p => p.Length > 0) ?? "no image chosen";
    }

    private static string Points(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Collapse(string? text) =>
        string.IsNullOrEmpty(text) ? string.Empty : Regex.Replace(text, @"\s+", " ").Trim();

    private static string Finish(string line)
    {
        var clean = Collapse(line);
        return clean.Length <= MaxLength ? clean : clean.Substring(0, MaxLength - 1).TrimEnd() + Ellipsis;
    }
}
