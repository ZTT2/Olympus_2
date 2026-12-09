using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The Phantoms and Simulated Units tabs' filter bar chips (SRD-03): Built-in and Mine (either one on narrows to it, both on shows
/// both), with their counts, and the "4 of 9 phantoms" result line while a filter is on.
/// </summary>
internal static class SimulationListFilters
{
    public const string BuiltIn = "BuiltIn";
    public const string Mine = "Mine";

    public static void AddSourceChips(FilterBarState filters)
    {
        filters.AddToggle(BuiltIn, PhantomRow.BuiltInSource);
        filters.AddToggle(Mine, PhantomRow.MineSource);
    }

    /// <summary>A row with this source passes the Built-in and Mine chips.</summary>
    public static bool KeepsSource(bool isBuiltIn, FilterQuery query)
    {
        var builtIn = query.IsOn(BuiltIn);
        var mine = query.IsOn(Mine);
        return (!builtIn && !mine) || (builtIn && isBuiltIn) || (mine && !isBuiltIn);
    }

    /// <summary>Sets the chips' counts from every row's source and the result line from what is shown.</summary>
    public static void ShowCounts(FilterBarState filters, IReadOnlyCollection<bool> builtInFlags, int shown, string noun)
    {
        filters.Chip(BuiltIn)!.Count = builtInFlags.Count(b => b);
        filters.Chip(Mine)!.Count = builtInFlags.Count(b => !b);
        filters.ResultText = filters.HasActiveFilters
            ? string.Create(CultureInfo.CurrentCulture, $"{shown} of {builtInFlags.Count.Plural(noun)}")
            : null;
    }
}
