namespace Olympus_2.ViewModels;

/// <summary>What the shell reads of the Site Workspace (SHL-01, SHL-05): the record on screen, for its breadcrumb and recent sites.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The site (and unit) of the record on screen; null on the site cards or with no record.</summary>
    public (int SiteId, int? UnitId)? ShownRecord =>
        IsWorkspaceOpen && HasRecord && _record?.Site.SiteID is { } siteId ? (siteId, _record.Unit?.id) : null;

    /// <summary>The site cards (the breadcrumb's "Site Workspace").</summary>
    public void ShowAllSites() => IsSitePickerOpen = true;
}
