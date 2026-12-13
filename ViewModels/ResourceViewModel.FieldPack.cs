using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The header's Field Pack… (RES.17): a site's units' reference models and documents, ready to read without a network.</summary>
public partial class ResourceViewModel
{
    /// <summary>Field Pack is for staff (nobody signed in is the test suite).</summary>
    public bool CanMakeFieldPack => GlobalConfig.currentUser is not { } user || ClientAccess.CanEdit(user);

    [RelayCommand]
    private void OpenFieldPack()
    {
        if (!CanMakeFieldPack) return;
        FieldPackViewModel? pack = null;
        if (!Try("Field Pack", () => pack = FieldPackViewModel.Load(Dialog), failure: "Could not read the units and documents.") || pack is null) return;
        Dialog.CreateDialog(pack).Dismissible().Show();
    }
}
