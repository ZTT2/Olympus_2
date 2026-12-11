using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Shielding page's cross-site lens (SHD-01): the page opens on every design at every site (<see cref="Lens"/>) instead of the
/// site picker. Selecting a row selects its site, unit and design in the page's own site view without showing it, so the design
/// summary beside the list and every design and verification action work on it. The site view (site band, units, designs) stays
/// reachable from the row menu (Show Units and Designs) and its All sites goes back to the lens.
/// </summary>
public partial class ShieldingViewModel : IKeptPage
{
    private ShieldingLensViewModel? _lens;

    /// <summary>The designs, verifications and rooms across all sites.</summary>
    public ShieldingLensViewModel Lens => _lens ??= new ShieldingLensViewModel(this);

    /// <summary>The verification to select once the selected design's verifications have loaded (a Verifications view row).</summary>
    private int? _selectVerificationAfterLoad;

    /// <summary>The lens is on screen: no site opened in the site view and no design open in the editor.</summary>
    public bool IsLensOpen => IsSitePickerOpen && !IsDesignEditorOpen;

    partial void OnIsSitePickerOpenChanged(bool value) => OnPropertyChanged(nameof(IsLensOpen));

    partial void OnDesignEditorChanged(ShieldingDesignEditorViewModel? value) => OnPropertyChanged(nameof(IsLensOpen));

    /// <summary>Back on the page (kept between visits, FND-06): re-reads everything, keeping the filters, selection and view.</summary>
    public void RefreshOnReturn()
    {
        if (!IsDesignEditorOpen) LoadSource();
    }

    /// <summary>Reads every design and verification for the lens, with the designs on the lead-equivalent review list.</summary>
    private void LoadLens()
    {
        _ = Loading.Run("the shielding designs at every site", () =>
            {
                var review = CanReviewLeadEquivalents
                    ? LeadEquivalentReview.ScanAllDesigns().Select(e => e.DesignId).ToHashSet()
                    : new HashSet<int>();
                return (Sites: EquipmentManager.GetSites(), Units: EquipmentManager.GetUnits(), Designs: ShieldingManager.GetAllDesigns(),
                    Verifications: ShieldingVerificationManager.GetAll(), Review: review);
            },
            data => _ = Lens.Show(data.Sites, data.Units, data.Designs, data.Verifications, data.Review));
    }

    /// <summary>
    /// A lens row was selected: its site, unit and design are selected in the site view (which stays hidden), so the design summary
    /// shows it; <paramref name="verificationId"/> is selected in the summary's verifications once they load.
    /// </summary>
    internal void ShowLensSelection(ShieldingLensRow? row, int? verificationId = null)
    {
        if (row is null) return;
        SelectQuietly(row, verificationId);
    }

    private bool SelectQuietly(ShieldingLensRow row, int? verificationId = null)
    {
        var keepLens = IsSitePickerOpen;
        try
        {
            if (HasSiteFilter) ClearSiteFilter();
            if (SelectedSite?.SiteID != row.SiteId && !GroupedRows.Select(Source, SiteGroups, s => s.SiteID == row.SiteId)) return false;
            if (ShieldedModalitiesOnly && !ShieldingOptions.IsShielded(row.Unit.Modality)) ShieldedModalitiesOnly = false;

            _selectVerificationAfterLoad = verificationId;
            if (SelectedUnit?.id == row.UnitId)
            {
                if (DesignRows.FirstOrDefault(r => r.Design.DesignID == row.DesignId) is { } shown)
                {
                    if (SelectedDesign?.DesignID == row.DesignId) UpdateSelectedDesign();
                    else SourceDesign.RowSelection!.SelectedIndex = new IndexPath(DesignRows.IndexOf(shown));
                    return true;
                }

                _selectDesignAfterLoad = row.DesignId;
                RefreshDesigns();
                return true;
            }

            _selectDesignAfterLoad = row.DesignId;
            return GroupedRows.Select(SourceUnit, UnitGroups, u => u.id == row.UnitId);
        }
        finally
        {
            IsSitePickerOpen = keepLens;
        }
    }

    /// <summary>Opens a lens row's design in the editor (Enter, a room tile).</summary>
    internal void OpenLensDesign(ShieldingLensRow row)
    {
        ShieldingDesign? design = null;
        if (!Try("Shielding", () => design = ShieldingManager.GetDesign(row.DesignId), failure: "Could not load the design.") || design is null) return;
        SelectQuietly(row);
        OpenEditor(ShieldingEditorMode.View, row.Site, row.Unit, design, "Shielding design saved");
    }

    /// <summary>Opens a verification of the Verifications view in its editor.</summary>
    internal void OpenLensVerification(ShieldingVerificationLensRow row)
    {
        if (row.Verification.Id is not { } id) return;
        ShieldingDesign? design = null;
        ShieldingVerification? verification = null;
        if (!Try("Shielding verification", () =>
            {
                design = ShieldingManager.GetDesign(row.Design.DesignId);
                verification = ShieldingVerificationManager.Get(id);
            }, failure: "Could not load the verification.") || design is null || verification is null) return;
        SelectQuietly(row.Design, id);
        OpenVerificationEditor(row.Design.Site, row.Design.Unit, design, verification);
    }

    /// <summary>Starts a new design for a room (the lens's New Design, a room tile without a design).</summary>
    internal void NewDesignFor(Sites site, Units unit) => OpenEditor(ShieldingEditorMode.Create, site, unit, null, "Shielding design created");

    /// <summary>Shows the row's site with its units and designs (the page's site view).</summary>
    internal void ShowInSiteView(ShieldingLensRow row)
    {
        if (SelectQuietly(row)) IsSitePickerOpen = false;
    }

    internal void Notify(string title, string message) => NotifyUser(title, message, success: false);

    /// <summary>The New Design dialog from the lens: the site the Site chip names (null for none) is filled in.</summary>
    internal void ChooseRoomForNewDesign(string? siteName) =>
        ChooseRoomForNewDesign(siteName is null
            ? null
            : SiteList.FirstOrDefault(s => string.Equals(s.Name?.Trim(), siteName, System.StringComparison.CurrentCultureIgnoreCase)));
}
