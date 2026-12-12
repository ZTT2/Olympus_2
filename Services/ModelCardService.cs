using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>One line of a model card: the field, its value with unit, and where the value came from (RES.05).</summary>
public sealed record ModelCardLine(string Section, string Label, string Value, string? Source);

/// <summary>A reference model's one-page card (RES.16): name, type, filled core fields, units in use and notes.</summary>
public sealed record ModelCard(ReportLetterhead Letterhead, string Title, string Subtitle, IReadOnlyList<ModelCardLine> Lines,
    int UnitsInUse, string? Notes, DateTime Generated)
{
    /// <summary>The card of a model: its Core and Recommended fields that have a value, by section.</summary>
    public static ModelCard For(ReferenceModel model, int unitsInUse, ReportLetterhead letterhead, DateTime generated)
    {
        var lines = ReferenceModelSchema.FieldsFor(model.Modality, model.UnitType)
            .Where(f => !string.IsNullOrWhiteSpace(model[f.Key]))
            .Select(f => new ModelCardLine(f.Section, f.Label,
                string.IsNullOrWhiteSpace(f.Unit) ? model[f.Key]!.Trim() : $"{model[f.Key]!.Trim()} {f.Unit}",
                model.Sources.CurrentFor(f.Key, model[f.Key])?.Label ?? ReferenceFieldSources.UnconfirmedLabel))
            .ToList();
        var subtitle = string.Join(" · ", new[] { model.UnitType ?? model.Modality, $"{model.FilledCount} of {CoreCount(model)} core fields filled" });
        return new ModelCard(letterhead, model.DisplayName, subtitle, lines, unitsInUse, model.Notes.NullIfBlank(), generated);
    }

    private static int CoreCount(ReferenceModel model) => ReferenceModelSchema.FieldsFor(model.Modality, model.UnitType).Count(f => f.IsCore);
}

/// <summary>Draws a <see cref="ModelCard"/> as a one-page PDF (RES.16, Print Model Card). Call it on the pool.</summary>
public static class ModelCardService
{
    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";

    /// <summary>"Siemens Ysio Max_Model Card.pdf".</summary>
    public static string FileName(ModelCard card) => GlobalConfig.SafeFileName(card.Title, "Model") + "_Model Card.pdf";

    public static byte[] GeneratePdf(ModelCard card)
    {
        using var output = new MemoryStream();
        TestReportService.Configure();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.6f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(9).FontColor(Ink));
                page.Header().Column(header =>
                {
                    header.Item().Element(c => ReportLetterhead.Compose(c, card.Letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text("MODEL CARD").FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                        col.Item().Text(card.Title).FontSize(16).SemiBold();
                        col.Item().Text(card.Subtitle).FontColor(Muted);
                        col.Item().Text(card.UnitsInUse == 1 ? "1 unit uses this model" : $"{card.UnitsInUse} units use this model").FontColor(Muted);
                    });
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    if (card.Lines.Count == 0) col.Item().Text("No specifications are recorded yet.").FontColor(Muted);
                    foreach (var section in card.Lines.GroupBy(l => l.Section))
                    {
                        col.Item().PaddingTop(8).Text(section.Key.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(4);
                                c.RelativeColumn(4);
                                c.RelativeColumn(3);
                            });
                            foreach (var line in section)
                            {
                                table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(3).Text(line.Label).FontColor(Muted);
                                table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(3).Text(line.Value);
                                table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(3).Text(line.Source ?? "").FontSize(7.5f).FontColor(Muted);
                            }
                        });
                    }
                    if (card.Notes is { } notes)
                    {
                        col.Item().PaddingTop(10).Text("NOTES").FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                        col.Item().Text(notes);
                    }
                });
                page.Footer().BorderTop(0.75f).BorderColor(Rule).PaddingTop(5)
                    .Text($"Generated {card.Generated.ToString("g", CultureInfo.CurrentCulture)} by {card.Letterhead.CreatorName}")
                    .FontSize(7).FontColor(Muted);
            }))
            .GeneratePdf(output);
        return output.ToArray();
    }
}
