using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// The state filing pack (SHD.15): one generic PDF for sending a shielding plan to a state radiation control program. A cover page
/// lists the enclosures, then the facility and equipment, the barrier schedule, the floor plan and its areas, and an attestation with
/// signature lines for the qualified expert and the registrant. Per-state forms are not built in: the pack says to check the state's
/// own form.
/// </summary>
public static partial class ShieldingReportService
{
    /// <summary>Printed on the cover: the pack is generic, not a state's own form.</summary>
    internal const string FilingPackGenericNote =
        "Generic filing layout. Check your state's own submission form and requirements before sending; this pack is not a state form.";

    /// <summary>The enclosures listed on the cover, with whether this pack contains each.</summary>
    internal static IReadOnlyList<(string Item, bool Included)> FilingPackEnclosures(ShieldingReportData data) =>
    [
        ("Facility and equipment information", true),
        ("Design basis: method, workload and design goals", true),
        ("Barrier schedule with required and specified shielding", data.Design.Barriers.Count > 0),
        ("Floor plan with barriers and adjacent areas", data.FloorplanImage is { Length: > 0 }),
        ("Adjacent areas with occupancy factors", data.Floorplan is { Zones.Count: > 0 }),
        ("Qualified expert attestation (sign before sending)", true),
    ];

    public static byte[] GenerateFilingPackPdf(ShieldingReportData data)
    {
        using var ms = new MemoryStream();
        GenerateFilingPack(data, ms);
        return ms.ToArray();
    }

    public static void GenerateFilingPack(ShieldingReportData data, Stream output)
    {
        Configure();
        if (data.Design.IsNm && RadionuclideDataService.BlockedMessage is { } blocked)
            throw new InvalidOperationException(blocked);
        var lines = ReportLines(data.Design, data.Floorplan);
        var corrections = CorrectionNotes(data.Design, DateTime.Today);

        Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.Letter.Landscape());
                page.Margin(0.55f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontSize(8.5f).FontColor(Ink).FontFamily("Lato"));
                page.Header().Column(h =>
                {
                    h.Item().ShowOnce().Element(l => ReportLetterhead.Compose(l, data.Letterhead));
                    h.Item().Element(c => FilingHeader(c, data));
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(14);
                    col.Item().Element(c => TitleBlock(c, data));
                    col.Item().Element(c => FilingCover(c, data));
                    col.Item().PageBreak();
                    col.Item().Element(c => InfoPanels(c, data));
                    col.Item().Element(c => ResultsTable(c, lines, data.Design, corrections));
                    col.Item().Element(c => FloorplanSection(c, data));
                    if (data.Floorplan is { Zones.Count: > 0 } fp)
                        col.Item().Element(c => ZonesTable(c, fp));
                    col.Item().Element(c => Attestation(c, data));
                });
                page.Footer().Element(f => Footer(f, data));
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Shielding Plan Filing Pack – {data.Design.Name}",
            Author = data.Design.Designer ?? "Olympus",
            Subject = $"{data.Site.Name} – {ExportService.UnitLabel(data.Unit)}",
            Creator = data.Letterhead.CreatorName,
            Producer = "Olympus (QuestPDF)"
        })
        .GeneratePdf(output);
    }

    private static void FilingHeader(IContainer c, ShieldingReportData data)
    {
        c.BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Text("SHIELDING PLAN FILING PACK").FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                col.Item().Text(data.Design.Name ?? "Shielding design").FontSize(11).SemiBold();
            });
            row.RelativeItem().AlignRight().Column(col =>
            {
                col.Item().AlignRight().Text($"{data.Site.Name} · {ExportService.UnitLabel(data.Unit)}").FontSize(8.5f);
                col.Item().AlignRight().Text($"{data.Design.RevisionDisplay} · {data.Design.Status ?? "—"}").FontSize(8).FontColor(Muted);
            });
        });
    }

    private static void FilingCover(IContainer c, ShieldingReportData data)
    {
        Section(c, "Submission", body => body.Column(col =>
        {
            col.Spacing(6);
            col.Item().Text($"Shielding plan for review by the radiation control program of {(string.IsNullOrWhiteSpace(data.Site.State) ? "the state" : data.Site.State)}.");
            if (!string.Equals(data.Design.Status, "Approved", StringComparison.OrdinalIgnoreCase))
                col.Item().Text($"This design is {data.Design.Status ?? "not saved"}, not Approved: file the approved revision.").FontColor(Warn);
            col.Item().PaddingTop(4).Text("ENCLOSURES").FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.06f);
            foreach (var (item, included) in FilingPackEnclosures(data))
                col.Item().Text($"{(included ? "[X]" : "[  ]")}  {item}{(included ? "" : " (none in this design)")}");
            col.Item().PaddingTop(6).Text(FilingPackGenericNote).FontSize(7.5f).FontColor(Muted);
        }));
    }

    private static void Attestation(IContainer c, ShieldingReportData data)
    {
        Section(c, "Attestation", body => body.Column(col =>
        {
            col.Spacing(10);
            col.Item().Text("I attest that this shielding plan was prepared by or under the direction of a qualified expert, that the " +
                            "barriers are designed so that the dose in each area beyond them does not exceed its design goal, and that " +
                            "the information given is correct to the best of my knowledge.");
            col.Item().Row(row =>
            {
                row.Spacing(24);
                row.RelativeItem().Element(x => SignatureBlock(x, "Qualified expert", data.Design.Designer));
                row.RelativeItem().Element(x => SignatureBlock(x, "Registrant", data.Site.FacilityName ?? data.Site.Name));
            });
        }));
    }

    private static void SignatureBlock(IContainer c, string role, string? name)
    {
        c.Column(col =>
        {
            col.Spacing(14);
            col.Item().Text(role.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.06f);
            foreach (var label in new[] { $"Name: {name ?? ""}", "Signature:", "Licence or registration number:", "Date:" })
                col.Item().BorderBottom(0.5f).BorderColor(Rule).PaddingBottom(2).Text(label);
        });
    }
}
