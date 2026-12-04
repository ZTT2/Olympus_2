using System;
using Avalonia.Threading;

namespace Olympus_2.Services;

/// <summary>
/// "Open in Site Workspace" from another page (a site or unit name in a Follow-ups or Dosimetry detail pane, an Equipment
/// Manager site card, a search hit; D237): the shell (<c>HomeViewModel</c>, which lives as long as the app) sets
/// <see cref="OpenHandler"/> and goes to the Site Workspace page with that site, or that unit of the site, selected. One
/// handler (the newest shell), so a shell made again (a test) never leaves an old one listening. Until the page exists the
/// handler is null and a call does nothing; callers hide their link while <see cref="IsAvailable"/> is false.
/// </summary>
public static class SiteWorkspaceNavigator
{
    /// <summary>Called on the UI thread with the site id and an optional unit id; set by the shell.</summary>
    public static Action<int, int?>? OpenHandler { get; set; }

    /// <summary>True when a shell listens, so a link to the workspace can be shown.</summary>
    public static bool IsAvailable => OpenHandler is not null;

    /// <summary>Asks the shell to open the site (and the unit, when given); may be called from any thread.</summary>
    public static void Open(int siteId, int? unitId = null)
    {
        if (siteId <= 0) return;
        if (Dispatcher.UIThread.CheckAccess()) OpenHandler?.Invoke(siteId, unitId);
        else Dispatcher.UIThread.Post(() => OpenHandler?.Invoke(siteId, unitId));
    }
}
