using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// Settings › Sidebar pages (SET.15): the pages the account hid from the sidebar, the order of the pages within each sidebar
/// section (by route), and whether the sidebar starts folded. Hidden pages still open from search and links.
/// </summary>
public sealed class SidebarLayout
{
    public List<string> Hidden { get; set; } = new();
    public List<string> Order { get; set; } = new();
    public bool StartCollapsed { get; set; }

    public bool IsDefault => Hidden.Count == 0 && Order.Count == 0 && !StartCollapsed;

    public SidebarLayout Copy() => new() { Hidden = Hidden.ToList(), Order = Order.ToList(), StartCollapsed = StartCollapsed };

    /// <summary>
    /// <paramref name="routes"/> (one sidebar section, in the order the sidebar lists them) in this layout's order: routes it orders
    /// first, in its order; the rest after them in their own order.
    /// </summary>
    public IReadOnlyList<string> Sort(IReadOnlyList<string> routes)
    {
        var at = Order.Select((r, i) => (r, i)).GroupBy(p => p.r, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().i, StringComparer.Ordinal);
        return routes.Select((r, i) => (r, i)).OrderBy(p => at.TryGetValue(p.r, out var o) ? o : Order.Count + p.i).Select(p => p.r).ToList();
    }
}

/// <summary>One page of the sidebar as Settings › Sidebar pages lists it.</summary>
public sealed record SidebarPage(string Route, string Title, string Section);

/// <summary>The sidebar's pages by section (the routes of <c>Views/HomeView.axaml</c>), for Settings › Sidebar pages.</summary>
public static class SidebarPages
{
    public const string Work = "Work";
    public const string AcrossAllSites = "Across all sites";
    public const string Practice = "Practice";
    public const string PhysicsTools = "Physics tools";
    public const string Education = "Education and training";
    public const string ClientApplications = "Client applications";

    public static IReadOnlyList<SidebarPage> Staff { get; } =
    [
        new("Dashboard", "Dashboard", Work), new("Boards", "Boards", Work), new("Messages", "Messages", Work),
        new("SiteWorkspace", "Site Workspace", Work),
        new("EquipmentManager", "Equipment Manager", AcrossAllSites), new("QualityControl", "QC", AcrossAllSites),
        new("FollowUps", "Follow-ups", AcrossAllSites), new("TestEquipment", "Test Equipment", AcrossAllSites),
        new("Shielding", "Shielding", AcrossAllSites), new("Dosimetry", "Dosimetry", AcrossAllSites),
        new("Compliance", "Compliance", Practice), new("HealthSystems", "Site Groups", Practice),
        new("ServiceAgreements", "Agreements", Practice),
        new("DicomViewer", "DICOM Viewer", PhysicsTools), new("Resource", "Resources", PhysicsTools),
        new("TestSuites", "Test Suites", PhysicsTools), new("ReportTemplates", "Report Templates", PhysicsTools),
        new("Simulation", "Sim Rad", Education), new("SimPhysics", "Sim Physics", Education), new("SimMed", "Sim Med", Education),
        new("Cbt", "CBT", Education)
    ];

    public static IReadOnlyList<SidebarPage> Trainee { get; } =
    [
        new("EquipmentManager", "Equipment Manager", PhysicsTools), new("DicomViewer", "DICOM Viewer", PhysicsTools),
        new("Resource", "Resources", PhysicsTools),
        new("Simulation", "Sim Rad", Education), new("SimPhysics", "Sim Physics", Education), new("SimMed", "Sim Med", Education),
        new("Cbt", "CBT", Education), new("Logbook", "Logbook", Education)
    ];

    public static IReadOnlyList<SidebarPage> Client { get; } =
    [
        new("ClientDashboard", "Client Dashboard", ClientApplications), new("ClientReportViewer", "Client Report Viewer", ClientApplications),
        new("Messages", "Messages", ClientApplications), new("DailyQc", "Daily QC", ClientApplications)
    ];

    /// <summary>The pages an account sees in its sidebar (administrator pages only for administrators).</summary>
    public static IReadOnlyList<SidebarPage> For(Models.User? user)
    {
        if (user is null) return [];
        if (user.CanUsePhysicistApplications)
            return user.IsAdministrator ? Staff : Staff.Where(p => p.Route is not ("TestSuites" or "ReportTemplates")).ToList();
        return Models.ClientAccess.IsClient(user) ? Client : Trainee;
    }
}

/// <summary>
/// Each account's <see cref="SidebarLayout"/> on this computer: <c>sidebar.json</c> in the data folder (local, never synced).
/// <see cref="Changed"/> lets the shell's sidebar follow a change at once.
/// </summary>
public sealed class SidebarLayoutStore(Func<string> path) : AccountStateStore<SidebarLayout>(path, FileName)
{
    public const string FileName = "sidebar.json";

    public static SidebarLayoutStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));

    /// <summary>A layout was saved (the account's ID).</summary>
    public static event Action<int>? Changed;

    /// <summary>Saves and tells the sidebar; false (logged) when it can't be written.</summary>
    public bool SaveAndNotify(int userId, SidebarLayout layout)
    {
        if (!Save(userId, layout)) return false;
        Changed?.Invoke(userId);
        return true;
    }
}
