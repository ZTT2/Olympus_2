using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Resources page: reference models, component catalogues and resources for each resource tab (a modality group or
/// General), and the regulations in a tab of their own (D381). The library is shown two ways by the page's View switch (the detail-pane rule): Library (search, a category tree and a reading view of
/// the selected entry) and Simple (modality tabs, a table per category and a pushed detail pane). Both views share the
/// tabs' lists and selection, so the selected entry carries over when the view changes.
/// </summary>
public partial class ResourceViewModel : PageViewModel
{
    public const string ModelsView = "Reference Models";
    public const string ComponentsView = "Components";
    public const string ResourcesView = "Documents";

    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Article), nameof(HeaderSummary))]
    private ModalityResourcesViewModel? _selectedTab;

    /// <summary>The View switch: Library (true, the default) or Simple.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSimpleView))]
    private bool _isLibraryView = true;

    protected override ToastManager? Toasts => Toast;

    /// <summary>The page's section on screen: 0 Reference Library (the two views), 1 Regulations (D381).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRegulations), nameof(IsReferenceLibrary))]
    private int _selectedSection;

    public bool IsRegulations => SelectedSection == 1;
    public bool IsReferenceLibrary => !IsRegulations;

    partial void OnSelectedSectionChanged(int value) => RaiseHeaderChanged();

    /// <summary>The Regulations tab: a page for Federal and for each state.</summary>
    public RegulationsViewModel Regulations { get; }

    public ObservableCollection<ModalityResourcesViewModel> Tabs { get; } = new();

    /// <summary>The Library view's search, tree and overview.</summary>
    public ResourceLibraryViewModel Library { get; }

    /// <summary>Which units use each reference model and how many have each catalogue entry fitted; read with the lists.</summary>
    public ReferenceUsage Usage { get; private set; } = ReferenceUsage.Empty;

    public ResourceViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<ReferenceModelEditorView, ReferenceModelEditorViewModel>();
        Dialog.Register<ReferenceComponentEditorView, ReferenceComponentEditorViewModel>();
        Dialog.Register<ResourceEditorView, ResourceEditorViewModel>();
        Dialog.Register<DocumentViewerView, DocumentViewerViewModel>();
        Dialog.Register<StandardFindingsView, StandardFindingsViewModel>();
        Dialog.Register<FleetExportView, FleetExportViewModel>();
        Dialog.Register<CompareModelsView, CompareModelsViewModel>();
        Dialog.Register<ShareDocumentView, ShareDocumentViewModel>();
        Dialog.Register<BulkModelEditView, BulkModelEditViewModel>();
        Dialog.Register<MergeModelsView, MergeModelsViewModel>();
        Dialog.Register<DocumentCollectionsView, DocumentCollectionsViewModel>();
        Dialog.Register<FieldPackView, FieldPackViewModel>();
        Toast = new ToastManager();

        foreach (var group in ModalityGroup.ResourceTabs)
            Tabs.Add(new ModalityResourcesViewModel(group, this));
        Library = new ResourceLibraryViewModel(this);
        Regulations = new RegulationsViewModel(this);
        foreach (var tab in Tabs)
            tab.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ModalityResourcesViewModel.CreateText))
                {
                    if (ReferenceEquals(tab, SelectedTab)) RaiseHeaderChanged();
                    return;
                }
                if (e.PropertyName == nameof(ModalityResourcesViewModel.CountsLine))
                {
                    if (ReferenceEquals(tab, SelectedTab)) OnPropertyChanged(nameof(HeaderSummary));
                    return;
                }
                if (e.PropertyName != nameof(ModalityResourcesViewModel.Article)) return;
                if (ReferenceEquals(tab, SelectedTab)) OnPropertyChanged(nameof(Article));
                Library.OnSelectionChanged();
            };
        SelectedTab = Tabs.FirstOrDefault();
        InitFilterBar();
        Reload();
    }

    /// <summary>The Simple view is shown (the other side of the View switch).</summary>
    public bool IsSimpleView
    {
        get => !IsLibraryView;
        set => IsLibraryView = !value;
    }

    /// <summary>The selected entry of the selected tab, as both views show it; null while nothing is selected.</summary>
    public ResourceArticleViewModel? Article => SelectedTab?.Article;

    /// <summary>The page header's count line: "X-Ray · 87 reference models · 2 components · 3 resources".</summary>
    public string HeaderSummary => SelectedTab?.CountsLine ?? string.Empty;

    partial void OnSelectedTabChanged(ModalityResourcesViewModel? value)
    {
        RaiseHeaderChanged();
        Library?.OnSelectedTabChanged();
    }

    partial void OnIsLibraryViewChanged(bool value)
    {
        // The Library's Performance averages section works the averages out on each selection only while it is shown.
        if (!value)
            foreach (var tab in Tabs) tab.IsPerformanceShown = false;
        Library.OnSelectionChanged();
    }

    /// <summary>The account <see cref="Usage"/> was read for (its linked units are limited to that account's sites).</summary>
    private int? _usageUserId;

    /// <summary>
    /// The page is a singleton: when it is shown for another account than the one its lists were read for, read them
    /// again so linked units never show another account's sites.
    /// </summary>
    public void ReloadIfAccountChanged()
    {
        if (Data.GlobalConfig.currentUser?.UserId == _usageUserId) return;
        OnPropertyChanged(nameof(CanEditStandardFindings));
        OnPropertyChanged(nameof(CanExportFleet));
        RaiseHeaderChanged();
        Usage = ReferenceUsage.Empty;
        foreach (var tab in Tabs) tab.RefreshArticle();
        Reload();
    }

    /// <summary>Shows an entry in the current view: selects its tab, its category and its row (the filter is cleared if it hides the row).</summary>
    public void Open(ModalityResourcesViewModel tab, object item)
    {
        SelectedTab = tab;
        tab.SelectItem(item);
    }

    /// <summary>The header's Standard Findings button: physicists and administrators (nobody signed in is the test suite).</summary>
    public bool CanEditStandardFindings => Data.GlobalConfig.currentUser is not { } user || ClientAccess.CanEdit(user);

    /// <summary>Opens the Standard Findings dialog: the practice's finding and recommendation text for the testing dialog.</summary>
    [RelayCommand]
    private void OpenStandardFindings()
    {
        if (!CanEditStandardFindings) return;
        Dialog.CreateDialog(new StandardFindingsViewModel(Dialog)).Dismissible().Show();
    }

    /// <summary>The detail pane's "Open in Library": the Library view, reading the selected entry.</summary>
    [RelayCommand]
    private void ShowInLibrary()
    {
        Library.SearchText = string.Empty;
        IsLibraryView = true;
    }

    /// <summary>Reloads every tab from the database.</summary>
    [RelayCommand]
    public void Reload()
    {
        var user = Data.GlobalConfig.currentUser;
        _usageUserId = user?.UserId;
        _ = Loading.Run("the reference models and resources",
            () => (Models: ReferenceDataManager.GetReferenceModels(), Resources: ReferenceDataManager.GetResources(),
                Components: ReferenceComponents.GetComponents(),
                Groups: HealthSystemTree.Read(),
                Regulations: Models.Compliance.Regulations.All(), Requirements: Models.Compliance.RegulatoryRequirements.All(),
                // Nobody signed in is the test suite (as CanChange); in the app a page is only reached signed in.
                Usage: ReferenceUsage.Load(user is null ? null : ClientAccess.VisibleSiteIds(user))),
            loaded =>
            {
                Usage = loaded.Usage;
                Library.GroupChoice.Use(loaded.Groups);
                foreach (var tab in Tabs)
                    tab.Load(loaded.Models.Where(m => string.Equals(m.Modality, tab.Name, StringComparison.OrdinalIgnoreCase)),
                        loaded.Resources.Where(r => string.Equals(r.Modality, tab.Name, StringComparison.OrdinalIgnoreCase)),
                        loaded.Components.Where(c => c.Kind == tab.ComponentKind));
                OnPropertyChanged(nameof(HeaderSummary));
                Library.Refresh();
                Regulations.Use(loaded.Regulations);
                Regulations.Requirements.Use(loaded.Requirements);
            });
    }
}
