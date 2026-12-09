using System.Collections.Generic;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels.Tour;

/// <summary>
/// One step of the first-run tour: the control it points at (<paramref name="Target"/>, the control's <c>Name</c> in
/// <paramref name="View"/>, a file of <c>Views/</c> without its extension), the page to open first (null: stay on the page shown),
/// and the callout's title and text.
/// </summary>
public sealed record TourStep(string Target, string View, ApplicationPageNames? Page, string Title, string Text);

/// <summary>
/// The first-run tour's steps (glossary "First-run tour"): one catalogue for administrators and physicists and a short one for
/// client accounts. <c>TourStepsTests</c> check that every target name exists in its view.
/// </summary>
public static class TourSteps
{
    public static readonly IReadOnlyList<TourStep> Physicist = new TourStep[]
    {
        new("SidebarDashboard", "HomeView", ApplicationPageNames.Dashboard, "Dashboard",
            "Your start page: what needs attention (overdue and due units, follow-ups, calibrations), your worklist and the schedule."),
        new("MyOpenDraftsPanel", "DashboardView", ApplicationPageNames.Dashboard, "My open drafts",
            "Test sessions you started and have not finished, newest first. Resume picks one up where you left it. Shown once you have a draft."),
        new("SidebarEquipmentManager", "HomeView", null, "Equipment Manager",
            "Every site and unit: details, test results, reports, shielding designs and documents. New tests start here."),
        new("PlanVisitButton", "EquipmentManagerView", ApplicationPageNames.EquipmentManager, "Plan Visit and Start Survey",
            "Choose a site, then Plan Visit lists every unit due there, most urgent first. Start Survey in that dialog tests them one after another and signs them together."),
        new("SidebarSiteWorkspace", "HomeView", null, "Site Workspace",
            "Everything stored about one site or unit on one screen: tests, reports, documents, follow-ups and the floor plan."),
        new("SidebarFollowUps", "HomeView", null, "Follow-ups",
            "Failed tests and recommendations that still need action, by site and severity, until they are resolved."),
        new("SearchBox", "HomeView", null, "Search (Ctrl+K)",
            "Find a site, unit, serial number, test or the text of an attached document from any page, or type a page or action name."),
        new("NotificationButton", "HomeView", null, "Notifications",
            "The bell counts what needs you: units due, calibrations, escalated follow-ups, expiring site documents, your tasks and QC out of limit."),
        new("AccountButton", "HomeView", null, "Settings",
            "Your account menu: Settings (theme, profile, password, notifications), Sign out and Exit. Take the Tour Again is in Settings."),
    };

    public static readonly IReadOnlyList<TourStep> Client = new TourStep[]
    {
        new("SidebarClientDashboard", "HomeView", ApplicationPageNames.ClientDashboard, "Client Dashboard",
            "Your sites' units: what is overdue and due, planned visits and open follow-ups. Double-click a row to see it in the Client Report Viewer."),
        new("WaitingPanel", "ClientDashboardView", ApplicationPageNames.ClientDashboard, "Waiting on you",
            "Follow-ups to answer and reports to acknowledge, each with its one button. Nothing here means nothing needs you."),
        new("Tabs", "ClientDashboardView", ApplicationPageNames.ClientDashboard, "Units, visits, reports and requests",
            "One tab each, with a count. Ask for a visit with Request a Visit at the top, or select a unit and use Request a Retest."),
    };

    /// <summary>The tour for an account: the physicist tour for administrators and physicists, the client tour for client accounts, none for trainees.</summary>
    public static IReadOnlyList<TourStep> For(User? user) => user switch
    {
        null or { IsTrainee: true } => [],
        { CanUsePhysicistApplications: true } => Physicist,
        _ => Client,
    };
}
