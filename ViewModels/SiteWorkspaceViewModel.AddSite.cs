using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

// Add Site from the Site Workspace (the tree's header, the site cards, the "No sites yet" state): the Equipment Manager's Add
// Site dialog, then the new site opens in the workspace. Hidden for an account that cannot edit; the manager checks access too.
public partial class SiteWorkspaceViewModel
{
    /// <summary>The signed-in account may add sites (Add Site shows).</summary>
    public bool CanAddSite => ClientAccess.CanEdit(GlobalConfig.currentUser);

    /// <summary>Add Site for the site cards: null hides the cards' Add card and menu item for an account that cannot edit.</summary>
    public IRelayCommand? AddSiteIfAllowed => CanAddSite ? AddSiteCommand : null;

    [RelayCommand]
    private void AddSite()
    {
        if (!CanAddSite) return;
        var known = _tree?.Sites.Select(s => s.SiteID).ToHashSet() ?? new();
        var editor = new SiteEditorViewModel(Dialog, null) { OpenExisting = id => Show(id) };
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                NotifyUser("Site Manager", "Site added");
                var added = EquipmentManager.GetSites().Where(s => s.SiteID is { } id && !known.Contains(id))
                    .OrderByDescending(s => s.SiteID).FirstOrDefault();
                if (added?.SiteID is { } siteId) Show(siteId);   // reads the tree again and opens the new site
                else Reload();
            })
            .Show();
    }
}
