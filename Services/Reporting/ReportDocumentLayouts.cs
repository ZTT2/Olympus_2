using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Reporting;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// RPT.18: the built-in layouts of the template kinds, close copies of the built-in dose report and annual summary PDFs. A new
/// template of a kind starts from its layout ("Start from Standard"); the PDF itself stays the built-in one until a template of the
/// kind is published.
/// </summary>
public static class ReportDocumentLayouts
{
    /// <summary>The built-in layout of a template kind; an empty layout for any other scope. A new copy each call.</summary>
    public static ReportLayout For(string? scope) => Numbered(ReportKinds.Of(scope) switch
    {
        ReportKinds.DoseReport => DoseReport(),
        ReportKinds.AnnualSummary => AnnualSummary(),
        _ => new ReportLayout()
    });

    /// <summary>Gives the blocks the ids a layout uses (b1, b2 and so on, header first, then body, then footer).</summary>
    private static ReportLayout Numbered(ReportLayout layout)
    {
        var n = 0;
        foreach (var block in layout.Header.Concat(layout.Body).Concat(layout.Footer)) block.Id = "b" + (++n).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return layout;
    }

    private static ReportLayout DoseReport() => new()
    {
        Page = new PageSettings { Size = "Letter", Orientation = "portrait", Margins = 43.2, Font = "Lato", BaseSize = 9 },
        Header =
        {
            Block("letterhead", "d-letterhead"),
            Kicker("d-kicker", "PATIENT DOSIMETRY REPORT · CONFIDENTIAL"),
            Text("d-title", "{dose.title}", ("size", 13), ("semibold", true)),
            Text("d-site", "{dose.site}", ("color", "muted")),
            Block("rule", "d-header-rule")
        },
        Body =
        {
            Table("d-facts", "dose.facts", "", "facts"),
            Table("d-results", "dose.results", "Results", "emphasis"),
            Table("d-inputs", "dose.inputs", "Values used", "list", hide: true),
            Table("d-steps", "dose.steps", "Calculation", "list", hide: true),
            Table("d-reference", "dose.reference", "", "note", hide: true),
            Table("d-skin", "dose.skinDoseMap", "Skin dose map (estimate)", "list", hide: true),
            Table("d-recalculation", "dose.recalculation", "", "note", hide: true),
            Table("d-plan", "dose.followUpPlan", "Follow-up plan", "list", hide: true),
            Table("d-notes", "dose.notes", "Notes", "list", hide: true),
            Text("d-physicist", "Medical physicist: {dose.physicist}", ("size", 8), ("color", "muted")),
            Text("d-uncertainty", "These are estimates from the values shown. The uncertainty of patient dose estimates is typically 20–50 %.",
                ("size", 7.5), ("color", "muted"))
        },
        Footer = Footer("d", "{now}")
    };

    private static ReportLayout AnnualSummary() => new()
    {
        Page = new PageSettings { Size = "Letter", Orientation = "landscape", Margins = 36, Font = "Lato", BaseSize = 8.5 },
        Header =
        {
            Block("letterhead", "a-letterhead"),
            Kicker("a-kicker", "ANNUAL SITE SUMMARY"),
            Text("a-site", "{annual.site}", ("size", 14), ("semibold", true)),
            Text("a-period", "{annual.period} · {annual.range} · Due states as of {annual.asOf}", ("color", "muted")),
            Block("rule", "a-header-rule")
        },
        Body =
        {
            Table("a-summary", "annual.summary", "Summary", "tiles"),
            Table("a-units", "annual.units", "Units", "table"),
            Table("a-sessions", "annual.sessions", "Test sessions in the period ({annual.sessionCount})", "table")
        },
        Footer = Footer("a", "{annual.generated}")
    };

    private static List<ReportBlock> Footer(string prefix, string generated) =>
    [
        Block("rule", prefix + "-footer-rule"),
        Text(prefix + "-footer", $"Generated {generated} by Olympus · Page {{page.number}} / {{page.count}}", ("size", 7), ("color", "muted"))
    ];

    private static ReportBlock Kicker(string id, string text) =>
        Text(id, text, ("size", 7.5), ("semibold", true), ("color", "muted"), ("letterSpacing", 0.08));

    private static ReportBlock Text(string id, string text, params (string Name, object Value)[] props)
    {
        var block = Block("text", id);
        block.Props["text"] = text;
        foreach (var (name, value) in props)
            block.Props[name] = value switch
            {
                bool b => JsonValue.Create(b),
                int i => JsonValue.Create((double)i),
                double d => JsonValue.Create(d),
                _ => JsonValue.Create(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture))
            };
        return block;
    }

    private static ReportBlock Table(string id, string table, string title, string style, bool hide = false)
    {
        var block = Block("documentTable", id);
        block.Props["table"] = table;
        block.Props["title"] = title;
        block.Props["style"] = style;
        block.Props["hideWhenEmpty"] = hide;
        return block;
    }

    private static ReportBlock Block(string type, string id) => new() { Type = type, Id = id };
}
