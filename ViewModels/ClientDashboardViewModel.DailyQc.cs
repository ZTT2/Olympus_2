using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;

namespace Olympus_2.ViewModels;

/// <summary>A site's QC today for a Daily QC account's Waiting on you row (DQC-10): "QC today: 5 of 12 done · 1 outside range".</summary>
public sealed record ClientQcToday(int SiteId, string SiteName, string Summary, string Tone);

/// <summary>
/// The Client Dashboard's hand-off to Daily QC (DQC-10, CDB-02): for an account that can enter Daily QC, each of its sites with
/// checks left today, or a value outside its range, gets a row in Waiting on you with *Open Daily QC*.
/// </summary>
public sealed partial class ClientDashboardViewModel
{
    private IReadOnlyList<ClientQcToday> _qcToday = Array.Empty<ClientQcToday>();

    /// <summary>Opens the Daily QC page (Home sets it; the row's action).</summary>
    public Action? OpenDailyQc { get; set; }

    /// <summary>
    /// Today's QC of each site <paramref name="account"/> sees, when it is a Daily QC account; empty otherwise. One read per site
    /// (four queries each, <see cref="QcToday.Load"/>); a site whose checks are all done and inside their range is left out.
    /// </summary>
    internal static IReadOnlyList<ClientQcToday> ReadQcToday(User? account, DateTime today)
    {
        if (account is not { IsDailyQcTechnologist: true }) return Array.Empty<ClientQcToday>();
        var visible = ClientAccess.VisibleSiteIds(account);
        var first = QcToday.Load(visible, null, today, account);
        var rows = new List<ClientQcToday>();
        foreach (var site in first.Sites)
        {
            if (site.SiteID is not { } siteId) continue;
            var data = siteId == first.Site?.SiteID ? first : QcToday.Load(visible, siteId, today, account);
            var (_, missed, outside, done, total) = QcToday.Counts(data.Units.SelectMany(u => u.Checks));
            // QC.14: a unit on QC hold keeps the site's row, first in its text, whatever today's checks say.
            var held = data.Units.Where(u => u.Hold is not null).ToList();
            if (held.Count == 0 && (total == 0 || (done == total && missed == 0 && outside == 0))) continue;
            var tone = outside > 0 || held.Count > 0 ? StatusBadgeCell.Bad : missed > 0 ? StatusBadgeCell.Warn : StatusBadgeCell.Info;
            var summary = QcToday.SummaryText(data.Units);
            if (held.Count > 0) summary = $"QC hold on {string.Join(", ", held.Select(u => Units.MakeModelLabel(u.Unit)))} · {summary}";
            rows.Add(new ClientQcToday(siteId, site.Name ?? string.Empty, summary, tone));
        }
        return rows;
    }

    /// <summary>The Waiting on you rows of the picked site's QC today (every site's under All my sites).</summary>
    private IEnumerable<ClientTodo> QcTodos() => _qcToday
        .Where(q => SelectedSite?.Id is not { } id || q.SiteId == id)
        .Select(q => new ClientTodo(ClientTodoKind.DailyQc, q.Summary, q.SiteName, q));
}
