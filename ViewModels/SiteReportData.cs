using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>What a site reported that its record shows (QoL D2): its units' down marks, its open unit changes and its visit ratings.</summary>
public sealed record SiteReportData(IReadOnlyList<UnitDownStatus> Down, IReadOnlyList<ClientRequest> UnitChanges, IReadOnlyList<VisitRating> Ratings)
{
    public static SiteReportData Empty { get; } = new([], [], []);

    /// <summary>Of a site (<paramref name="unitId"/> null) or of one of its units. Call it off the UI thread.</summary>
    public static SiteReportData Read(int siteId, IReadOnlyCollection<int> unitIds, int? unitId)
    {
        var down = UnitDownMarks.Current().Values.Where(d => unitIds.Contains(d.Mark.UnitId)).OrderByDescending(d => d.Mark.ReceivedDate).ToList();
        var changes = ClientRequests.Open().Where(r => r.IsUnitChange && r.SiteId == siteId && (unitId is null || r.UnitId == unitId)).ToList();
        return new SiteReportData(down, changes, unitId is null ? VisitRatings.Visible(GlobalConfig.currentUser, siteId) : []);
    }
}

/// <summary>A line about a site's report, with the one button that answers it: the Site Workspace's banners.</summary>
public sealed record SiteReportRow(string Tone, string Text, string? ActionText, IRelayCommand? Action);

/// <summary>
/// A unit that its site marked, on the Dashboard's Client requests card: "Example Optima 660: reported down by the site", who and when, and Answer.
/// </summary>
public sealed record DownMarkRow(Units Unit, string SiteName, UnitDownStatus Status)
{
    public string Title => $"{Units.MakeModelLabel(Unit)}: {Status.State switch { UnitDownState.ReportedDown => "reported down", UnitDownState.StillOutOfService => "is it out of service?", _ => "reported back in use" }}";
    public string Detail => string.Join(" · ", new[] { SiteName, Unit.Room.NullIfBlank() is { } room ? $"room {room}" : null, Status.Mark.Text }.Where(s => !string.IsNullOrEmpty(s)));
    public string StateText => Status.State switch { UnitDownState.ReportedDown => "Down", UnitDownState.StillOutOfService => "Check", _ => "Back" };
    public string Tone => Status.Tone;

    /// <summary>Every mark that waits for an answer, with its unit and site; units that are down first, the oldest first.</summary>
    public static IReadOnlyList<DownMarkRow> Read(IReadOnlyDictionary<int, Units> units, IReadOnlyDictionary<int, string> sites) =>
        UnitDownMarks.Current().Values.Where(d => d.NeedsAnswer && units.ContainsKey(d.Mark.UnitId))
            .Select(d => new DownMarkRow(units[d.Mark.UnitId], sites.GetValueOrDefault(units[d.Mark.UnitId].SiteID ?? 0, string.Empty), d))
            .OrderBy(r => r.Status.State).ThenBy(r => r.Status.Mark.ReceivedDate).ToList();
}
