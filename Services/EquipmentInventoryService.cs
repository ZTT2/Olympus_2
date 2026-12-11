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

/// <summary>One unit line of the equipment inventory.</summary>
public sealed record InventoryUnit(string Modality, string MakeModel, string? Serial, string? Room, string LastTested, string NextDue, string Status);

/// <summary>One site of the equipment inventory: its name, address line and units.</summary>
public sealed record InventorySite(string Name, string? Address, IReadOnlyList<InventoryUnit> Units);

/// <summary>The equipment inventory to draw: the practice letterhead, the sites and when it was made.</summary>
public sealed record EquipmentInventory(ReportLetterhead Letterhead, IReadOnlyList<InventorySite> Sites, DateTime Generated);

/// <summary>
/// Export Inventory (EQM.12): a client equipment inventory PDF on the practice letterhead, a section (new page) per site with its
/// units, serial numbers, last tested and next due dates, for the client's own records and inspections. Draws
/// <see cref="EquipmentInventory"/> only; call it on the pool.
/// </summary>
public static class EquipmentInventoryService
{
    public const string Title = "Equipment inventory";

    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";
    private const string HeaderFill = "#F4F4F5";

    /// <summary>"Alpha Clinic_Equipment Inventory_2026-12-11.pdf", or "Equipment Inventory_…" for several sites.</summary>
    public static string FileName(IReadOnlyList<InventorySite> sites, DateTime day) =>
        (sites.Count == 1 ? GlobalConfig.SafeFileName(sites[0].Name, "Site") + "_" : string.Empty)
        + $"Equipment Inventory_{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.pdf";

    public static byte[] GeneratePdf(EquipmentInventory data)
    {
        using var output = new MemoryStream();
        TestReportService.Configure();
        Document.Create(document =>
            {
                foreach (var site in data.Sites)
                    document.Page(page =>
                    {
                        page.Size(PageSizes.Letter.Landscape());
                        page.Margin(0.5f, Unit.Inch);
                        page.PageColor(Colors.White);
                        page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(8.5f).FontColor(Ink));
                        page.Header().Column(header =>
                        {
                            header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, data.Letterhead));
                            header.Item().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Column(col =>
                            {
                                col.Item().Text(Title.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                                col.Item().Text(site.Name).FontSize(14).SemiBold();
                                if (!string.IsNullOrWhiteSpace(site.Address)) col.Item().Text(site.Address).FontColor(Muted);
                                col.Item().Text($"{site.Units.Count.Plural("unit")} in use · as of {data.Generated.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}")
                                    .FontColor(Muted);
                            });
                        });
                        page.Content().PaddingVertical(10).Element(c => UnitTable(c, site.Units));
                        page.Footer().BorderTop(0.75f).BorderColor(Rule).PaddingTop(5).Row(row =>
                        {
                            row.RelativeItem().Text($"Generated {data.Generated.ToString("g", CultureInfo.CurrentCulture)} by {data.Letterhead.CreatorName}")
                                .FontSize(7).FontColor(Muted);
                            row.ConstantItem(80).AlignRight().Text(t =>
                            {
                                t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                                t.CurrentPageNumber();
                                t.Span(" / ");
                                t.TotalPages();
                            });
                        });
                    });
            })
            .WithMetadata(new DocumentMetadata { Title = Title, Creator = data.Letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void UnitTable(IContainer container, IReadOnlyList<InventoryUnit> units)
    {
        if (units.Count == 0)
        {
            container.Text("No units in use at this site.").FontColor(Muted);
            return;
        }

        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(1.2f); c.RelativeColumn(2f); c.RelativeColumn(1.3f); c.RelativeColumn(1f); c.RelativeColumn(1f);
                c.RelativeColumn(1f); c.RelativeColumn(1.1f);
            });
            table.Header(h =>
            {
                foreach (var title in new[] { "Modality", "Make and model", "Serial number", "Room", "Last tested", "Next due", "Status" })
                    h.Cell().Background(HeaderFill).BorderBottom(0.75f).BorderColor(Rule).Padding(4).Text(title).SemiBold();
            });
            foreach (var u in units)
                foreach (var text in new[] { u.Modality, u.MakeModel, u.Serial ?? "—", u.Room ?? "—", u.LastTested, u.NextDue, u.Status })
                    table.Cell().BorderBottom(0.5f).BorderColor(Rule).Padding(4).Text(string.IsNullOrWhiteSpace(text) ? "—" : text);
        });
    }
}
