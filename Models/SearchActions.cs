using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Models;

/// <summary>What a search action does when it is opened (the shell carries it out: <c>HomeViewModel.RunSearchAction</c>).</summary>
public enum SearchActionKind
{
    GoToPage,
    OpenUnit,
    NewTest,
    OpenSiteWorkspace,
    PlanVisit,
    StartSurvey,
    AddSite,
    NewTask,
    SignOut,

    /// <summary>A scanned instrument label (<see cref="RecordLinks"/>): the instrument on the Test Equipment page.</summary>
    OpenInstrument,

    /// <summary>A scanned unit label (QC.18, <see cref="Qc.QcLabelScan"/>): the unit's QC, Daily QC for a technologist.</summary>
    RecordQc,

    /// <summary>Monitor display patterns (B3.04): the pattern window for a quick look at a reading monitor, from the search box.</summary>
    MonitorPatterns
}

/// <summary>One search action: what to do, and the page, site, unit or test instrument it is for.</summary>
public sealed record SearchAction(SearchActionKind Kind, ApplicationPageNames? Page = null, int? SiteId = null, int? UnitId = null, int? InstrumentId = null);

/// <summary>A page the search box can go to, with the label the sidebar (or account menu) gives it and who may open it.</summary>
public sealed record SearchActionPage(ApplicationPageNames Page, string Label, Func<User?, bool> CanOpen);

/// <summary>
/// The actions the search box (Ctrl+K) lists below its sites, units and tests: Go to a page, Add Site, New task and Sign out, and
/// for each matching site or unit Plan Visit, Start survey, Open in Site Workspace, Open in Equipment Manager and New Test. Only actions the
/// account may carry out are listed: the same checks as the sidebar and the pages (clients get no action that writes). Matching
/// is like <see cref="GlobalSearch"/>: every word typed must appear in the action's words or in its site's or unit's fields.
/// Pure: building and filtering read nothing but the index and the account.
/// </summary>
public static class SearchActions
{
    public const int DefaultLimit = 8;

    /// <summary>The caption above the first search action in the results.</summary>
    public const string GroupCaption = "Actions";

    /// <summary>Site and unit actions are offered for this many matching sites and units at most.</summary>
    private const int EntityLimit = 3;

    private static bool Physicist(User? u) => u?.CanUsePhysicistApplications == true;
    private static bool Education(User? u) => u?.CanUseEducationApplications == true;
    private static bool Administrator(User? u) => u?.IsAdministrator == true;
    private static bool ClientPage(User? u) => u is { IsTrainee: false };

    /// <summary>
    /// Every page of the sidebar and the account menu, in sidebar order, with the check its <c>HomeViewModel.GoTo…</c> command
    /// makes. The sidebar's own <c>IsVisible</c> rules hide the same pages.
    /// </summary>
    public static readonly IReadOnlyList<SearchActionPage> Pages = new SearchActionPage[]
    {
        new(ApplicationPageNames.Dashboard, "Dashboard", Physicist),
        new(ApplicationPageNames.Boards, "Boards", Physicist),
        new(ApplicationPageNames.EquipmentManager, "Equipment Manager", Physicist),
        new(ApplicationPageNames.SiteWorkspace, "Site Workspace", Physicist),
        new(ApplicationPageNames.QualityControl, "QC", Physicist),
        new(ApplicationPageNames.FollowUps, "Follow-ups", Physicist),
        new(ApplicationPageNames.HealthSystems, "Site Groups", Physicist),
        new(ApplicationPageNames.ServiceAgreements, "Agreements", Physicist),
        new(ApplicationPageNames.TestEquipment, "Test Equipment", Physicist),
        new(ApplicationPageNames.Shielding, "Shielding", Physicist),
        new(ApplicationPageNames.Dosimetry, "Dosimetry", Physicist),
        new(ApplicationPageNames.DicomViewer, "DICOM Viewer", Education),
        new(ApplicationPageNames.Resource, "Resources", Education),
        new(ApplicationPageNames.TestSuites, "Test Suites", Administrator),
        new(ApplicationPageNames.ReportTemplates, "Report Templates", Administrator),
        new(ApplicationPageNames.Simulation, "Sim Rad", Education),
        new(ApplicationPageNames.SimPhysics, "Sim Physics", Education),
        new(ApplicationPageNames.SimMed, "Sim Med", SimMedAccess.CanOpen),
        new(ApplicationPageNames.Cbt, "CBT", Education),
        new(ApplicationPageNames.ClientDashboard, "Client Dashboard", ClientPage),
        new(ApplicationPageNames.ClientReportViewer, "Client Report Viewer", ClientPage),
        new(ApplicationPageNames.DailyQc, "Daily QC", static u => u?.IsDailyQcTechnologist == true),
        new(ApplicationPageNames.Messages, "Messages", static u => u is { IsTrainee: false }),
        new(ApplicationPageNames.Compliance, "Compliance", Physicist),
        new(ApplicationPageNames.Logbook, "Logbook", static u => u is { IsTrainee: true }),
        new(ApplicationPageNames.Settings, "Settings", static _ => true),
        new(ApplicationPageNames.Admin, "Administration", Administrator),
    };

    /// <summary>The actions that need no site or unit, for this account.</summary>
    public static List<(SearchHit Hit, string[] Fields)> General(User? user)
    {
        var list = new List<(SearchHit, string[])>();
        if (user is null) return list;
        foreach (var page in Pages.Where(p => p.CanOpen(user)))
            list.Add(Entry($"Go to {page.Label}", "Page", new SearchAction(SearchActionKind.GoToPage, page.Page), "go to open page", page.Label));
        if (ClientAccess.CanEdit(user))
        {
            list.Add(Entry("Add Site", "Equipment Manager", new SearchAction(SearchActionKind.AddSite), "add new create site"));
            list.Add(Entry("New task", "Dashboard calendar", new SearchAction(SearchActionKind.NewTask), "new add create task calendar schedule"));
        }
        if (ClientAccess.CanTest(user))
            list.Add(Entry("Monitor display patterns", "Tools", new SearchAction(SearchActionKind.MonitorPatterns), "monitor display patterns tg18 tg270 test pattern reading room workstation qc"));
        list.Add(Entry("Sign out", user.DisplayName ?? string.Empty, new SearchAction(SearchActionKind.SignOut), "sign out log logout"));
        return list;
    }

    /// <summary>The actions for one site or unit hit, for this account (none for a test, or for a client).</summary>
    public static List<(SearchHit Hit, string[] Fields)> For(SearchHit hit, User? user)
    {
        var list = new List<(SearchHit, string[])>();
        if (!ClientAccess.CanEdit(user) || hit.SiteId is not { } siteId) return list;
        switch (hit.Kind)
        {
            case SearchHit.Site:
                list.Add(Entry($"Plan Visit at {hit.Title}", hit.Subtitle, new SearchAction(SearchActionKind.PlanVisit, SiteId: siteId), "plan visit"));
                list.Add(Entry($"Start survey at {hit.Title}", hit.Subtitle, new SearchAction(SearchActionKind.StartSurvey, SiteId: siteId),
                    "start survey visit testing"));
                list.Add(Entry($"Open {hit.Title} in Site Workspace", hit.Subtitle,
                    new SearchAction(SearchActionKind.OpenSiteWorkspace, SiteId: siteId), "open site workspace"));
                break;
            case SearchHit.Unit when hit.UnitId is { } unitId:
                list.Add(Entry($"New Test for {hit.Title}", hit.Subtitle,
                    new SearchAction(SearchActionKind.NewTest, SiteId: siteId, UnitId: unitId), "new test start testing"));
                list.Add(Entry($"Open {hit.Title} in Equipment Manager", hit.Subtitle,
                    new SearchAction(SearchActionKind.OpenUnit, SiteId: siteId, UnitId: unitId), "open equipment manager"));
                break;
        }
        return list;
    }

    /// <summary>
    /// The actions matching the query: general ones first, then those of the first matching sites and units of the index
    /// (null while the index is not read: general actions only).
    /// </summary>
    public static List<SearchHit> Find(SearchIndex? index, string? query, User? user, int limit = DefaultLimit)
    {
        var words = GlobalSearch.Words(query);
        if (words.Length == 0 || user is null) return new List<SearchHit>();
        bool Matches(string[] fields) => words.All(w => fields.Any(f => f.Contains(w, StringComparison.Ordinal)));

        var found = General(user).Where(e => Matches(e.Fields)).Select(e => e.Hit).ToList();
        if (index is not null && ClientAccess.CanEdit(user))
        {
            var entities = 0;
            foreach (var (hit, fields) in index.Entries.Where(e => !e.Hit.Archived))
            {
                if (found.Count >= limit || entities >= EntityLimit) break;
                if (hit.Kind is not (SearchHit.Site or SearchHit.Unit)) continue;
                // A word must name the site or unit itself: "new test" alone offers no unit's New Test.
                if (!words.Any(w => fields.Any(f => f.Contains(w, StringComparison.Ordinal)))) continue;
                var actions = For(hit, user)
                    .Where(a => Matches(a.Fields.Concat(fields).ToArray()))
                    .Select(a => a.Hit).ToList();
                if (actions.Count == 0) continue;
                entities++;
                found.AddRange(actions);
            }
        }
        var list = found.Take(Math.Max(1, limit)).ToList();
        if (list.Count > 0) list[0] = list[0] with { GroupHeader = GroupCaption };
        return list;
    }

    private static (SearchHit, string[]) Entry(string title, string subtitle, SearchAction action, params string[] words) =>
        (new SearchHit(SearchHit.ActionKind, title, subtitle, 0, action.SiteId, action.UnitId) { Action = action },
            words.Append(title).Select(w => w.ToLowerInvariant()).ToArray());
}
