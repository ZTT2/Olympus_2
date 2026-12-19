using System;
using System.Linq;
using Olympus_2.Models.Planning;

namespace Olympus_2.ViewModels;

// Public holidays and time off on the 12-week horizon (Q14): a week that has any is shaded and says which days.
public partial class DashboardViewModel
{
    /// <summary>"You cover for Dana Reyes until Fri 25 Dec": the line over the Dashboard's cards (Q16); null when the account covers for nobody.</summary>
    public string? CoverSummary => _inputs?.Cover.Summary is { } text ? text + ". Their sites, units, follow-ups and notices are in your lists, marked as cover." : null;

    /// <summary>The cover mark of a site: its own primary physicist's, else that of a unit there.</summary>
    private string? CoverOf(int siteId) => _inputs is not { Cover.IsEmpty: false } inputs ? null
        : inputs.Cover.MarkFor(inputs.Data.Sites.FirstOrDefault(s => s.SiteID == siteId)?.Owner)
          ?? inputs.Data.Units.Where(u => u.SiteID == siteId).Select(u => inputs.Cover.MarkFor(u.Owner)).FirstOrDefault(m => m is not null);

    private PlanningDays _horizonDays = PlanningDays.Empty;

    private void LoadHorizonDays()
    {
        ShadeHorizon();   // at once from the last read: a change of scope builds the columns again
        if (Overview is not { Horizon.Count: > 0 } o) return;
        DateTime first = o.Horizon[0].WeekStart, last = o.Horizon[^1].WeekStart.AddDays(6);
        _ = Loading.RunHeavy("the public holidays and time off", () => PlanningDays.Read(first, last), days =>
        {
            _horizonDays = days;
            ShadeHorizon();
        });
    }

    private void ShadeHorizon() => HorizonMarks = HorizonMarks
        .Select(m => m.Day is { } monday ? m with { DaysText = _horizonDays.TextBetween(monday, monday.AddDays(6)) } : m).ToList();
}
