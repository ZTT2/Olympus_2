using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>Sidebar section state, native search key cap, and auto-expand rules.</summary>
public partial class HomeViewModel
{
    /// <summary>Whether the collapsible Practice sidebar section is open.</summary>
    [ObservableProperty] private bool _isPracticeExpanded;

    /// <summary>The search shortcut as shown on the current OS (⌘K on macOS, Ctrl+K elsewhere).</summary>
    public string SearchKeyCap => KeyMap.Search.DisplayKeyText;

    private void ExpandSectionFor(ApplicationPageNames? page)
    {
        if (page is ApplicationPageNames.Compliance or ApplicationPageNames.HealthSystems or ApplicationPageNames.ServiceAgreements)
            IsPracticeExpanded = true;
        else if (page is ApplicationPageNames.DicomViewer or ApplicationPageNames.Resource
                 or ApplicationPageNames.TestSuites or ApplicationPageNames.ReportTemplates)
            IsPhysicsToolsExpanded = true;
        else if (page is ApplicationPageNames.Simulation or ApplicationPageNames.SimPhysics
                 or ApplicationPageNames.SimMed or ApplicationPageNames.Cbt or ApplicationPageNames.Logbook)
            IsEducationExpanded = true;
    }
}
