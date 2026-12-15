using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>Survey Labels… on the visit's finish step (Q26): the stickers of the units signed on this visit, in one go.</summary>
public sealed partial class SiteSurveyViewModel
{
    /// <summary>Test seam: the labels dialog opened last.</summary>
    internal SurveyLabelsViewModel? Labels { get; private set; }

    [RelayCommand]
    private void SurveyLabels()
    {
        Message = null;
        if (Attempt(() =>
            {
                var units = EquipmentManager.GetUnits().Where(u => u.SiteID == Site.SiteID && !u.IsRetired).OrderBy(u => u.Modality).ThenBy(u => u.Room).ToList();
                Labels = SurveyLabelsViewModel.Open(Visit.InnerDialog, Site.Name ?? "Site", units, Day);
            }, "Could not read the signed tests.") is { } failure) Message = failure;
    }
}
