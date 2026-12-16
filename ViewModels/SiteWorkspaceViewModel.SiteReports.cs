using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// What the site reported, on its record and on its units' records (QoL D2): banners with Answer… for a down mark (Q76) and Accept for a unit
/// change (Q29), and the site Overview's Visit ratings card (Q48).
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The banners under the record's return chip.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSiteReports))]
    private IReadOnlyList<SiteReportRow> _siteReportRows = Array.Empty<SiteReportRow>();

    public bool HasSiteReports => SiteReportRows.Count > 0;

    private SiteReportHost ReportHost => new(Dialog, Try, NotifyUser, ReloadRecord);

    private IReadOnlyList<SiteReportRow> BuildSiteReportRows(WorkspaceRecordData r)
    {
        var rows = new List<SiteReportRow>();
        var canAnswer = SiteReportAnswers.CanAnswer;
        foreach (var down in r.SiteReports.Down.Where(d => r.Unit is not null || d.NeedsAnswer))
        {
            if ((r.Unit ?? r.UnitById(down.Mark.UnitId)) is not { } unit) continue;
            var due = down.State == UnitDownState.ConfirmedDown && r.Units.FirstOrDefault(d => d.Unit.id == unit.id)?.PausedDue is { } was
                ? $" The test that was due on {was.ToIsoDay()} waits." : down.State == UnitDownState.ReportedDown ? " Its due date runs on until you answer."
                : down.State == UnitDownState.StillOutOfService ? " But the register says that the unit is Out of service, so its due date waits. Say which is right." : "";
            rows.Add(new SiteReportRow(down.Tone == "Neutral" ? "Info" : down.Tone, (r.Unit is null ? Units.MakeModelLabel(unit) + ": " : "") + down.Mark.Text + "." + due,
                canAnswer ? "Answer…" : null, canAnswer ? new RelayCommand(() => SiteReportAnswers.Answer(ReportHost, unit, down)) : null));
        }

        foreach (var change in r.SiteReports.UnitChanges)
        {
            var old = r.Unit is null && change.UnitId is { } id ? r.AllSiteUnits.FirstOrDefault(u => u.id == id) : null;
            rows.Add(new SiteReportRow("Info", string.Join(" · ", new[]
                {
                    change.Title, change.NewUnit?.Detail, old is null ? null : $"{(change.NewUnit is null ? "" : "replaces ")}{Units.MakeModelLabel(old)}", change.PreferredText,
                    $"reported by {change.CreatedByName ?? "the site"}", change.Note.NullIfBlank()
                }.OfType<string>()),
                canAnswer ? "Accept" : null, canAnswer ? new RelayCommand(() => SiteReportAnswers.Accept(ReportHost, change)) : null));
        }

        return rows;
    }

    /// <summary>The header's chip of a unit that its site marked.</summary>
    private static IEnumerable<WorkspaceBadge> DownBadges(WorkspaceRecordData r) => r.Unit is null ? [] : r.SiteReports.Down.Where(d => d.NeedsAnswer)
        .Select(d => WorkspaceBadge.Of(d.State == UnitDownState.ReportedDown ? StatusBadgeCell.Fail : StatusBadgeCell.Accent, d.Short));

    /// <summary>The site's Visit ratings card; none before the first rating. The sums per physicist open from it, for those who may see them.</summary>
    private OverviewCard? RatingsCard(WorkspaceRecordData r)
    {
        if (r.SiteReports.Ratings.Count == 0) return null;
        var items = r.SiteReports.Ratings.Take(3).Select(v => new OverviewItem(v.Comment.NullIfBlank() ?? "No comment",
            $"Visit of {v.VisitDate.ToIsoDay()} · {v.RatedByName ?? "the site"}", WorkspaceBadge.Of(v.Stars <= 2 ? StatusBadgeCell.Warning : StatusBadgeCell.Pass, v.StarsText),
            new RelayCommand(() => VisitRatingsViewModel.Open(Dialog, r.Site.SiteID, r.Site.Name)))).ToList();
        return ListCard("Visit ratings", r.SiteReports.Ratings.Count.Plural("rating"), items, "", new RelayCommand(() => VisitRatingsViewModel.Open(Dialog, r.Site.SiteID, r.Site.Name)));
    }
}
