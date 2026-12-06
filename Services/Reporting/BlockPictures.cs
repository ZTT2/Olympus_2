using System;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Reporting.Blocks;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Reporting;

/// <summary>A drawn block picture: PNG bytes and the block's size on paper, in points.</summary>
public sealed record BlockPicture(byte[] Png, double WidthPoints, double HeightPoints);

/// <summary>
/// Draws one block of a test report template to a picture with the real renderer (D289): the block's own
/// <see cref="IBlockRenderer"/>, through <see cref="ReportRenderer"/>'s block drawing, on a page as wide as the block is in
/// the report and as tall as the block needs (or a fixed height for a block that fills its space, such as a cover page). The
/// report designer's canvas shows these pictures, so what it shows is what the PDF prints. Thread-safe.
/// </summary>
public static class BlockPictures
{
    /// <summary>The tallest picture drawn, in points (a very long readings table is cut there).</summary>
    public const double MaxHeightPoints = 14400;

    /// <summary>
    /// Draws <paramref name="block"/> <paramref name="widthPoints"/> wide with the context (its <see cref="ReportContext.Layout"/>
    /// and <see cref="ReportContext.Options"/> set by the caller) at <paramref name="dpi"/>. <paramref name="heightPoints"/> fixes the
    /// page height (a cover page; a sole block in a columns cell, which stretches to the row); null lets the block decide.
    /// Throws when the block cannot be drawn.
    /// </summary>
    internal static BlockPicture Draw(ReportBlock block, ReportContext context, ReportRenderer.PictureRegion region,
        double widthPoints, double? heightPoints, double dpi)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(context);
        var width = (float)Math.Max(widthPoints, 10);
        var settings = context.Layout.Page;
        var document = Document.Create(doc => doc.Page(page =>
        {
            if (heightPoints is { } h) page.Size(width, (float)Math.Clamp(h, 4, MaxHeightPoints), Unit.Point);
            else page.ContinuousSize(width, Unit.Point);
            ReportRenderer.ConfigurePicturePage(page, settings);
            page.Content().Element(c => ReportRenderer.ComposePicture(c, block, context));
        }));

        var images = ReportRenderer.InPictureState(region, () => document.GenerateImages(new ImageGenerationSettings
        {
            ImageFormat = ImageFormat.Png,
            RasterDpi = (int)Math.Clamp(Math.Round(dpi), 36, 600)
        }).ToList());
        if (images.Count == 0) throw new InvalidOperationException("The block drew no picture.");

        var png = images[0];
        var pixelHeight = PngHeight(png);
        var height = heightPoints ?? (pixelHeight > 0 ? pixelHeight * 72.0 / Math.Clamp(Math.Round(dpi), 36, 600) : 0);
        return new BlockPicture(png, width, height);
    }

    /// <summary>The height in pixels written in a PNG's header, or 0 when the bytes are not a PNG.</summary>
    internal static int PngHeight(byte[] png) =>
        png.Length >= 24 && png[1] == (byte)'P' && png[2] == (byte)'N' && png[3] == (byte)'G'
            ? (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23]
            : 0;

    /// <summary>The width in pixels written in a PNG's header, or 0 when the bytes are not a PNG.</summary>
    internal static int PngWidth(byte[] png) =>
        png.Length >= 24 && png[1] == (byte)'P' && png[2] == (byte)'N' && png[3] == (byte)'G'
            ? (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19]
            : 0;

    /// <summary>
    /// The width a block has on the page, in points: the page body's width for a header, body or footer block, or the paper's
    /// width for a cover page (which has no margin).
    /// </summary>
    public static double RegionWidth(PageSettings page, bool cover) =>
        cover ? ReportStyle.PaperSize(page).Width : ReportStyle.ContentSize(page).Width;

    /// <summary>
    /// The widths of a columns block's cells in points, for a row <paramref name="rowWidth"/> points wide: the row less the
    /// 12-point gaps between cells, shared out by the block's relative widths (1 for a missing or non-positive width).
    /// </summary>
    public static double[] CellWidths(ReportBlock columns, double rowWidth)
    {
        var count = columns.Children?.Count ?? 0;
        if (count == 0) return Array.Empty<double>();
        var weights = new double[count];
        var widths = columns.Props["widths"] as System.Text.Json.Nodes.JsonArray;
        for (var i = 0; i < count; i++)
        {
            double w = 1;
            try
            {
                if (widths is not null && i < widths.Count && widths[i] is System.Text.Json.Nodes.JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number
                    && double.TryParse(v.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && d > 0 && double.IsFinite(d)) w = d;
            }
            catch (Exception)
            {
                w = 1;
            }
            weights[i] = w;
        }
        var room = Math.Max(rowWidth - ColumnGap * (count - 1), count);
        var total = weights.Sum();
        return weights.Select(w => room * w / total).ToArray();
    }

    /// <summary>The gap between two cells of a columns block, in points (as the renderer draws it).</summary>
    public const double ColumnGap = 12;
}
