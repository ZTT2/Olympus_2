using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Planning;

namespace Olympus_2.ViewModels.Boards;

/// <summary>The shading of a day of the planning lane (Q14): a public holiday, or somebody's time off.</summary>
public sealed partial class WeekDayCell
{
    /// <summary>The holiday's name, then "Away: DR, LC"; empty on an ordinary day.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsShaded))] private string _shadeText = string.Empty;

    /// <summary>The same in full: "Public holiday: Christmas Day", "Away: Dana Reyes".</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))] private string? _shadeTip;

    public bool IsShaded => ShadeText.Length > 0;

    public void Shade(PlanningDays days)
    {
        var away = days.AwayOn(Date).Select(Initials).ToList();
        ShadeText = string.Join("\n", new[] { days.HolidayOn(Date), away.Count == 0 ? null : $"Away: {string.Join(", ", away)}" }.Where(t => t is not null));
        ShadeTip = days.TextFor(Date);
    }

    private static string Initials(string name) =>
        string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpperInvariant(p[0])));
}
