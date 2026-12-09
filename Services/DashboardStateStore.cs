using System;
using System.Collections.Generic;
using System.IO;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// One account's Dashboard on this computer: its card layout (DSH-24: the chart cards it hid and their order), the last tile
/// counts it saw (DSH-28: painted at once on the next open while the page reads again) and a daily history of the tile counts
/// (DSH-04: each tile's sparkline and "since last month" line).
/// </summary>
public sealed class DashboardUserState
{
    /// <summary>Titles of the chart cards hidden with Customise.</summary>
    public List<string> HiddenCards { get; set; } = new();

    /// <summary>Titles of the chart cards in the account's order; cards not listed follow in the default order.</summary>
    public List<string> CardOrder { get; set; } = new();

    /// <summary>The tile counts of the last All sites read, and when it was taken.</summary>
    public DashboardDay? Snapshot { get; set; }

    /// <summary>One entry per day the Dashboard was read (All sites), oldest first, at most <see cref="DashboardTrend.HistoryDays"/> days.</summary>
    public List<DashboardDay> History { get; set; } = new();
}

/// <summary>
/// Keeps each account's <see cref="DashboardUserState"/> in <c>dashboard.json</c> in the data folder (<see cref="AccountStateStore{T}"/>:
/// local to this computer, never synced).
/// </summary>
/// <param name="path">The file; read each time, so the store follows the data folder in use.</param>
public sealed class DashboardStateStore(Func<string> path) : AccountStateStore<DashboardUserState>(path, FileName)
{
    public const string FileName = "dashboard.json";

    /// <summary>The store in the data folder in use (<see cref="GlobalConfig.appFolder"/>).</summary>
    public static DashboardStateStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}
