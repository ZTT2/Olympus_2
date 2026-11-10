using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Test Suites page (administrators only): the Suites tab and the Releases tab. Each tab is an observable
/// property so later steps can replace the placeholder with a child view model without renaming anything.
/// </summary>
public partial class TestSuitesViewModel : PageViewModel
{
    /// <summary>The Suites tab's content (a placeholder until its view model exists).</summary>
    [ObservableProperty] private object? _suites;

    /// <summary>The Releases tab's content (a placeholder until its view model exists).</summary>
    [ObservableProperty] private object? _releases;

    /// <summary>Creates the page with empty tabs.</summary>
    public TestSuitesViewModel()
    {
    }
}
