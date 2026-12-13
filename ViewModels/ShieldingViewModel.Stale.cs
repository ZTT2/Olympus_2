using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Stale design after a unit swap (SHD.16): a banner on a replaced unit's design.</summary>
public partial class ShieldingViewModel
{
    /// <summary>"Needs review: this unit was replaced by …", or null.</summary>
    [ObservableProperty] private string? _staleDesignNotice;

    private void RefreshStaleDesignNotice()
    {
        var unit = SelectedUnit;
        RefreshActualUseNotice(SelectedDesign is { Status: "Approved" } ? LoadSelectedDesign() : null);   // SHD.05
        if (unit?.ReplacedByUnitID is not { } newId || SelectedDesign is null)
        {
            StaleDesignNotice = null;
            return;
        }

        var replacement = UnitList.FirstOrDefault(u => u.id == newId);
        StaleDesignNotice = LoadSelectedDesign() is { } design ? ShieldingStaleDesign.Notice(design, unit, replacement) : null;
    }
}
