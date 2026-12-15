using System;
using System.Linq;
using Olympus_2.Models.Planning;

namespace Olympus_2.ViewModels;

// Public holidays and time off on the 12-week horizon (Q14): a week that has any is shaded and says which days.
public partial class DashboardViewModel
{
    private PlanningDays _horizonDays = PlanningDays.Empty;

    private void LoadHorizonDays()
    {
        ShadeHorizon();   // at once from the last read: a change of scope builds the columns again
        if (Overview is not { Horizon.Count: > 0 } o) return;
        DateTime first = o.Horizon[0].WeekStart, last = o.Horizon[^1].WeekStart.AddDays(6);
        _ = Loading.Run("the public holidays and time off", () => PlanningDays.Read(first, last), days =>
        {
            _horizonDays = days;
            ShadeHorizon();
        });
    }

    private void ShadeHorizon() => HorizonMarks = HorizonMarks
        .Select(m => m.Day is { } monday ? m with { DaysText = _horizonDays.TextBetween(monday, monday.AddDays(6)) } : m).ToList();
}
