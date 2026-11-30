using System;
using System.Collections.Generic;
using System.IO;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SkiaSharp;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>The fixed report colours and the section and table helpers shared by the block renderers of a test report.</summary>
internal static class ReportStyle
{
    public const string Ink = "#111113";
    public const string Muted = "#5F5F66";
    public const string Rule = "#D4D4D8";
    public const string Fill = "#F4F4F5";
    public const string HeaderFill = "#E4E4E7";
    public const string FailColor = "#B42318";
    public const string PassColor = "#1E7B4B";

    /// <summary>The colour of a result status: green for Pass, red for Fail, muted for anything else.</summary>
    public static string StatusColor(string? status) => status switch
    {
        TestStatus.Pass => PassColor,
        TestStatus.Fail => FailColor,
        _ => Muted
    };

    /// <summary>A section: its title in small capitals above the body, as the test report prints each section.</summary>
    public static void Section(IContainer container, string title, Action<IContainer> body)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text(title.ToUpperInvariant()).FontSize(8).SemiBold().FontColor(Muted).LetterSpacing(0.06f);
            col.Item().Element(body);
        });
    }

    /// <summary>The height a picture of this shape is capped at on the page: the page's content height less 60 points.</summary>
    public static double PageCapHeight(ReportContext context) => Math.Max(ContentSize(context.Layout.Page).Height - 60, 60);

    /// <summary>The paper of a template's page settings: A4 or Letter, turned for landscape.</summary>
    public static PageSize PaperSize(PageSettings page)
    {
        var size = string.Equals(page.Size, "A4", StringComparison.OrdinalIgnoreCase) ? PageSizes.A4 : PageSizes.Letter;
        return string.Equals(page.Orientation, "landscape", StringComparison.OrdinalIgnoreCase) ? size.Landscape() : size;
    }

    /// <summary>The margin the designer allows (<see cref="PropertyRules.MinMargins"/> to <see cref="PropertyRules.MaxMargins"/>); 36 points when the setting is not a number.</summary>
    public static double ClampedMargin(PageSettings page) =>
        double.IsNaN(page.Margins) ? 36 : Math.Clamp(page.Margins, PropertyRules.MinMargins, PropertyRules.MaxMargins);

    /// <summary>The width and height of the page body in points: the paper less the clamped margins (at least 50 points each).</summary>
    public static (double Width, double Height) ContentSize(PageSettings page)
    {
        var size = PaperSize(page);
        var margin = ClampedMargin(page);
        return (Math.Max(size.Width - 2 * margin, 50), Math.Max(size.Height - 2 * margin, 50));
    }

    /// <summary>
    /// Draws a picture <paramref name="percent"/> percent of the page's content width (or <paramref name="fixedWidth"/> points wide), at most
    /// <paramref name="maxHeight"/> points high. The picture's height is estimated first and the block moves to the next page
    /// when it does not fit, so a picture is never shrunk to the little room left on a page. Unreadable bytes throw.
    /// </summary>
    public static void PictureBox(IContainer container, byte[] png, ReportContext context, double percent, double maxHeight, double? fixedWidth = null)
    {
        using var stream = new MemoryStream(png);
        using var codec = SKCodec.Create(stream) ?? throw new InvalidOperationException("The picture could not be read.");
        var ratio = codec.Info.Height > 0 ? (double)codec.Info.Width / codec.Info.Height : 1;
        var content = ContentSize(context.Layout.Page);

        if (fixedWidth is { } fixedPoints && fixedPoints > 0)
        {
            var width = Math.Min(fixedPoints, content.Width);
            var estimate = Math.Min(width / ratio, maxHeight);
            container.EnsureSpace((float)estimate).Width((float)width).Image(png).FitWidth();
            return;
        }

        var share = Math.Clamp(percent, 1, 100);
        var height = Math.Min(content.Width * share / 100 / ratio, maxHeight);
        container.EnsureSpace((float)height).Row(row =>
        {
            row.RelativeItem((float)share).MaxHeight((float)maxHeight).Image(png).FitArea();
            if (share < 100) row.RelativeItem((float)(100 - share));
        });
    }

    /// <summary>The grey of the label cells of a grid (and of a blank page data cell), as the practice's own sheets have it.</summary>
    public const string GridLabelFill = "#D9D9D9";

    /// <summary>The text size of a grid.</summary>
    public const float GridTextSize = 8.5f;

    /// <summary>
    /// Label and value rows as the practice prints its summary page: a grey label cell (label centred) next to a plain value
    /// cell, 1 pt white gaps between rows, no padding or background around them. Two grids one under the other read as one.
    /// </summary>
    public static void Grid(IContainer container, IEnumerable<(string Label, string Value)> rows, float labelWidth = 95)
    {
        container.Column(col =>
        {
            col.Spacing(1);
            foreach (var (label, value) in rows)
                col.Item().Row(row =>
                {
                    row.ConstantItem(labelWidth).Background(GridLabelFill).PaddingVertical(2).PaddingHorizontal(4)
                        .AlignCenter().Text(label).FontSize(GridTextSize);
                    row.RelativeItem().PaddingVertical(2).PaddingHorizontal(6).Text(value).FontSize(GridTextSize);
                });
        });
    }

    /// <summary>A table header cell.</summary>
    public static IContainer HeaderCell(IContainer container) => container.Background(HeaderFill).PaddingVertical(4).PaddingHorizontal(5);

    /// <summary>A table body cell; <paramref name="shade"/> gives the striped background when the template's table stripe is on.</summary>
    /// <remarks>The table's last row has no rule under it.</remarks>
    public static IContainer Cell(TableDescriptor table, bool shade, ReportContext context, bool last = false) =>
        table.Cell().Background(shade && context.Layout.Styles.TableStripe ? Fill : Colors.White)
            .BorderBottom(last ? 0 : 0.5f).BorderColor(Rule).PaddingVertical(4).PaddingHorizontal(5);
}
