using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Services.OfflinePack;

namespace Olympus_2.Services;

/// <summary>Settings › Text size and window › Field mode (SET.18), kept per computer in <c>display-settings.json</c>.</summary>
public sealed class FieldModeOptions
{
    /// <summary>Field mode is on: the laptop in the plant room.</summary>
    public bool On { get; set; }

    /// <summary>Larger click targets while on (the Accessibility switch's sizes).</summary>
    public bool LargeTargets { get; set; } = true;

    /// <summary>The Flat style while on (fewer effects: easier on the battery); the chosen style comes back when it is off.</summary>
    public bool FlatStyle { get; set; } = true;

    /// <summary>When turned on, prepare the offline pack of each site on tomorrow's tasks.</summary>
    public bool PrefetchTomorrow { get; set; } = true;

    public FieldModeOptions Copy() => (FieldModeOptions)MemberwiseClone();
}

/// <summary>
/// Field mode (SET.18): one switch for a laptop on site. Larger targets (<see cref="AccessibilityService.SetFieldMode"/>), the Flat
/// style in place of the chosen one (not saved over it) and, when turned on, the offline packs (shared block #24,
/// <see cref="OfflinePacks"/>) of the sites on the user's tasks for tomorrow. Off puts everything back.
/// </summary>
public static class FieldMode
{
    public const string FlatStyleName = "Flat";

    /// <summary>The options in force.</summary>
    public static FieldModeOptions Current { get; private set; } = new();

    /// <summary>Switches the running app to <paramref name="options"/> (does not save them). Call on the UI thread.</summary>
    public static void Apply(FieldModeOptions? options)
    {
        Current = (options ?? new FieldModeOptions()).Copy();
        AccessibilityService.SetFieldMode(Current.On && Current.LargeTargets);
        UiStyleService.Apply(StyleFor(Current, UiScaleService.Settings.Style));
    }

    /// <summary>The style in force: Flat while field mode asks for it, otherwise the chosen one.</summary>
    public static string StyleFor(FieldModeOptions options, string? chosen) =>
        options.On && options.FlatStyle ? FlatStyleName : UiStyleService.Normalize(chosen);

    /// <summary>The sites of <paramref name="tasks"/> on <paramref name="day"/> assigned to <paramref name="userId"/>, each once, in task order.</summary>
    public static IReadOnlyList<int> SitesFor(IEnumerable<CalendarTask> tasks, int userId, DateTime day) =>
        tasks.Where(t => t.IsScheduled && !t.IsCompleted && t.AssignedUserId == userId && t.WorkSiteId is not null && t.StartAt.Date <= day.Date && t.EndAt.Date >= day.Date)
            .OrderBy(t => t.StartAt)
            .Select(t => t.WorkSiteId!.Value)
            .Distinct()
            .ToList();

    /// <summary>
    /// Prepares the offline pack of each site on <paramref name="user"/>'s tasks for <paramref name="day"/> (tomorrow), one site
    /// after another. Returns each site's result; none when there are no such tasks.
    /// </summary>
    public static async Task<IReadOnlyList<(string Site, OfflinePackResult Result)>> PrefetchAsync(User user, DateTime day,
        IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        if (user.UserId is not { } userId) return [];
        var sites = await Task.Run(() => SitesFor(CalendarTaskRepository.GetTasksInRange(day.Date, day.Date, user), userId, day), cancel)
            .ConfigureAwait(false);
        var results = new List<(string, OfflinePackResult)>();
        foreach (var siteId in sites)
        {
            cancel.ThrowIfCancellationRequested();
            var (name, units) = await Task.Run(() => (EquipmentManager.GetSite(siteId)?.Name ?? "Site",
                EquipmentManager.GetUnitsOfSite(siteId).Where(u => u.id is not null && !u.IsRetired).ToList()), cancel).ConfigureAwait(false);
            progress?.Report($"Preparing {name}…");
            var scope = new OfflinePackScope(siteId, name, units.Select(u => u.id!.Value).ToList(),
                units.Select(u => u.Modality).OfType<string>().Distinct().ToList(), day.Date);
            results.Add((name, await OfflinePacks.PrepareAsync(scope, progress, cancel).ConfigureAwait(false)));
        }
        return results;
    }
}
