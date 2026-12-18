using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Reporting;

/// <summary>The block catalogue entries (spec §3.1): one description per block type, in table order.</summary>
public static partial class BlockCatalogue
{
    static partial void AddEntries(List<BlockDescription> entries)
    {
        const BlockPlacement BodyColumn = BlockPlacement.Body | BlockPlacement.Column;
        const BlockPlacement Everywhere = BlockPlacement.Header | BlockPlacement.Footer | BlockPlacement.Body | BlockPlacement.Column;

        static JsonNode? Str(string? value) => value is null ? null : JsonValue.Create(value);
        static JsonNode Num(double value) => JsonValue.Create(value)!;
        static JsonNode Int(int value) => JsonValue.Create(value)!;
        static JsonNode Bool(bool value) => JsonValue.Create(value)!;
        static JsonNode Strings(params string[] values) =>
            new JsonArray(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());
        static JsonNode Numbers(params double[] values) =>
            new JsonArray(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());
        static JsonNode Empty() => new JsonArray();
        static PropertyDescription Prop(string name, string label, PropertyKind kind, JsonNode? def,
            double? min = null, double? max = null, string[]? choices = null) =>
            new(name, label, kind, def, min, max, choices);
        // A block in the header or footer that is left off the first page of the body (a cover page is not counted).
        static PropertyDescription SkipFirstPage() => Prop("skipFirstPage", "Skip on first page", PropertyKind.Boolean, Bool(false));

        entries.Add(new BlockDescription("text", "Text", "type", Everywhere,
        [
            Prop("text", "Text", PropertyKind.TokenText, Str("")),
            Prop("style", "Style", PropertyKind.Choice, Str("body"),
                choices: ["body", "title", "subtitle", "caption", "small"]),
            Prop("align", "Align", PropertyKind.Choice, Str("left"), choices: ["left", "center", "right"]),
            Prop("size", "Size", PropertyKind.Number, null, min: 6, max: 36),
            Prop("semibold", "Semi-bold", PropertyKind.Boolean, Bool(false)),
            Prop("letterSpacing", "Letter spacing", PropertyKind.Number, null, min: 0, max: 0.2),
            Prop("color", "Color", PropertyKind.Choice, Str("ink"), choices: ["ink", "accent", "muted"]),
            Prop("italic", "Italic", PropertyKind.Boolean, Bool(false)),
            SkipFirstPage(),
        ]));

        entries.Add(new BlockDescription("heading", "Heading", "letter-h", Everywhere,
        [
            Prop("text", "Text", PropertyKind.TokenText, Str("")),
            Prop("level", "Level", PropertyKind.Integer, Int(2), min: 1, max: 3),
            Prop("color", "Color", PropertyKind.Choice, Str("ink"), choices: ["ink", "accent"]),
            Prop("rule", "Rule under it", PropertyKind.Boolean, Bool(true)),
            SkipFirstPage(),
        ]));

        entries.Add(new BlockDescription("image", "Image", "image", Everywhere,
        [
            Prop("image", "Image", PropertyKind.ImagePath, null),
            Prop("width", "Width", PropertyKind.Number, null),
            Prop("align", "Align", PropertyKind.Choice, Str("left"), choices: ["left", "center", "right"]),
            Prop("caption", "Caption", PropertyKind.TokenText, Str("")),
            SkipFirstPage(),
        ]));

        entries.Add(new BlockDescription("columns", "Columns", "columns-2", Everywhere,
        [
            Prop("widths", "Widths", PropertyKind.Widths, Numbers(1, 1)),
            SkipFirstPage(),
        ]));

        entries.Add(new BlockDescription("letterhead", "Letterhead", "building", Everywhere, [SkipFirstPage()]));

        entries.Add(new BlockDescription("infoPanel", "Info Panel", "info", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.Text, Str("")),
            Prop("rows", "Rows", PropertyKind.InfoRows, Empty()),
            Prop("style", "Style", PropertyKind.Choice, Str("panel"), choices: ["panel", "grid"]),
        ]));

        entries.Add(new BlockDescription("instruments", "Instruments", "wrench", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.Text, Str("Test equipment")),
            Prop("hideWhenEmpty", "Hide when empty", PropertyKind.Boolean, Bool(true)),
            Prop("style", "Style", PropertyKind.Choice, Str("list"), choices: ["list", "grid"]),
        ]));

        entries.Add(new BlockDescription("resultBadge", "Result Badge", "badge-check", BodyColumn,
        [
            Prop("showCounts", "Show counts", PropertyKind.Boolean, Bool(false)),
        ]));

        entries.Add(new BlockDescription("summaryTable", "Summary Table", "table", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.Text, Str("Summary of results")),
            Prop("columns", "Columns", PropertyKind.OrderedChoices,
                Strings("number", "test", "section", "result", "limits", "status"),
                choices: ["number", "test", "section", "result", "limits", "status", "verdicts", "previous", "change", "notes"]),
            Prop("filter", "Filter", PropertyKind.Choice, Str("all"), choices: ["all", "failed", "section"]),
            Prop("section", "Section", PropertyKind.Section, null),
            Prop("groupBySection", "Group by section", PropertyKind.Boolean, Bool(false)),
            Prop("testColor", "Test name color", PropertyKind.Choice, Str("ink"), choices: ["ink", "accent"]),
            Prop("style", "Style", PropertyKind.Choice, Str("standard"), choices: ["standard", "practice"]),
            Prop("headers", "Column headers", PropertyKind.TextList, Empty()),
            Prop("statusColor", "Color the status", PropertyKind.Boolean, Bool(true)),
            Prop("notPerformedText", "Not performed prints as", PropertyKind.Text, Str("")),
            Prop("indent", "Indented tests (ids)", PropertyKind.TextList, Empty()),
            Prop("compact", "Compact rows (practice style)", PropertyKind.Boolean, Bool(false)),
            Prop("previousYear", "Name the previous column by its year", PropertyKind.Boolean, Bool(false)),
        ]));

        entries.Add(new BlockDescription("readings", "Readings", "list-checks", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.Text, Str("Readings")),
            Prop("sections", "Sections", PropertyKind.Section, null),
            Prop("groupBySection", "Group by section", PropertyKind.Boolean, Bool(false)),
            Prop("showTargets", "Show targets", PropertyKind.Boolean, Bool(true)),
            Prop("showCriteria", "Show criteria", PropertyKind.Boolean, Bool(true)),
            Prop("showNotes", "Show notes", PropertyKind.Boolean, Bool(true)),
            Prop("showFormula", "Show formula", PropertyKind.Boolean, Bool(false)),
            Prop("showWork", "Show work", PropertyKind.Boolean, Bool(false)),
            Prop("showStepImages", "Show step images", PropertyKind.Boolean, Bool(false)),
            Prop("skipNotPerformed", "Skip not performed", PropertyKind.Boolean, Bool(false)),
            Prop("showPages", "Show input pages", PropertyKind.Boolean, Bool(true)),
            Prop("showPrevious", "Show the previous visit's readings", PropertyKind.Boolean, Bool(false)),
        ]));

        entries.Add(new BlockDescription("formula", "Formula", "sigma", BodyColumn,
        [
            Prop("testId", "Test", PropertyKind.TestId, null),
            Prop("showWork", "Show work", PropertyKind.Boolean, Bool(false)),
        ]));

        entries.Add(new BlockDescription("chart", "Chart", "chart-line", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.Text, Str("")),
            Prop("kind", "Kind", PropertyKind.Choice, Str("history"), choices: ["history", "passRate"]),
            Prop("testId", "Test", PropertyKind.TestId, null),
            Prop("sessions", "Test sessions", PropertyKind.Integer, Int(10), min: 2, max: 30),
            Prop("height", "Height", PropertyKind.Number, Num(160), min: 40),
        ]));

        entries.Add(new BlockDescription("keyImages", "Key Images", "images", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.Text, Str("Images")),
            Prop("perRow", "Per row", PropertyKind.Integer, Int(2), min: 1, max: 3),
            Prop("showCaptions", "Show captions", PropertyKind.Boolean, Bool(true)),
            Prop("hideWhenEmpty", "Hide when empty", PropertyKind.Boolean, Bool(true)),
        ]));

        entries.Add(new BlockDescription("followUps", "Follow-Ups", "flag", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.Text, Str("Follow-ups")),
            Prop("filter", "Filter", PropertyKind.Choice, Str("open"), choices: ["open", "all"]),
            Prop("hideWhenEmpty", "Hide when empty", PropertyKind.Boolean, Bool(true)),
        ]));

        entries.Add(new BlockDescription("notes", "Notes", "sticky-note", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.Text, Str("Notes")),
            Prop("source", "Source", PropertyKind.Choice, Str("session"), choices: ["session", "suite", "page"]),
            Prop("pageItem", "Page item (page.cell or page.table.column)", PropertyKind.Text, Str("")),
            Prop("hideWhenEmpty", "Hide when empty", PropertyKind.Boolean, Bool(true)),
            Prop("style", "Style", PropertyKind.Choice, Str("standard"), choices: ["standard", "practice"]),
        ]));

        entries.Add(new BlockDescription("signature", "Signature", "pen-line", BodyColumn,
        [
            Prop("lines", "Lines", PropertyKind.TokenTextList,
                Strings("Medical physicist[[: {session.physicist}]]", "Date")),
            Prop("showSigned", "Show signed", PropertyKind.Boolean, Bool(true)),
            Prop("style", "Style", PropertyKind.Choice, Str("standard"), choices: ["standard", "practice"]),
        ]));

        entries.Add(new BlockDescription("spacer", "Spacer", "move-vertical", Everywhere,
        [
            Prop("height", "Height", PropertyKind.Number, Num(12), min: 0),
            SkipFirstPage(),
        ]));

        entries.Add(new BlockDescription("rule", "Rule", "minus", Everywhere,
        [
            Prop("thickness", "Thickness", PropertyKind.Number, Num(0.75), min: 0.25),
            Prop("color", "Color", PropertyKind.Choice, Str("muted"), choices: ["muted", "accent", "ink"]),
            Prop("width", "Width", PropertyKind.Number, Num(1), min: 0, max: 1),
            Prop("align", "Align", PropertyKind.Choice, Str("left"), choices: ["left", "center", "right"]),
            SkipFirstPage(),
        ]));

        entries.Add(new BlockDescription("pageBreak", "Page Break", "scissors", BlockPlacement.Body,
        [
            Prop("orientation", "Pages after it", PropertyKind.Choice, Str("same"), choices: ["same", "portrait", "landscape"]),
        ]));

        entries.Add(new BlockDescription("pageData", "Page Data Table", "table-2", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.TokenText, Str("")),
            Prop("page", "Input page", PropertyKind.Text, Str("")),
            Prop("table", "Table", PropertyKind.Text, Str("")),
            Prop("columns", "Columns", PropertyKind.TextList, Empty()),
            Prop("group", "Column groups", PropertyKind.TextList, Empty()),
            Prop("cells", "Page cells (instead of a table)", PropertyKind.TextList, Empty()),
            Prop("cellLayout", "Page cell layout", PropertyKind.Choice, Str("row"), choices: ["row", "column"]),
            Prop("labelHeader", "Label header (column layout)", PropertyKind.Text, Str("Item")),
            Prop("valueHeader", "Value header (column layout)", PropertyKind.Text, Str("Value")),
            Prop("skipUnusedRows", "Skip unused rows", PropertyKind.Boolean, Bool(true)),
            Prop("shadeBlanks", "Shade blank cells", PropertyKind.Boolean, Bool(true)),
            Prop("decimals", "Decimals", PropertyKind.Integer, null, min: 0, max: 6),
            Prop("readingDecimals", "Print readings at their decimals", PropertyKind.Boolean, Bool(false)),
            Prop("transpose", "Turn the table (rows become columns)", PropertyKind.Boolean, Bool(false)),
            Prop("row", "Only this row", PropertyKind.Integer, null, min: 1, max: 999),
            Prop("hideWhenEmpty", "Hide when there is nothing to print", PropertyKind.Boolean, Bool(false)),
            Prop("hideColumnWhen", "Hide a column when (column id | condition)", PropertyKind.TextList, Empty()),
            Prop("hideBlankColumns", "Hide these columns when blank or N/A", PropertyKind.TextList, Empty()),
            Prop("mergeRepeated", "Merge repeated values in columns", PropertyKind.TextList, Empty()),
            Prop("mergeBlanks", "Merge blank cells into the one above, in columns", PropertyKind.TextList, Empty()),
        ]));

        entries.Add(new BlockDescription("dataChart", "Data Chart", "chart-scatter", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.TokenText, Str("")),
            Prop("kind", "Kind", PropertyKind.Choice, Str("scatter"), choices: ["scatter", "line", "bar", "numberLine", "gauge"]),
            Prop("height", "Height", PropertyKind.Number, Num(160), min: 40, max: 600),
            Prop("xLabel", "X axis label", PropertyKind.Text, Str("")),
            Prop("yLabel", "Y axis label", PropertyKind.Text, Str("")),
            Prop("yMin", "Y minimum", PropertyKind.Number, null),
            Prop("yMax", "Y maximum", PropertyKind.Number, null),
            Prop("series", "Series", PropertyKind.TextList, Empty()),
            Prop("lines", "Reference lines", PropertyKind.TextList, Empty()),
            Prop("grouped", "Group bars by category", PropertyKind.Boolean, Bool(false)),
            Prop("categories", "Category labels", PropertyKind.TextList, Empty()),
        ]));

        entries.Add(new BlockDescription("coverPage", "Cover Page", "book-open", BlockPlacement.Body,
        [
            Prop("title", "Title", PropertyKind.TokenText, Str("")),
            Prop("subtitle", "Subtitle", PropertyKind.TokenText, Str("")),
            Prop("lines", "Lines above the title", PropertyKind.TokenTextList, Empty()),
            Prop("performedBy", "Performed by", PropertyKind.TokenTextList, Empty()),
            Prop("date", "Date", PropertyKind.TokenText, Str("")),
            Prop("bandColor", "Band color", PropertyKind.Text, Str("")),
            Prop("image", "Band picture", PropertyKind.ImagePath, null),
            Prop("logo", "Logo", PropertyKind.ImagePath, null),
            Prop("footer", "Footer", PropertyKind.TokenText, Str("")),
            Prop("background", "Page artwork", PropertyKind.ImagePath, null),
            Prop("copyright", "Line under the band", PropertyKind.TokenText, Str("")),
            Prop("useSiteLogo", "Use the site's picture as the logo", PropertyKind.Boolean, Bool(false)),
        ]));

        entries.Add(new BlockDescription("contents", "Contents", "list-ordered", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.Text, Str("Contents")),
            Prop("levels", "Heading levels", PropertyKind.Integer, Int(2), min: 1, max: 3),
            Prop("pageNumbers", "Page numbers", PropertyKind.Boolean, Bool(true)),
            Prop("hideWhenEmpty", "Hide when empty", PropertyKind.Boolean, Bool(true)),
        ]));

        entries.Add(new BlockDescription("findings", "Findings Narrative", "message-square-text", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.Text, Str("")),
            Prop("allPass", "When every test passes", PropertyKind.TokenText,
                Str("All {findings.testCount} tests meet their criteria.")),
            Prop("someFail", "When tests need attention", PropertyKind.TokenText,
                Str("{findings.attentionCount} of {findings.testCount} tests need attention.[[ The largest change since the last visit is {findings.worstName} ({findings.worstChange}).]]")),
            Prop("extra", "Then always", PropertyKind.TokenText, Str("")),
            Prop("style", "Style", PropertyKind.Choice, Str("callout"), choices: ["callout", "body"]),
        ]));

        entries.Add(new BlockDescription("failedTests", "Failed Test Sections", "list-x", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.Text, Str("Tests that need attention")),
            Prop("include", "Tests", PropertyKind.Choice, Str("failed"), choices: ["failed", "failedAndNearLimit"]),
            Prop("showFinding", "Show the finding", PropertyKind.Boolean, Bool(true)),
            Prop("showRecommendation", "Show the recommendation", PropertyKind.Boolean, Bool(true)),
            Prop("showStandardText", "Show the standard finding text", PropertyKind.Boolean, Bool(false)),
            Prop("showFollowUp", "Show the follow-up", PropertyKind.Boolean, Bool(true)),
            Prop("hideWhenEmpty", "Hide when empty", PropertyKind.Boolean, Bool(true)),
        ]));

        entries.Add(new BlockDescription("sinceLastVisit", "Since Last Visit", "calendar-clock", BodyColumn,
        [
            Prop("title", "Title", PropertyKind.TokenText, Str("Since the last visit[[ ({previous.date})]]")),
            Prop("showLists", "List the tests", PropertyKind.Boolean, Bool(true)),
            Prop("hideWhenEmpty", "Hide when there was no earlier visit", PropertyKind.Boolean, Bool(true)),
        ]));

        entries.Add(new BlockDescription("verifyQr", "Verification QR", "qr-code", Everywhere,
        [
            Prop("content", "QR code holds", PropertyKind.Choice, Str("link"), choices: ["link", "code"]),
            Prop("size", "Size", PropertyKind.Number, Num(64), min: 36, max: 160),
            Prop("caption", "Caption", PropertyKind.TokenText, Str("Verification code {report.verificationCode}")),
            Prop("align", "Align", PropertyKind.Choice, Str("right"), choices: ["left", "center", "right"]),
            SkipFirstPage(),
        ]));

        // RPT.18: a table of a dose report or annual summary (templates of a template kind only).
        entries.Add(new BlockDescription("documentTable", "Document Table", "sheet", BodyColumn,
        [
            Prop("table", "Table", PropertyKind.Choice, Str("dose.results"), choices: ReportKinds.TableNames.ToArray()),
            Prop("title", "Title", PropertyKind.Text, Str("")),
            Prop("style", "Style", PropertyKind.Choice, Str("table"), choices: ["table", "facts", "list", "emphasis", "tiles", "note"]),
            Prop("hideWhenEmpty", "Hide when empty", PropertyKind.Boolean, Bool(false)),
        ]));

        entries.Add(new BlockDescription("snippet", "Shared Text", "text-quote", Everywhere,
        [
            Prop("snippet", "Shared text", PropertyKind.Snippet, null),
            Prop(ReportSnippets.FrozenTextProperty, FrozenTextLabel, PropertyKind.TokenText, Str("")),
            Prop("style", "Style", PropertyKind.Choice, Str("body"), choices: ["body", "caption", "small"]),
            SkipFirstPage(),
        ]));
    }
}
