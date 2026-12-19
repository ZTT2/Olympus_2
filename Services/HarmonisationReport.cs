using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services.Reporting;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>A cluster of the report with the target the user set (null: none).</summary>
public sealed record HarmonisationReportCluster(ProtocolCluster Cluster, double? Target, string TargetSource);

/// <summary>The harmonisation report (B4.10): one page-flow PDF for a site group, one block per cluster with its target and each protocol's output.</summary>
public static class HarmonisationReport
{
    private const string Ink = "#111113", Muted = "#5F5F66", Bad = "#B42318";

    public static string FileName(string group, DateTime day) => $"{GlobalConfig.SafeFileName(group, "Site group")}_protocol_harmonisation_{day.ToIsoDay()}.pdf";

    private static string F(double? v) => v is { } x ? x.ToString("0.0", CultureInfo.CurrentCulture) : "—";

    public static byte[] Pdf(string group, DateTime day, HarmonisationSettings settings, IReadOnlyList<HarmonisationReportCluster> clusters, ReportLetterhead letterhead)
    {
        TestReportService.Configure();
        using var output = new MemoryStream();
        var comparable = clusters.Where(c => c.Cluster.IsComparable).ToList();
        var single = clusters.Where(c => !c.Cluster.IsComparable).ToList();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.6f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(9.5f).FontColor(Ink));
                page.Header().Column(h =>
                {
                    h.Item().Text($"CT protocol harmonisation: {group}").SemiBold().FontSize(15);
                    h.Item().Text($"{day.ToIsoDay()} · outputs, not vendor parameters").FontColor(Muted);
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(4);
                    col.Item().Text("Equivalent protocols are grouped by body part, age group, contrast and name. Each protocol's output is its CTDIvol (mGy) at a reference patient size, " +
                                    "read from its dose reports. The target is the median across scanners unless set otherwise; a protocol more than " +
                                    $"{settings.OutlierPercent.ToString("0.#", CultureInfo.CurrentCulture)} % from it is marked.").FontColor(Muted);
                    col.Item().Text($"Reference size: head {settings.HeadCm:0.#} cm, adult body {settings.AdultBodyCm:0.#} cm, paediatric body {settings.PaediatricBodyCm:0.#} cm (water-equivalent diameter).").FontColor(Muted);
                    Heading(col, $"Clusters on more than one scanner ({comparable.Count})");
                    if (comparable.Count == 0) col.Item().Text("No protocol is run on more than one scanner.").FontColor(Muted);
                    foreach (var c in comparable)
                    {
                        col.Item().PaddingTop(6).Text(c.Cluster.Title).SemiBold();
                        col.Item().Text($"Target {F(c.Target)} mGy at {c.Cluster.ReferenceCm:0.#} cm ({c.TargetSource}) · {c.Cluster.Outliers} of {c.Cluster.Members.Count} protocols outside the band").FontColor(Muted);
                        foreach (var m in c.Cluster.WithTarget(c.Target, settings.OutlierPercent).Members)
                            col.Item().Row(row =>
                            {
                                row.RelativeItem(4).Text($"{m.Protocol} · {m.Scanner} · {m.Site}").FontColor(m.IsOutlier ? Bad : Ink);
                                row.RelativeItem(1).AlignRight().Text(F(m.CtdivolAtReference) + " mGy").SemiBold();
                                row.RelativeItem(1).AlignRight().Text(m.DeviationPercent is { } d ? $"{d:+0;-0;0} %" : "—").FontColor(m.IsOutlier ? Bad : Ink);
                                row.RelativeItem(3).PaddingLeft(6).Text($"{m.Studies} studies · {m.Basis}" + (m.NoiseSd is { } n ? $" · noise {n:0.0} HU" : "")).FontSize(8).FontColor(Muted);
                            });
                    }

                    if (single.Count > 0)
                    {
                        Heading(col, $"Protocols on one scanner only ({single.Count})");
                        foreach (var c in single)
                            foreach (var m in c.Cluster.Members)
                                col.Item().Text($"{c.Cluster.Title}: {m.Protocol} · {m.Scanner} · {m.Site}: {F(m.CtdivolAtReference)} mGy ({m.Studies} studies)");
                    }
                });
                page.Footer().AlignRight().Text($"Generated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(Muted);
            }))
            .WithMetadata(new DocumentMetadata { Title = $"CT protocol harmonisation: {group}", Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void Heading(ColumnDescriptor col, string text) =>
        col.Item().PaddingTop(8).BorderBottom(0.5f).BorderColor(Muted).PaddingBottom(2).Text(text).SemiBold().FontSize(11);
}
