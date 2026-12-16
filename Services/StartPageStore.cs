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

    /// <summary>Counts beside Messages, Follow-ups and Boards in the sidebar (SHL.07); on unless turned off.</summary>
    public bool SidebarCounts { get; set; } = true;

    /// <summary>At sign-in, offer to open the pages of the last session again (SHL.15); on unless turned off.</summary>
    public bool OfferResume { get; set; } = true;

    /// <summary>The offline readiness indicator beside the sync pill (SHL.16); on unless turned off.</summary>
    public bool OfflineReadiness { get; set; } = true;

    /// <summary>Each site, unit and test that opens gets a record tab of its own (Q32); off unless turned on.</summary>
    public bool RecordsInTabs { get; set; }

    /// <summary>The units opened last are on the taskbar button's menu (Q85); off unless turned on, because everybody at the computer can read them.</summary>
    public bool UnitsOnTaskbar { get; set; }

    /// <summary>The key for Quick capture in every program (Q85): one of <see cref="GlobalKeyChoice.All"/>, "Off", or null for the default.</summary>
    public string? CaptureKey { get; set; }

    /// <summary>The key that another program had, as it was told once; null when the key works.</summary>
    public string? CaptureKeyTaken { get; set; }

    /// <summary>The newest version whose What's New this account has had on this computer (Q24); null before 2.95.</summary>
    public string? SeenVersion { get; set; }

    /// <summary>The page on screen when the account last used Olympus on this computer (SHL.15): an ApplicationPageNames name, or null.</summary>
    public string? LastPage { get; set; }

    /// <summary>What the page showed then, for the offer's text ("CT 2 · Revolution EVO").</summary>
    public string? LastTitle { get; set; }

    /// <summary>The Site Workspace's site and unit then (local IDs on this computer), or null.</summary>
    public int? LastSiteId { get; set; }

    public int? LastUnitId { get; set; }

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
