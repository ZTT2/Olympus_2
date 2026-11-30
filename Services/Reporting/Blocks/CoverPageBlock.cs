using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Reporting;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>
/// A full-page cover as the practice prints it: a full-bleed colour band over the top 70% of the page holding, in white, the
/// facility lines, the title with a short bar under it, the subtitle, a "Performed by" label with a rule, who performed the
/// tests and the date in italics, with the decorative picture at the band's bottom right; below the band the logo, centred,
/// and the footer centred near the bottom. The renderer draws it on a page of its own without margins, header or footer.
/// </summary>
internal sealed class CoverPageBlock : IBlockRenderer
{
    private const float Side = 54;
    private const string BandInk = "#FFFFFF";
    private const float BandShare = 0.70f;
    private static readonly Regex Hex = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    /// <summary>The block type "coverPage".</summary>
    public string Type => "coverPage";

    /// <summary>Draws the cover to fill the page it is given (its own page, without margins).</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        string Expand(string name) => ReportTokens.Expand(block.Str(name) ?? string.Empty, context).Trim();
        var lines = block.Strings("lines").Select(l => ReportTokens.Expand(l, context).Trim()).Where(l => l.Length > 0).ToList();
        var performedBy = block.Strings("performedBy").Select(l => ReportTokens.Expand(l, context).Trim()).Where(l => l.Length > 0).ToList();
        var title = Expand("title");
        var subtitle = Expand("subtitle");
        var date = Expand("date");
        var footer = Expand("footer");
        var band = block.Str("bandColor") is { } color && Hex.IsMatch(color) ? color : context.Layout.Styles.Accent;
        var bar = DataChartBlock.Tint(band, 2);
        var logo = Picture(block.Str("logo"), context);
        var image = Picture(block.Str("image"), context);
        var paper = ReportStyle.PaperSize(context.Layout.Page);
        if (Picture(block.Str("background"), context) is { } artwork)
        {
            ComposeOnArtwork(container, artwork, lines, title, subtitle, performedBy, date, footer, Expand("copyright"));
            return;
        }
        var bandHeight = paper.Height * BandShare;
        var below = paper.Height - bandHeight;

        container.Layers(layers =>
        {
            layers.PrimaryLayer().ExtendVertical().Column(col =>
            {
                col.Item().Height(bandHeight).Background(band).Layers(inBand =>
                {
                    if (image is not null)
                        inBand.Layer().AlignBottom().AlignRight().Width(paper.Width * 0.45f).MaxHeight(bandHeight * 0.55f)
                            .AlignBottom().AlignRight().Image(image).FitArea();

                    inBand.PrimaryLayer().PaddingHorizontal(Side).PaddingTop(Side).Column(words =>
                    {
                        foreach (var line in lines) words.Item().Text(line).FontSize(10.5f).FontColor(BandInk);
                        if (title.Length > 0)
                            words.Item().PaddingTop(lines.Count > 0 ? 40 : 0).Text(title).FontSize(34).SemiBold().FontColor(BandInk).LineHeight(1.05f);
                        words.Item().PaddingTop(12).Width(56).Height(4).Background(bar);
                        if (subtitle.Length > 0) words.Item().PaddingTop(14).Text(subtitle).FontSize(16).FontColor(BandInk);
                        if (performedBy.Count > 0 || date.Length > 0)
                        {
                            words.Item().PaddingTop(36).Width(220).Column(by =>
                            {
                                by.Item().Text("Performed by").FontSize(9).FontColor(BandInk).LetterSpacing(0.04f);
                                by.Item().PaddingTop(3).LineHorizontal(0.75f).LineColor(BandInk);
                            });
                            for (var i = 0; i < performedBy.Count; i++)
                            {
                                var text = words.Item().PaddingTop(i == 0 ? 8 : 2).Text(performedBy[i]).FontColor(BandInk);
                                if (i == 0) text.FontSize(12).SemiBold();
                                else text.FontSize(10);
                            }
                            if (date.Length > 0) words.Item().PaddingTop(10).Text(date).FontSize(10).Italic().FontColor(BandInk);
                        }
                    });
                });

                if (logo is not null)
                    col.Item().PaddingTop(below * 0.16f).AlignCenter().Width(paper.Width * 0.6f).Height(below * 0.42f).Image(logo).FitArea();
            });

            if (footer.Length > 0)
                layers.Layer().AlignBottom().PaddingBottom(30).AlignCenter().Text(footer).FontSize(8.5f).FontColor(ReportStyle.Muted);
        });
    }

    /// <summary>
    /// The cover on the practice's own artwork (a full-page picture holding the band, the mountains and the logo): the picture
    /// fills the page and the words sit where the practice's Word cover puts them, in points from the top left of a Letter page.
    /// </summary>
    private static void ComposeOnArtwork(IContainer container, byte[] artwork, IReadOnlyList<string> lines, string title, string subtitle,
        IReadOnlyList<string> performedBy, string date, string footer, string copyright)
    {
        const string Rule = "#006CA6";
        const string Navy = "#104378";
        container.Layers(layers =>
        {
            layers.Layer().Image(artwork).FitUnproportionally();
            layers.PrimaryLayer().ExtendVertical().PaddingLeft(98).PaddingTop(66).PaddingRight(60).Column(words =>
            {
                for (var i = 0; i < lines.Count; i++)
                {
                    var text = words.Item().Text(lines[i]).FontColor(BandInk);
                    if (i == 0) text.FontSize(16).Bold();
                    else text.FontSize(11).Italic();
                }
                if (title.Length > 0)
                    words.Item().PaddingTop(lines.Count > 0 ? 54 : 0).Text(title).FontSize(40).SemiBold().FontColor(BandInk).LineHeight(1.1f);
                words.Item().PaddingTop(22).Width(133).Height(14).Background(Rule);
                if (subtitle.Length > 0) words.Item().PaddingTop(26).Text(subtitle).FontSize(20).Bold().FontColor(BandInk);
                if (performedBy.Count > 0 || date.Length > 0)
                {
                    words.Item().PaddingTop(46).Width(163).Column(by =>
                    {
                        by.Item().Text("Performed by").FontSize(12).Bold().FontColor(BandInk);
                        by.Item().PaddingTop(5).LineHorizontal(1.25f).LineColor(Rule);
                    });
                    for (var i = 0; i < performedBy.Count; i++)
                        words.Item().PaddingTop(i == 0 ? 14 : 2).Text(performedBy[i]).FontSize(12).Bold().FontColor(BandInk);
                    if (date.Length > 0) words.Item().PaddingTop(24).Text(date).FontSize(12).Italic().FontColor(BandInk);
                }
            });
            if (copyright.Length > 0)
                layers.Layer().PaddingLeft(8).PaddingTop(566).Text(copyright).FontSize(8.5f).FontColor(Navy);
            if (footer.Length > 0)
                layers.Layer().AlignBottom().PaddingBottom(26).AlignCenter().Text(footer).FontSize(9).FontColor(Navy);
        });
    }

    private static byte[]? Picture(string? path, ReportContext context) =>
        path is { Length: > 0 } && context.Bitmaps.TryGetValue("image:" + path, out var bytes) && bytes is { Length: > 0 } ? bytes : null;
}
