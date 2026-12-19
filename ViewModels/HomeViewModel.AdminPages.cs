using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Openers for the education and administration pages.</summary>
public partial class HomeViewModel
{
    [RelayCommand]
    private void GoToResources()
    {
        if (!CanOpenEducationApplications) return;
        Open(ApplicationPageNames.Resource, "Resources");
    }

    /// <summary>
    /// The Admin page is only for access level 0. The account menu hides Administration for everyone else,
    /// and this check stops it opening any other way.
    /// </summary>
    public static bool CanOpenAdmin => Permissions.Has(GlobalConfig.currentUser, Permission.ManageAccounts);

    [RelayCommand]
    private void GoToAdmin()
    {
        if (!CanOpenAdmin) return;
        Open(ApplicationPageNames.Admin, "Administration");
    }

    /// <summary>Opens the Test Suites page (administrators only, like <see cref="CanOpenAdmin"/>).</summary>
    [RelayCommand]
    private void GoToTestSuites()
    {
        if (!CanOpenAdmin) return;
        Open(ApplicationPageNames.TestSuites, "Test Suites");
    }

    /// <summary>Opens the Report Templates page (administrators only, like <see cref="CanOpenAdmin"/>).</summary>
    [RelayCommand]
    private void GoToReportTemplates()
    {
        if (!CanOpenAdmin) return;
        Open(ApplicationPageNames.ReportTemplates, "Report Templates");
    }

    [RelayCommand]
    private void GoToSettings()
    {
        Open<SettingsViewModel>(ApplicationPageNames.Settings, "Settings", WireSettings);
    }
}
