using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// The list's own tools (round 2 of the Follow-ups wave): the By site view (the list grouped under a heading per site, the old
// page's grouping as a filter bar view) and Export List… in the header's ⋯ menu (the follow-ups shown, as a spreadsheet).
public partial class FollowUpsViewModel
{
    public const string SiteGroupsMode = "By site";

    /// <summary>The list grouped by site (the By site view): a heading over the first row of each site.</summary>
    public bool IsBySite => Filters.ViewMode == SiteGroupsMode;

    /// <summary>
    /// The rows in the order shown. In the By site view: site by site (by name), each site's rows in the chosen sort, and the
    /// first row of each site carries the heading "North Clinic · 3"; in the List view no row has one.
    /// </summary>
    private IEnumerable<IssueRow> Grouped(IEnumerable<IssueRow> sorted)
    {
        foreach (var row in _all) row.GroupHeading = null;
        if (!IsBySite) return sorted;
        var shown = new List<IssueRow>();
        foreach (var site in sorted.GroupBy(r => r.SiteKey).OrderBy(g => g.First().SiteText, StringComparer.CurrentCultureIgnoreCase))
        {
            var rows = site.ToList();
            rows[0].GroupHeading = $"{rows[0].SiteText} · {rows.Count}";
            shown.AddRange(rows);
        }

        return shown;
    }

    /// <summary>The follow-ups' columns and a row of text for each, in the list's order: the spreadsheet's and Copy and Print's.</summary>
    public static (string[] Headers, IEnumerable<string?[]> Rows) ListTable(IEnumerable<IssueRow> rows) => (
        ["Severity", "Failed test", "Unit", "Site", "Opened", "Days open", "Site told", "Responsible", "Status", "Resolved", "Resolution", "Fix by", "Clinical impact"],
        rows.Select(r => new[]
        {
            r.Issue.Severity, r.Issue.TestName, r.UnitText, r.SiteText, r.Opened, r.DaysOpen.ToString(System.Globalization.CultureInfo.InvariantCulture),
            r.Issue.NotifiedDate?.ToIsoDay(), r.HasResponsible ? r.ResponsibleText : null, r.Status, r.ResolvedText.NullIfBlank(), r.Issue.Resolution,
            r.Issue.IsOpen ? r.DueDate.ToIsoDay() : null, r.Issue.Track.ClinicalImpact
        }));

    /// <summary>The follow-ups shown, as a spreadsheet: one row each, in the list's order.</summary>
    public static string ListCsv(IEnumerable<IssueRow> rows)
    {
        var (headers, lines) = ListTable(rows);
        return CsvWriter.Build(headers, lines);
    }

    /// <summary>*Export List…* (header ⋯ menu): the follow-ups shown, with the filters and sort on screen, as a CSV file.</summary>
    [RelayCommand]
    private async Task ExportList(Control? anchor)
    {
        if (IsFrequency)
        {
            var lines = Frequencies.ToList();
            await TryAsync("Export", async () =>
            {
                var saved = await ExportService.SaveAsync(anchor, "Export failure counts", $"Follow-up failure counts {DateTime.Today.ToIsoDay()}.csv",
                    ExportService.CsvFile,
                    () => Task.Run(() => System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(FrequencyCsv(lines))).ToArray()));
                if (saved is not null) NotifyUser("Export", $"Saved {saved}");
            }, failure: "Could not export the failure counts.");
            return;
        }

        var rows = Items.ToList();
        if (rows.Count == 0)
        {
            NotifyUser("Export", "No follow-ups are shown to export. Clear the filters first.", success: false);
            return;
        }

        await TryAsync("Export", async () =>
        {
            // A byte-order mark lets Excel read accented names correctly.
            var saved = await ExportService.SaveAsync(anchor, "Export follow-ups", $"Follow-ups {DateTime.Today.ToIsoDay()}.csv", ExportService.CsvFile,
                () => Task.Run(() => System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(ListCsv(rows))).ToArray()));
            if (saved is not null) NotifyUser("Export", $"Saved {saved}");
        }, failure: "Could not export the follow-ups.");
    }
}
