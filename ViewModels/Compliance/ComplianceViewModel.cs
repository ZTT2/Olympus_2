using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>
/// The Compliance page (QoL D4): one tab for each kind of record that keeps the practice and its people in order. The tabs are Credentials, Continuing education, Lead aprons,
/// Safety notices, Badge doses, Training, Inspections, Standards, Skills, Forms and Radiation Safety (B3 G4, six parts in one tab). The site group chosen at the top limits every tab that lists sites, and every number on a tab follows it.
/// Staff open it; a trainee has the Logbook page instead, and a client account has neither.
/// </summary>
public sealed partial class ComplianceViewModel : PageViewModel
{
    public const string Title = "Compliance";

    public const string Lead = "Credentials, lead aprons, safety notices, badge doses, training, inspections, standards, skills and radiation safety, in one place.";

    public SiteGroupChoice GroupChoice { get; } = new();

    public ObservableCollection<ComplianceTabViewModel> Tabs { get; } = [];

    [ObservableProperty] private int _selectedTabIndex;

    public ComplianceViewModel()
    {
        Tabs.Add(new CredentialsTabViewModel());
        Tabs.Add(new EducationTabViewModel());
        Tabs.Add(new ApronsTabViewModel());
        Tabs.Add(new NoticesTabViewModel());
        Tabs.Add(new BadgesTabViewModel());
        Tabs.Add(new TrainingTabViewModel());
        Tabs.Add(new InspectionsTabViewModel());
        Tabs.Add(new StandardsTabViewModel());
        Tabs.Add(new SkillsTabViewModel());
        Tabs.Add(new FormsTabViewModel());
        Tabs.Add(new RadiationSafetyTabViewModel());   // B3 G4: incidents, NM surveys, waste decay, MR implants, technique charts, scatter maps
        GroupChoice.Use(Models.HealthSystemTree.Read());
        GroupChoice.Changed += Refresh;
        Refresh();
    }

    /// <summary>Opens the tab with this title (a notice or the Dashboard sends the person there).</summary>
    public void Show(string tabTitle)
    {
        var index = Tabs.ToList().FindIndex(t => t.Title == tabTitle);
        if (index < 0) index = Tabs.ToList().FindIndex(t => t is RadiationSafetyTabViewModel group && group.Show(tabTitle));
        if (index >= 0) SelectedTabIndex = index;
    }

    [RelayCommand]
    private void Refresh()
    {
        foreach (var tab in Tabs)
        {
            tab.Sites = GroupChoice.Sites;
            tab.Reload();
        }
    }
}
