using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The unit inventory of the visit (Q27): the Choose units step asks first whether the site's units are all still there, and says how far
/// the check is. After it, the units to choose from are the register's new ones.
/// </summary>
public sealed partial class SiteSurveyViewModel
{
    /// <summary>The line above the units: not started, how far it is, or what the finished check found.</summary>
    [ObservableProperty] private string _unitInventoryText = "Are all units still here? Check them before you start.";

    /// <summary>Test seam: the check opened last.</summary>
    internal UnitInventoryViewModel? OpenCheck { get; private set; }

    [RelayCommand]
    private void CheckUnits()
    {
        if (!CanEdit) return;
        Message = Attempt(() => OpenCheck = UnitInventoryViewModel.Open(InnerDialog, Site, Day, CheckFinished, ReadUnitInventory), "Could not read the site's units.");
    }

    /// <summary>Reads how far an unfinished check is (it may come from before the visit was closed).</summary>
    private void ReadUnitInventory()
    {
        if (GlobalConfig.currentUser?.UserId is not { } account || UnitInventoryStore.Default.Find(account, Site.SiteID ?? 0, Day) is not { } draft) return;
        UnitInventoryText = $"Unit check: {draft.Answers.Count} of {Choices.Count.Plural("unit")} checked. The register does not change until you finish it.";
    }

    private void CheckFinished(UnitInventoryResult result)
    {
        UnitInventoryText = $"Units checked: {result.Text}. The register is up to date.";
        Refresh();
        if (IsChoosing) ShowChoices();
        if (result.Skipped.Count > 0) Message = string.Join(" ", result.Skipped.Distinct());
    }
}
