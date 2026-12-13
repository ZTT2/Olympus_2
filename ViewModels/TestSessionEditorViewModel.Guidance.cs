using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>
/// TST.17: the Guidance switch of the Tests tab. On, each test card with a walkthrough shows an expandable hint (set-up, what to
/// watch out for, the step image). On by default for a trainee account, off for others; the switch shows only when a test has
/// guidance. The supervisor's sign-off per section is not part of it (an access-rule decision).
/// </summary>
public partial class TestSessionEditorViewModel
{
    [ObservableProperty] private bool _showTraineeGuidance = GlobalConfig.currentUser?.IsTrainee == true;

    partial void OnShowTraineeGuidanceChanged(bool value)
    {
        foreach (var test in Tests) test.RefreshGuidance();
    }

    /// <summary>A test of the dialog has a walkthrough to guide with: the Guidance switch shows.</summary>
    public bool HasAnyGuidance => Tests.Any(t => t.HasGuidanceContent);
}
