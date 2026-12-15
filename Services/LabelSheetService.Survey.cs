using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// The survey labels (Q26) as a PDF at the exact size of the label stock: placed on a sheet of peel-off labels from the first free
/// one, or one page per label for a label printer. Print it at actual size.
/// </summary>
public static partial class LabelSheetService
{
    public const string SurveyTitle = "Survey labels";

    /// <summary>The white edge inside a label, which forgives a sheet fed slightly off.</summary>
    private const float LabelEdge = 2.5f;

    public static string SurveyFileName(string name) => $"{GlobalConfig.SafeFileName(name, "Labels")}_{SurveyTitle}_{DateTime.Today.ToIsoDay()}.pdf";

    /// <param name="labels">The labels, in print order.</param>
    /// <param name="stock">The sheet or roll they are printed on.</param>
    /// <param name="first">The first free label of a sheet already used in part (1 is the top left one); a roll ignores it.</param>
    public static byte[] GenerateSurveyPdf(IReadOnlyList<SurveyLabel> labels, LabelStock stock, int first = 1)
    {
        if (labels.Count == 0) throw new InvalidOperationException("There is no signed test to make a label for.");
        using var output = new MemoryStream();
        TestReportService.Configure();
        var skip = stock.IsRoll ? 0 : Math.Clamp(first, 1, stock.PerPage) - 1;
        var pages = labels.Select((label, i) => (Label: label, Cell: i + skip)).GroupBy(x => x.Cell / stock.PerPage);
        Document.Create(document =>
            {
                foreach (var cells in pages)
                    document.Page(page =>
                    {
                        page.Size(stock.IsRoll ? stock.Width : stock.PageWidth, stock.IsRoll ? stock.Height : stock.PageHeight, Unit.Millimetre);
                        page.Margin(0);
                        page.PageColor(Colors.White);
                        page.DefaultTextStyle(s => s.FontFamily("Lato").FontColor(Ink));
                        page.Content().Layers(layers =>
                        {
                            layers.PrimaryLayer().Extend();
                            foreach (var (label, cell) in cells)
                            {
                                var (x, y) = stock.PlaceOf(cell % stock.PerPage);
                                layers.Layer().OffsetX(x, Unit.Millimetre).OffsetY(y, Unit.Millimetre).AlignLeft().AlignTop()
                                    .Width(stock.Width, Unit.Millimetre).Height(stock.Height, Unit.Millimetre).Padding(LabelEdge, Unit.Millimetre)
                                    .Element(c => Survey(c, label, stock));
                            }
                        });
                    });
            })
            .WithMetadata(new DocumentMetadata { Title = SurveyTitle, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    /// <summary>The text beside the code; a long unit or site name makes the text smaller instead of running off the label.</summary>
    private static void Survey(IContainer container, SurveyLabel label, LabelStock stock)
    {
        var inner = stock.Height - 2 * LabelEdge;
        var code = Math.Min(inner, stock.Width * 0.34f);
        var size = Math.Clamp(inner * 0.24f, 6.5f, 11f);
        container.Row(row =>
        {
            row.Spacing(2, Unit.Millimetre);
            row.RelativeItem().AlignMiddle().ScaleToFit().Column(col =>
            {
                col.Spacing(size * 0.15f);
                col.Item().Text(SurveyLabel.Title).FontSize(size).Bold();
                col.Item().Text(string.IsNullOrWhiteSpace(label.Place) ? label.Unit : $"{label.Unit} · {label.Place}").FontSize(size * 0.85f);
                col.Item().Text(label.TestedText).FontSize(size).SemiBold();
                if (label.NextText is { } next) col.Item().Text(next).FontSize(size * 0.85f);
                if (label.Physicist.Length > 0) col.Item().Text(label.Physicist).FontSize(size * 0.85f);
            });
            row.ConstantItem(code, Unit.Millimetre).AlignMiddle().Height(code, Unit.Millimetre).Image(QrCodes.Png(label.Link)).FitArea();
        });
    }
}
