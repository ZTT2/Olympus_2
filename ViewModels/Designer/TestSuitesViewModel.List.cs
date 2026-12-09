using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>The Test Suites page: the page header over the page tabs (TST-07, standards S1).</summary>
public partial class TestSuitesViewModel
{
    /// <summary>The page header's one-line lead.</summary>
    public const string Lead = "The tests each modality runs. Edit a draft, then publish it so a release can use it.";

    /// <summary>New suite (the page header's primary, Ctrl+N): the Suites tab's list with the New suite form open.</summary>
    [RelayCommand]
    private async Task NewSuiteAsync()
    {
        if (Screen != SuiteScreen.SuiteList && !await RequestScreenAsync(SuiteScreen.SuiteList)) return;
        PageTab = 0;
        List.IsNewSuiteOpen = true;
    }

    /// <summary>Reload (the page header's ⋯ and F5): reads the suite list, the releases and the test library again.</summary>
    [RelayCommand]
    private void ReloadAll()
    {
        List.Reload();
        Releases.Refresh();
        Library.Refresh();
    }

    /// <summary>The Versions screen of the selected suite (a suite row's ⋯ › Versions).</summary>
    [RelayCommand]
    private Task ShowVersionsAsync() => ShowScreenAsync(SuiteScreen.Versions);
}
