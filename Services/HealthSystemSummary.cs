using Olympus_2.Data;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>One site group of an annual roll-up: the sites directly in it, the groups in it, and the totals over every site below it.</summary>
public sealed record HealthSystemSummaryGroup(HealthSystemNode Node, IReadOnlyList<AnnualSiteSummary> OwnSites, IReadOnlyList<HealthSystemSummaryGroup> Groups, int OwnArchivedSites)
{
    /// <summary>Every site in use below the group, in the order of the table. A site is in one group, so it is here once.</summary>
    public IReadOnlyList<AnnualSiteSummary> Sites { get; } = [.. OwnSites, .. Groups.SelectMany(g => g.Sites)];

    public int ArchivedSites => OwnArchivedSites + Groups.Sum(g => g.ArchivedSites);

    public AnnualSummaryCounts Total => new(Sites.Sum(s => s.Counts.Units), Sites.Sum(s => s.Counts.Tested), Sites.Sum(s => s.Counts.DueSoon), Sites.Sum(s => s.Counts.Overdue),
        Sites.Sum(s => s.Counts.FailedTests), Sites.Sum(s => s.Counts.SessionsWithFailures),
        Sites.SelectMany(s => s.Counts.OpenBySeverity).GroupBy(s => s.Severity).Select(g => (g.Key, g.Sum(s => s.Count))).ToList()) { Scheduled = Sites.Sum(s => s.Counts.Scheduled) };
}

/// <summary>The year of a site group (Q31): the annual summary of each site in use below it, a subtotal for each group in it, and the totals.</summary>
public sealed record HealthSystemSummary(HealthSystemSummaryGroup Group, AnnualPeriod Period, DateTime Generated)
{
    public ReportLetterhead Letterhead { get; init; } = ReportLetterhead.None;

    public HealthSystem System => Group.Node.System;
    public IReadOnlyList<AnnualSiteSummary> Sites => Group.Sites;
    public int ArchivedSites => Group.ArchivedSites;
    public AnnualSummaryCounts Total => Group.Total;

    /// <summary>Reads every site in use below the group; null when the group is gone. Staff only. Any thread.</summary>
    public static HealthSystemSummary? Read(int systemId, AnnualPeriod period, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        var tree = HealthSystemTree.Read();
        if (tree.Find(systemId) is not { } node) return null;
        var sites = EquipmentManager.GetAllSites().Where(s => s.SiteID is not null).ToLookup(s => tree.GroupOf(s.SiteID)?.System.Id);
        var units = EquipmentManager.GetUnits();
        HealthSystemSummaryGroup Read(HealthSystemNode group)
        {
            var own = sites[group.System.Id].OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            return new HealthSystemSummaryGroup(group, own.Where(s => !s.IsArchived).Select(s => AnnualSiteSummaryData.Read(s, units, period, now)).ToList(),
                group.Children.Select(Read).ToList(), own.Count(s => s.IsArchived));
        }

        return new HealthSystemSummary(Read(node), period, now) { Letterhead = PracticeBrandManager.LoadLetterhead() };
    }

    public static string DefaultFileName(HealthSystem system, AnnualPeriod period) =>
        $"{GlobalConfig.SafeFileName(system.Name, "Site group")}_Annual Summary_{GlobalConfig.SafeFileName(period.FileLabel, "Period")}.pdf";

    /// <summary>The roll-up PDF: the totals and a line for each site first, then every site's own annual summary on a new page.</summary>
    public byte[] ToPdf()
    {
        using var output = new MemoryStream();
        TestReportService.Configure();
        Document.Create(document =>
            {
                document.Page(page => AnnualSiteSummaryService.Page(page, "Site group annual summary", Group.Node.Path, Period, Generated, Letterhead, col =>
                {
                    col.Item().Element(c => AnnualSiteSummaryService.Summary(c, Total));
                    col.Item().Element(SiteTable);
                }));
                foreach (var site in Sites)
                    document.Page(page => AnnualSiteSummaryService.Page(page, AnnualSiteSummaryService.Title, site.Site.Name.TextOr("Site"), Period, Generated, ReportLetterhead.None,
                        col => AnnualSiteSummaryService.Content(col, site)));
            })
            .WithMetadata(new DocumentMetadata { Title = $"Annual summary · {System.Name} · {Period.Label}", Creator = Letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    /// <summary>One line of the table: a site, the name of a group (no numbers), or the subtotal of a group.</summary>
    internal sealed record Line(int Depth, string Name, AnnualSummaryCounts? Counts, bool IsStrong);

    internal IReadOnlyList<Line> Lines()
    {
        static IEnumerable<Line> Of(HealthSystemSummaryGroup group, int depth) =>
            group.OwnSites.Select(s => new Line(depth, s.Site.Name.TextOr("Site"), s.Counts, false))
                .Concat(group.Groups.SelectMany(g => Of(g, depth + 1).Prepend(new Line(depth, g.Node.System.Name, null, true)).Append(new Line(depth, $"Subtotal {g.Node.System.Name}", g.Total, true))));
        return [.. Of(Group, 0), new Line(0, "All sites", Total, true)];
    }

    private void SiteTable(IContainer container) => container.Column(col =>
    {
        AnnualSiteSummaryService.Heading(col, "Sites");
        if (Sites.Count == 0)
        {
            col.Item().PaddingTop(4).Text("No sites in this site group.");
            return;
        }

        col.Item().PaddingTop(4).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(3f);
                for (var i = 0; i < 7; i++) c.RelativeColumn();
            });
            table.Header(h =>
            {
                foreach (var title in new[] { "Site", "Units", "Tested in period", "Up to date", "Due in 30 days", "Overdue", "Failed tests", "Open follow-ups" })
                    h.Cell().Element(AnnualSiteSummaryService.HeaderCell).Text(title).SemiBold();
            });
            foreach (var line in Lines())
            {
                if (line.Counts is not { } counts)
                {
                    table.Cell().ColumnSpan(8).Element(AnnualSiteSummaryService.Cell).PaddingLeft(line.Depth * 10).Text(line.Name).SemiBold();
                    continue;
                }

                string[] cells = [line.Name, N(counts.Units), N(counts.Tested), UpToDate(counts), N(counts.DueSoon), N(counts.Overdue), N(counts.FailedTests), N(counts.OpenFollowUps)];
                for (var i = 0; i < cells.Length; i++)
                {
                    var text = table.Cell().Element(AnnualSiteSummaryService.Cell).PaddingLeft(i == 0 ? line.Depth * 10 : 0).Text(cells[i]);
                    if (line.IsStrong) text.SemiBold();
                }
            }
        });
        if (ArchivedSites > 0) col.Item().PaddingTop(4).Text($"{ArchivedSites.Plural("archived site")} left out.").FontSize(7.5f);
    });

    /// <summary>"92 % (11 of 12)": the scheduled units in service that were not overdue at the end of the period.</summary>
    public static string UpToDate(AnnualSummaryCounts counts) =>
        HealthSystemCompliance.PercentOf(counts.Scheduled - counts.Overdue, counts.Scheduled) is { } percent ? $"{percent} % ({counts.Scheduled - counts.Overdue} of {counts.Scheduled})" : "—";

    private static string N(int value) => value.ToString(CultureInfo.CurrentCulture);
}
