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

/// <summary>The year of a health system (Q31): the annual summary of each of its sites in use, and the totals over them.</summary>
public sealed record HealthSystemSummary(HealthSystem System, AnnualPeriod Period, DateTime Generated, IReadOnlyList<AnnualSiteSummary> Sites, int ArchivedSites)
{
    public ReportLetterhead Letterhead { get; init; } = ReportLetterhead.None;

    public AnnualSummaryCounts Total => new(Sites.Sum(s => s.Counts.Units), Sites.Sum(s => s.Counts.Tested), Sites.Sum(s => s.Counts.DueSoon), Sites.Sum(s => s.Counts.Overdue),
        Sites.Sum(s => s.Counts.FailedTests), Sites.Sum(s => s.Counts.SessionsWithFailures),
        Sites.SelectMany(s => s.Counts.OpenBySeverity).GroupBy(s => s.Severity).Select(g => (g.Key, g.Sum(s => s.Count))).ToList()) { Scheduled = Sites.Sum(s => s.Counts.Scheduled) };

    /// <summary>Reads every site of the system in use; null when the system is gone. Staff only. Any thread.</summary>
    public static HealthSystemSummary? Read(int systemId, AnnualPeriod period, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        if (HealthSystems.Get(systemId) is not { } system) return null;
        var sites = EquipmentManager.GetAllSites().Where(s => s.HealthSystemID == systemId && s.SiteID is not null).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new HealthSystemSummary(system, period, now,
            sites.Where(s => !s.IsArchived).Select(s => AnnualSiteSummaryData.Read(s.SiteID!.Value, period, now)).OfType<AnnualSiteSummary>().ToList(),
            sites.Count(s => s.IsArchived)) { Letterhead = PracticeBrandManager.LoadLetterhead() };
    }

    public static string DefaultFileName(HealthSystem system, AnnualPeriod period) =>
        $"{GlobalConfig.SafeFileName(system.Name, "Health system")}_Annual Summary_{GlobalConfig.SafeFileName(period.FileLabel, "Period")}.pdf";

    /// <summary>The roll-up PDF: the totals and a line for each site first, then every site's own annual summary on a new page.</summary>
    public byte[] ToPdf()
    {
        using var output = new MemoryStream();
        TestReportService.Configure();
        Document.Create(document =>
            {
                document.Page(page => AnnualSiteSummaryService.Page(page, "Health system annual summary", System.Name, Period, Generated, Letterhead, col =>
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

    private void SiteTable(IContainer container) => container.Column(col =>
    {
        AnnualSiteSummaryService.Heading(col, "Sites");
        if (Sites.Count == 0)
        {
            col.Item().PaddingTop(4).Text("No sites in this health system.");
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
            foreach (var (name, counts) in Sites.Select(s => (s.Site.Name.TextOr("Site"), s.Counts)).Append(("All sites", Total)))
            {
                string[] cells = [name, N(counts.Units), N(counts.Tested), UpToDate(counts), N(counts.DueSoon), N(counts.Overdue), N(counts.FailedTests), N(counts.OpenFollowUps)];
                foreach (var cell in cells)
                {
                    var text = table.Cell().Element(AnnualSiteSummaryService.Cell).Text(cell);
                    if (name == "All sites") text.SemiBold();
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
