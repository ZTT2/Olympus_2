using System;
using System.IO;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>Where one account starts after signing in (Settings › Start page, SET-08).</summary>
public sealed class StartPageState
{
    public const string Dashboard = "Dashboard";
    public const string Boards = "Boards";
    public const string SiteWorkspace = "Site Workspace";

    /// <summary>Dashboard (the default), Boards or Site Workspace.</summary>
    public string StartOn { get; set; } = Dashboard;

    /// <summary>A stored value as one of the three choices; anything else is the Dashboard.</summary>
    public static string Normalize(string? value) => value is Boards or SiteWorkspace ? value : Dashboard;
}

/// <summary>
/// Keeps each account's <see cref="StartPageState"/> in <c>start-page.json</c> in the data folder (<see cref="AccountStateStore{T}"/>:
/// for the account on this computer, never synced). Physicists and administrators only: trainees and clients have one start page.
/// </summary>
public sealed class StartPageStore(Func<string> path) : AccountStateStore<StartPageState>(path, FileName)
{
    public const string FileName = "start-page.json";

    /// <summary>The store in the data folder in use (<see cref="GlobalConfig.appFolder"/>).</summary>
    public static StartPageStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));

    /// <summary>The page the account starts on (the Dashboard when nothing is stored).</summary>
    public string StartOn(int? userId) => userId is { } id ? StartPageState.Normalize(Load(id).StartOn) : StartPageState.Dashboard;
}
