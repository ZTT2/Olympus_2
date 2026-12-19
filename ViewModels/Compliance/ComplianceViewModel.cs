using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>One expired, overdue or warning row surfaced in the Compliance Needs Attention summary.</summary>
public sealed record ComplianceAttentionItem(string SectionTitle, int TabIndex, ComplianceRow Row);

/// <summary>
/// The Compliance page (QoL D4): a vertical rail of lazy-loaded sections with live warning counts, plus a Needs Attention
/// triage view across every section. Radiation Safety (B3 G4) is one section with six parts of its own. The site group chosen at the top limits every section that lists sites.
/// Staff open it; a trainee has the Logbook page instead, and a client account has neither.
/// </summary>
public sealed partial class ComplianceViewModel : PageViewModel, ITabShortcutPage
{
    public const string Title = "Compliance";

    public const string Lead = "Credentials, lead aprons, safety notices, badge doses, training, inspections, standards, skills and radiation safety, in one place.";

    public SiteGroupChoice GroupChoice { get; } = new();

    public ObservableCollection<ComplianceTabViewModel> Tabs { get; } = [];

    public ObservableCollection<ComplianceAttentionItem> AttentionItems { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedTab))]
    private int _selectedTabIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowingTab))]
    private bool _showingAttention;

    public bool ShowingTab => !ShowingAttention;

    [ObservableProperty] private bool _attentionScanned;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTotalAttention), nameof(TotalAttentionText))]
    private int _totalAttentionCount;

    public bool HasTotalAttention => TotalAttentionCount > 0;
    public string TotalAttentionText => TotalAttentionCount.ToString(CultureInfo.InvariantCulture);

    public ComplianceTabViewModel SelectedTab => Tabs[Math.Clamp(SelectedTabIndex, 0, Tabs.Count - 1)];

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
        UpdateSelectionMarks();
        Refresh();
    }

    partial void OnSelectedTabIndexChanged(int value)
    {
        if (Tabs.Count == 0) return;
        ShowingAttention = false;
        UpdateSelectionMarks();
        SelectedTab.EnsureLoaded();
    }

    private void UpdateSelectionMarks()
    {
        for (var i = 0; i < Tabs.Count; i++)
            Tabs[i].IsSelected = !ShowingAttention && i == SelectedTabIndex;
    }

    /// <summary>Opens the tab with this title (a notice or the Dashboard sends the person there).</summary>
    public void Show(string tabTitle)
    {
        var index = Tabs.ToList().FindIndex(t => t.Title == tabTitle);
        if (index < 0) index = Tabs.ToList().FindIndex(t => t is RadiationSafetyTabViewModel group && group.Show(tabTitle));
        if (index >= 0)
        {
            ShowingAttention = false;
            SelectedTabIndex = index;
            UpdateSelectionMarks();
            SelectedTab.EnsureLoaded();
        }
    }

    public bool SelectTab(int index)
    {
        if (index < 0 || index >= Tabs.Count) return false;
        ShowingAttention = false;
        SelectedTabIndex = index;
        UpdateSelectionMarks();
        SelectedTab.EnsureLoaded();
        return true;
    }

    [RelayCommand]
    private void SelectSection(ComplianceTabViewModel? tab)
    {
        if (tab is null) return;
        var index = Tabs.IndexOf(tab);
        if (index >= 0) SelectTab(index);
    }

    [RelayCommand]
    private void ShowAttention()
    {
        AttentionItems.Clear();
        for (var i = 0; i < Tabs.Count; i++)
        {
            var tab = Tabs[i];
            tab.EnsureLoaded();
            foreach (var row in tab.Rows.Where(r => r.Tone == "Bad"))
                AttentionItems.Add(new ComplianceAttentionItem(tab.Title, i, row));
        }
        for (var i = 0; i < Tabs.Count; i++)
        {
            var tab = Tabs[i];
            foreach (var row in tab.Rows.Where(r => r.Tone == "Warn"))
                AttentionItems.Add(new ComplianceAttentionItem(tab.Title, i, row));
        }
        TotalAttentionCount = AttentionItems.Count;
        AttentionScanned = true;
        ShowingAttention = true;
        UpdateSelectionMarks();
    }

    [RelayCommand]
    private void OpenAttentionItem(ComplianceAttentionItem? item)
    {
        if (item is not null) SelectTab(item.TabIndex);
    }

    [RelayCommand]
    private void Refresh()
    {
        foreach (var tab in Tabs)
        {
            tab.Sites = GroupChoice.Sites;
            tab.Invalidate();
        }
        AttentionScanned = false;
        if (ShowingAttention) ShowAttention();
        else SelectedTab.EnsureLoaded();
    }
}
