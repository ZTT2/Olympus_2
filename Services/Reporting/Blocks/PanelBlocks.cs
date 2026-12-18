using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>The panel blocks of a test report: the letterhead, the result badge, the info panels and the test equipment table.</summary>
public static class PanelBlocks
{
    /// <summary>The panel block renderers, one per block type.</summary>
    public static IReadOnlyList<IBlockRenderer> All { get; } = new IBlockRenderer[]
    {
        new LetterheadBlock(),
        new ResultBadgeBlock(),
        new InfoPanelBlock(),
        new InstrumentsBlock()
    };
}

/// <summary>The practice letterhead, drawn once on the first page of the report.</summary>
internal sealed class LetterheadBlock : IBlockRenderer
{
    /// <summary>The block type this renderer draws.</summary>
    public string Type => "letterhead";

    /// <summary>Draws the practice letterhead, shown on the first page only.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context) =>
        container.ShowOnce().Element(l => ReportLetterhead.Compose(l, context.Letterhead));
}

/// <summary>The overall result of the test session as a bordered badge, with optional pass and fail counts below it.</summary>
internal sealed class ResultBadgeBlock : IBlockRenderer
{
    /// <summary>The block type this renderer draws.</summary>
    public string Type => "resultBadge";

    /// <summary>Draws the overall result in upper case, and the pass and fail counts when the block asks for them.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var session = context.Session;
        var result = session.OverallResult ?? TestStatus.Incomplete;
        var colour = ReportStyle.StatusColor(result);
        container.AlignRight().AlignMiddle().Column(col =>
        {
            col.Item().Border(1).BorderColor(colour).PaddingVertical(6).PaddingHorizontal(14)
                .Text(result.ToUpperInvariant()).FontSize(12).SemiBold().FontColor(colour);
            // The physicist's call stands with the overall result: it is the physicist's word on whether the unit is safe to use.
            if (session.PhysicistCall is { } call)
                col.Item().PaddingTop(4).AlignRight().Text("Physicist's call: " + call.Text).FontSize(8).SemiBold().FontColor(ReportStyle.Ink);
            if (!block.Flag("showCounts")) return;
            var passes = session.Results.Count(r => r.Status == TestStatus.Pass);
            var fails = session.Results.Count(r => r.Status == TestStatus.Fail);
            col.Item().PaddingTop(4).AlignRight().Text($"{passes} pass · {fails} fail")
                .FontSize(8).FontColor(ReportStyle.Muted);
        });
    }
}

/// <summary>A shaded panel of label and value rows, such as the Equipment and Test panels.</summary>
internal sealed class InfoPanelBlock : IBlockRenderer
{
    /// <summary>The block type this renderer draws.</summary>
    public string Type => "infoPanel";

    /// <summary>Draws the panel title and each row; a value that is empty after the tokens are expanded prints as a dash.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var title = block.Str("title") ?? string.Empty;
        if (block.Str("style") == "grid")
        {
            var rows = block.Rows("rows").Select(row => (RowText(row, "label") ?? string.Empty,
                ReportTokens.Expand(RowText(row, "value") ?? string.Empty, context).Trim())).ToList();
            if (title.Trim().Length == 0) ReportStyle.Grid(container, rows);
            else ReportStyle.Section(container, title, body => ReportStyle.Grid(body, rows));
            return;
        }

        container.Background(ReportStyle.Fill).Padding(10).Column(col =>
        {
            col.Spacing(3);
            col.Item().PaddingBottom(3).Text(title.ToUpperInvariant()).FontSize(7.5f).SemiBold()
                .FontColor(ReportStyle.Muted).LetterSpacing(0.06f);
            foreach (var row in block.Rows("rows"))
            {
                var label = RowText(row, "label") ?? string.Empty;
                var value = ReportTokens.Expand(RowText(row, "value") ?? string.Empty, context);
                col.Item().Row(r =>
                {
                    r.ConstantItem(85).Text(label).FontColor(ReportStyle.Muted);
                    r.RelativeItem().Text(string.IsNullOrWhiteSpace(value) ? "—" : value);
                });
            }
        });
    }

    private static string? RowText(JsonObject row, string name) =>
        row[name] is JsonValue v ? (v.TryGetValue<string>(out var s) ? s : v.ToString()) : null;
}

/// <summary>The test equipment used in the session, with the calibration due date recorded for each.</summary>
internal sealed class InstrumentsBlock : IBlockRenderer
{
    /// <summary>The block type this renderer draws.</summary>
    public string Type => "instruments";

    /// <summary>True when the session used no test equipment.</summary>
    public bool IsEmpty(ReportBlock block, ReportContext context) => context.Session.Instruments.Count == 0;

    /// <summary>Draws the equipment table: instrument, make and model, serial number and calibration due.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var culture = CultureInfo.CurrentCulture;
        if (block.Str("style") == "grid")
        {
            // Make and model beside the serial number, so the grid reads on from an info panel grid placed above it.
            ReportStyle.Grid(container, context.Session.Instruments.Select(i =>
                (string.IsNullOrWhiteSpace(i.MakeModel) ? i.Name : i.MakeModel!, i.SerialNumber ?? "—")));
            return;
        }

        // TST.06: the room conditions print under the table when the test recorded them (the table alone otherwise, as before).
        if (context.Session.RoomConditions is { IsEmpty: false } room)
        {
            ReportStyle.Section(container, block.Str("title") ?? "Test equipment", body => body.Column(col =>
            {
                col.Spacing(4);
                col.Item().Table(t => EquipmentTable(t, context, culture));
                col.Item().Text($"Room conditions: {room.Text}").FontSize(8);
            }));
            return;
        }

        ReportStyle.Section(container, block.Str("title") ?? "Test equipment", body => body.Table(t => EquipmentTable(t, context, culture)));
    }

    private static void EquipmentTable(TableDescriptor t, ReportContext context, CultureInfo culture)
    {
        {
            t.ColumnsDefinition(cols =>
            {
                cols.RelativeColumn(2.2f);
                cols.RelativeColumn(2f);
                cols.RelativeColumn(1.4f);
                cols.RelativeColumn(1.3f);
            });
            t.Header(h =>
            {
                foreach (var heading in new[] { "Instrument", "Make / model", "Serial number", "Calibration due" })
                    h.Cell().Element(ReportStyle.HeaderCell).Text(heading).SemiBold().FontSize(8);
            });

            var i = 0;
            foreach (var instrument in context.Session.Instruments)
            {
                var shade = ++i % 2 == 0;
                var last = i == context.Session.Instruments.Count;
                ReportStyle.Cell(t, shade, context, last).Text(instrument.Name).SemiBold();
                ReportStyle.Cell(t, shade, context, last).Text(instrument.MakeModel ?? "—");
                ReportStyle.Cell(t, shade, context, last).Text(instrument.SerialNumber ?? "—");
                ReportStyle.Cell(t, shade, context, last).Text(instrument.CalibrationDue?.ToString("d", culture) ?? "Not recorded");
            }
        }
    }
}
