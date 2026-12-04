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
/// General), shown two ways by the page's View switch (the detail-pane rule): Library (search, a category tree and a reading view of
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
        Toast = new ToastManager();

        foreach (var group in ModalityGroup.ResourceTabs)
            Tabs.Add(new ModalityResourcesViewModel(group, this));
        Library = new ResourceLibraryViewModel(this);
        foreach (var tab in Tabs)
            tab.PropertyChanged += (_, e) =>
            {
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

    partial void OnSelectedTabChanged(ModalityResourcesViewModel? value) => Library?.OnSelectedTabChanged();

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
                // Nobody signed in is the test suite (as CanChange); in the app a page is only reached signed in.
                Usage: ReferenceUsage.Load(user is null ? null : ClientAccess.VisibleSiteIds(user))),
            loaded =>
            {
                Usage = loaded.Usage;
                foreach (var tab in Tabs)
                    tab.Load(loaded.Models.Where(m => string.Equals(m.Modality, tab.Name, StringComparison.OrdinalIgnoreCase)),
                        loaded.Resources.Where(r => string.Equals(r.Modality, tab.Name, StringComparison.OrdinalIgnoreCase)),
                        loaded.Components.Where(c => c.Kind == tab.ComponentKind));
                OnPropertyChanged(nameof(HeaderSummary));
                Library.Refresh();
            });
    }
}

/// <summary>A label and value in the details panel.</summary>
public sealed record DetailRow(string Label, string Value, bool IsEmpty = false);

/// <summary>A titled group of rows in the details panel.</summary>
public sealed record DetailSection(string Name, IReadOnlyList<DetailRow> Rows)
{
    public string Header => Name.ToUpperInvariant();
}

/// <summary>One modality tab of the Resources page.</summary>
public partial class ModalityResourcesViewModel : ViewModelBase
{
    private readonly ResourceViewModel _page;
    private string _filterText = string.Empty;

    public ModalityResourcesViewModel(ModalityGroup group, ResourceViewModel page)
    {
        Group = group;
        _page = page;
        ComponentKind = ReferenceComponents.KindForGroup(group.Name);
        ViewOptions = group.IsGeneral
            ? new[] { ResourceViewModel.ResourcesView }
            : ComponentKind is null
                ? new[] { ResourceViewModel.ModelsView, ResourceViewModel.ResourcesView }
                : new[] { ResourceViewModel.ModelsView, ComponentsViewLabel, ResourceViewModel.ResourcesView };
        _selectedView = ViewOptions[0];
        SubTypeFilterOptions = new[] { AllTypes }.Concat(ResourceSubTypes.For(group.Name)).ToArray();
        ModelSource = BuildModelSource();
        ResourceSource = BuildResourceSource();
        ComponentSource = BuildComponentSource();
        ComponentSource.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedComponent();
        ModelSource.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedModel();
        ResourceSource.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedResource();
    }

    protected override ToastManager? Toasts => _page.Toast;

    public ModalityGroup Group { get; }
    public string Name => Group.Name;

    /// <summary>The General tab only has resources (reference models belong to a modality).</summary>
    public bool IsGeneral => Group.IsGeneral;

    /// <summary>Show the models / resources selector (not on the General tab, which has only resources).</summary>
    public bool HasViewChoice => ViewOptions.Length > 1;

    public string[] ViewOptions { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsModelsView), nameof(IsResourcesView), nameof(IsComponentsView), nameof(ListTitle), nameof(CreateTip),
        nameof(EditTip), nameof(DeleteTip), nameof(CanEdit), nameof(HasSelection), nameof(EmptyListText), nameof(EmptyListHint),
        nameof(ShowEmptyList), nameof(CreateText), nameof(FilterPlaceholder), nameof(NoMatches), nameof(Summary), nameof(DetailTitle),
        nameof(IsModelsChecked), nameof(IsComponentsChecked), nameof(IsResourcesChecked))]
    private string _selectedView = ResourceViewModel.ModelsView;

    public bool IsModelsView => !IsGeneral && SelectedView != ResourceViewModel.ResourcesView && !IsComponentsView;
    public bool IsResourcesView => !IsModelsView && !IsComponentsView;

    /// <summary>How many entries the current list holds ("6 reference models"), shown beside the category segments.</summary>
    public string Summary => IsModelsView
        ? ModelCount.Plural("reference model")
        : IsComponentsView
            ? $"{ComponentCount.Plural(ComponentLower)}"
            : ResourceCount.Plural("document");

    /// <summary>Every category of the tab in one line: "X-Ray · 87 reference models · 2 X-ray detectors · 3 documents".</summary>
    public string CountsLine => string.Join(" · ", new[]
    {
        Name,
        IsGeneral ? null : ModelCount.Plural("reference model"),
        ComponentKind is { } kind ? ComponentCount.Plural(ReferenceComponents.Label(kind)) : null,
        ResourceCount.Plural("document")
    }.Where(s => s is not null));

    public string ListTitle => IsModelsView ? $"{Name} reference models" : IsComponentsView ? ComponentPlural : $"{Name} documents";
    public string CreateTip => (IsModelsView ? "Create a reference model" : IsComponentsView ? "Create a catalogue entry" : "Add a document") + " (Ctrl+N)";
    public string EditTip => (IsModelsView ? "Edit the selected reference model" : IsComponentsView ? "Edit the selected catalogue entry" : "Edit the selected document") + " (F2)";
    public string DeleteTip => (IsModelsView ? "Delete the selected reference model" : IsComponentsView ? "Delete the selected catalogue entry" : "Delete the selected document") + " (Delete)";

    /// <summary>The category segments of the Simple view (two-way: checking one shows that list).</summary>
    public bool IsModelsChecked
    {
        get => IsModelsView;
        set { if (value) SelectedView = ResourceViewModel.ModelsView; }
    }

    public bool IsComponentsChecked
    {
        get => IsComponentsView;
        set { if (value) SelectedView = ComponentsViewLabel; }
    }

    public bool IsResourcesChecked
    {
        get => IsResourcesView;
        set { if (value) SelectedView = ResourceViewModel.ResourcesView; }
    }

    /// <summary>The tab has a component catalogue, so the Components segment is shown.</summary>
    public bool HasComponents => ComponentKind is not null;

    /// <summary>Placeholder of the filter box: names the fields the current list is filtered by.</summary>
    public string FilterPlaceholder => IsModelsView
        ? "Filter by make, model or type"
        : IsComponentsView
            ? "Filter by make, model or specification"
            : "Filter by title, publisher, year or type";
    public string CreateText => IsModelsView ? "Create Reference Model" : IsComponentsView ? $"Add {ComponentTitle}" : "Add Document";

    // ------------------------------------------------------------- lists

    public BulkObservableCollection<ReferenceModel> Models { get; } = new();
    public BulkObservableCollection<ResourceItem> Resources { get; } = new();

    public FlatTreeDataGridSource<ReferenceModel> ModelSource { get; }
    public FlatTreeDataGridSource<ResourceItem> ResourceSource { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyList), nameof(EmptyListText), nameof(NoMatches), nameof(Summary), nameof(CountsLine))]
    private int _modelCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyList), nameof(EmptyListText), nameof(NoMatches), nameof(Summary), nameof(CountsLine))]
    private int _resourceCount;

    /// <summary>The list has nothing at all (before any filter).</summary>
    public bool ShowEmptyList => IsModelsView ? ModelCount == 0 : IsComponentsView ? ComponentCount == 0 : ResourceCount == 0;

    /// <summary>The list has entries but the filter text or the resource type filter hides all of them.</summary>
    public bool NoMatches
    {
        get
        {
            if (ShowEmptyList) return false;
            var text = _filterText.Trim();
            if (IsComponentsView) return !Components.Any(c => ComponentMatches(c, text));
            return IsModelsView
                ? !Models.Any(m => ModelMatches(m, text))
                : !Resources.Any(r => ResourceMatches(r, text, SubTypeFilter));
        }
    }

    /// <summary>Empties the filter text and puts the type filter back on "All types".</summary>
    [RelayCommand]
    private void ClearFilter()
    {
        FilterText = string.Empty;
        SubTypeFilter = AllTypes;
    }

    public string EmptyListText => IsModelsView
        ? $"No {Name} reference models yet"
        : IsComponentsView
            ? $"No {ComponentLower}s yet"
            : $"No {Name} documents yet";

    /// <summary>The line under the empty list's title.</summary>
    public string EmptyListHint => IsModelsView
        ? "Reference models hold the make and model facts that new units copy."
        : IsComponentsView
            ? $"The catalogue lists the {ComponentLower}s that units can have fitted."
            : "Documents are reports, standards and manuals, kept as a file or a web address.";

    /// <summary>Resource types for the type filter: "All types" first.</summary>
    public IReadOnlyList<string> SubTypeFilterOptions { get; }

    public const string AllTypes = "All types";

    [ObservableProperty] private string _subTypeFilter = AllTypes;

    partial void OnSubTypeFilterChanged(string value) => ApplyFilters();

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (!SetProperty(ref _filterText, value ?? string.Empty)) return;
            ApplyFilters();
        }
    }

    internal void Load(IEnumerable<ReferenceModel> models, IEnumerable<ResourceItem> resources,
        IEnumerable<ReferenceComponent>? components = null)
    {
        Models.ReplaceAll(models);
        Resources.ReplaceAll(resources);
        Components.ReplaceAll(components ?? Array.Empty<ReferenceComponent>());
        ModelCount = Models.Count;
        ResourceCount = Resources.Count;
        ComponentCount = Components.Count;
        ApplyFilters();
        UpdateSelectedModel();
        UpdateSelectedResource();
        UpdateSelectedComponent();
    }

    private void ApplyFilters()
    {
        var text = _filterText.Trim();
        if (text.Length == 0)
            ModelSource.Filter(null);
        else
            ModelSource.Filter(m => ModelMatches(m, text));
        ModelSource.RefreshFilter();

        ComponentSource.Filter(text.Length == 0 ? null : c => ComponentMatches(c, text));
        ComponentSource.RefreshFilter();

        var type = SubTypeFilter;
        var allTypes = string.IsNullOrEmpty(type) || type == AllTypes;
        if (text.Length == 0 && allTypes)
            ResourceSource.Filter(null);
        else
            ResourceSource.Filter(r => ResourceMatches(r, text, type));
        ResourceSource.RefreshFilter();
        OnPropertyChanged(nameof(NoMatches));
    }

    private static bool ModelMatches(ReferenceModel m, string text) =>
        text.Length == 0 || m.Make.ContainsText(text) || m.Model.ContainsText(text) || m.UnitType.ContainsText(text) ||
        m.Values.Values.Any(v => v.ContainsText(text));

    private static bool ResourceMatches(ResourceItem r, string text, string? type)
    {
        var allTypes = string.IsNullOrEmpty(type) || type == AllTypes;
        return (allTypes || string.Equals(r.SubType, type, StringComparison.OrdinalIgnoreCase)) &&
               (text.Length == 0 || r.Title.ContainsText(text) || r.Publisher.ContainsText(text) ||
                r.Description.ContainsText(text) || r.Year.ContainsText(text) || r.SubType.ContainsText(text));
    }

    private FlatTreeDataGridSource<ReferenceModel> BuildModelSource() =>
        new FlatTreeDataGridSource<ReferenceModel>(Models)
            .WithTrimmedText("Make and model", m => m.DisplayName, TrimmedGridColumns.Share(2))
            .WithTrimmedText("Unit type", m => m.UnitType, TrimmedGridColumns.Share())
            .WithReadOnlyText("Units", m => _page.Usage.CountOf(m))
            .WithReadOnlyText("Filled", m => m.Completeness);

    private FlatTreeDataGridSource<ResourceItem> BuildResourceSource() =>
        new FlatTreeDataGridSource<ResourceItem>(Resources)
            .WithTrimmedText("Title", r => r.Title, TrimmedGridColumns.Share(2))
            .WithTrimmedText("Type", r => r.SubType, TrimmedGridColumns.Share())
            .WithTrimmedText("Publisher", r => r.Publisher, TrimmedGridColumns.Share())
            .WithReadOnlyText("Year", r => r.Year)
            .WithReadOnlyText("File", r => r.FileType);

    // ------------------------------------------------------------- selection and details

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedModel), nameof(CanEdit), nameof(HasSelection), nameof(DetailTitle))]
    private ReferenceModel? _selectedModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedResource), nameof(CanEdit), nameof(HasSelection),
        nameof(CanOpenFile), nameof(CanView), nameof(CanOpenUrl), nameof(FileStatus), nameof(DetailTitle))]
    private ResourceItem? _selectedResource;

    /// <summary>The detail pane's title: the selected reference model or resource, or "Details" while nothing is selected.</summary>
    public string DetailTitle => (IsModelsView ? SelectedModel?.DisplayName : IsComponentsView ? SelectedComponent?.DisplayName : SelectedResource?.Title) is { Length: > 0 } name ? name : "Details";

    [ObservableProperty] private IReadOnlyList<DetailSection> _modelSections = Array.Empty<DetailSection>();

    public bool HasSelectedModel => SelectedModel is not null;
    public bool HasSelectedResource => SelectedResource is not null;
    public bool CanEdit => IsModelsView ? HasSelectedModel : IsComponentsView ? HasSelectedComponent : HasSelectedResource;

    /// <summary>An entry of the current list is selected: the Simple view pushes its detail pane in (the detail-pane rule).</summary>
    public bool HasSelection => CanEdit;

    /// <summary>What deleting a resource does to its file, for the confirmation message.</summary>
    public static string DeleteMessage(ResourceItem item) => item switch
    {
        { HasFile: false } => "The document will be permanently removed.",
        _ when ReferenceDataManager.IsInResourceLibrary(item.FilePath) =>
            "The document and its copy in the Olympus resources folder will be permanently removed.",
        _ => "The document will be removed from Olympus. The linked file itself is not deleted."
    };

    /// <summary>
    /// The selected resource's file can be opened. A network link is offered without looking for it (that would reach the
    /// server on the UI thread each time a row is selected); Open, View and Show in folder look for it, off the UI thread.
    /// </summary>
    public bool CanOpenFile => SelectedResource is { IsNetworkLink: true } || SelectedResource?.ResolvedFile is not null;

    /// <summary>The file can be shown in the viewer dialog (unsupported types offer to open it elsewhere).</summary>
    public bool CanView => CanOpenFile;

    // ------------------------------------------------------------- reference model details tabs

    public const int BasicDetailsTab = 0;
    public const int PerformanceTab = 1;

    public bool IsCt => string.Equals(Name, ModalityGroup.CT, StringComparison.OrdinalIgnoreCase);

    [ObservableProperty] private int _detailsTabIndex = BasicDetailsTab;

    /// <summary>Read-only averages for the selected model, worked out when its tab is opened.</summary>
    [ObservableProperty] private PerformanceAveragesViewModel? _selectedModelPerformance;

    /// <summary>The selected CT model's default protocols, read-only.</summary>
    [ObservableProperty] private CtProtocolsViewModel? _selectedModelProtocols;

    partial void OnDetailsTabIndexChanged(int value)
    {
        if (value == PerformanceTab) EnsurePerformance();
    }

    private void EnsurePerformance()
    {
        if (SelectedModel is { } m && SelectedModelPerformance is null)
            SelectedModelPerformance = PerformanceAveragesViewModel.For(m.Modality, m.Make, m.Model, m.Id);
    }
    public bool CanOpenUrl => SelectedResource?.HasUrl == true;

    public string FileStatus => SelectedResource switch
    {
        null => string.Empty,
        { HasFile: false } => "No file — web link only",
        { IsNetworkLink: true } => "Linked from a network location",
        { FileMissing: true } r => $"File not found: {r.FilePath}",
        { } r when ReferenceDataManager.IsInResourceLibrary(r.FilePath) => "Stored in the Olympus resources folder",
        _ => "Linked from its original location"
    };

    private void UpdateSelectedModel()
    {
        SelectedModel = ModelSource.RowSelection?.SelectedItem;
        ModelSections = SelectedModel is null ? Array.Empty<DetailSection>() : BuildSections(SelectedModel);
        SelectedModelProtocols = IsCt && SelectedModel is { } model ? new CtProtocolsViewModel(model, editable: false) : null;
        SelectedModelPerformance = null;
        if (DetailsTabIndex == PerformanceTab || IsPerformanceShown) EnsurePerformance();
        RefreshArticle();
    }

    private void UpdateSelectedResource()
    {
        SelectedResource = ResourceSource.RowSelection?.SelectedItem;
        RefreshArticle();
    }

    /// <summary>The selected entry of the current list, as the Library's reading view and the Simple view's detail pane show it.</summary>
    [ObservableProperty] private ResourceArticleViewModel? _article;

    /// <summary>The Library's "Performance averages" section is open: work them out for the selected model.</summary>
    [ObservableProperty] private bool _isPerformanceShown;

    partial void OnIsPerformanceShownChanged(bool value)
    {
        if (value) EnsurePerformance();
    }

    /// <summary>Builds <see cref="Article"/> again from the current list's selection (after a selection, a save or a reload).</summary>
    internal void RefreshArticle()
    {
        Article = IsModelsView
            ? SelectedModel is { } model ? ResourceArticleViewModel.ForModel(model, _page.Usage.UnitsOf(model)) : null
            : IsComponentsView
                ? SelectedComponent is { } component
                    ? ResourceArticleViewModel.ForComponent(component, Name, _page.Usage.FittedCount(component))
                    : null
                : SelectedResource is { } item ? ResourceArticleViewModel.ForResource(item, FileStatus) : null;
        OnPropertyChanged(nameof(SelectedItem));
    }

    /// <summary>Closes the detail pane: clears the current list's selection.</summary>
    [RelayCommand]
    private void ClearSelection()
    {
        if (IsModelsView) ModelSource.RowSelection?.Clear();
        else if (IsComponentsView) ComponentSource.RowSelection?.Clear();
        else ResourceSource.RowSelection?.Clear();
    }

    /// <summary>
    /// Shows <paramref name="item"/> (a reference model, catalogue entry or resource of this tab): switches to its list,
    /// clears a filter that hides it and selects its row. Returns false when the tab does not hold it.
    /// </summary>
    public bool SelectItem(object item)
    {
        var (view, found) = item switch
        {
            ReferenceModel m => (ResourceViewModel.ModelsView, Models.Contains(m)),
            ReferenceComponent c => (ComponentsViewLabel, Components.Contains(c)),
            ResourceItem r => (ResourceViewModel.ResourcesView, Resources.Contains(r)),
            _ => (SelectedView, false)
        };
        if (!found || !ViewOptions.Contains(view)) return false;
        SelectedView = view;
        var selected = item switch
        {
            ReferenceModel m => SelectRow(ModelSource, m),
            ReferenceComponent c => SelectRow(ComponentSource, c),
            ResourceItem r => SelectRow(ResourceSource, r),
            _ => false
        };
        if (selected) return true;
        ClearFilter();
        return item switch
        {
            ReferenceModel m => SelectRow(ModelSource, m),
            ReferenceComponent c => SelectRow(ComponentSource, c),
            ResourceItem r => SelectRow(ResourceSource, r),
            _ => false
        };
    }

    /// <summary>The selected item of the current list, or null.</summary>
    public object? SelectedItem => IsModelsView ? SelectedModel : IsComponentsView ? SelectedComponent : SelectedResource;

    /// <summary>Details of a model grouped by schema section; values for fields no longer in the schema go under "Other".</summary>
    public static IReadOnlyList<DetailSection> BuildSections(ReferenceModel model)
    {
        var fields = ReferenceModelSchema.FieldsFor(model.Modality, model.UnitType);
        var sections = new List<DetailSection>
        {
            new("Unit", new[]
            {
                Row("Make", model.Make), Row("Model", model.Model), Row("Unit type", model.UnitType),
                Row("Last modified", model.ModifiedDisplay == "—" ? null : model.ModifiedDisplay)
            })
        };

        foreach (var section in ReferenceModelSchema.SectionsFor(model.Modality, model.UnitType))
            sections.Add(new DetailSection(section, fields.Where(f => f.Section == section)
                .Select(f => Row(f.DisplayLabel, DisplayValue(f, model[f.Key]))).ToList()));

        var known = fields.Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var other = model.Values.Where(kv => !known.Contains(kv.Key) && !CtProtocols.IsProtocolKey(kv.Key))
            .Select(kv => Row(kv.Key, kv.Value)).ToList();
        if (other.Count > 0) sections.Add(new DetailSection("Other", other));
        return sections;
    }

    /// <summary>
    /// A stored value as shown: link Uids become the linked record's name; numbers get this computer's decimal mark
    /// (on a computer that writes 7,5, a number list is shown "7,5; 8"); a number list "7,5" that may be one number is
    /// marked to check (WP-07).
    /// </summary>
    private static string? DisplayValue(ReferenceField field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        if (field.Kind == ReferenceFieldKind.Number) return NumberText.ForDisplay(value.Trim(), culture);
        if (field.Kind == ReferenceFieldKind.List && field.NumericItems)
        {
            if (NumberText.IsAmbiguousList(value)) return $"{value.Trim()} (check: may be one number)";
            return culture.NumberFormat.NumberDecimalSeparator == "." ? value
                : ReferenceModelSchema.JoinList(ReferenceModelSchema.SplitList(value, numeric: true).Select(i => NumberText.ForDisplay(i, culture)));
        }
        if (field.Kind != ReferenceFieldKind.Link) return value;
        var names = ReferenceModelSchema.SplitList(value).Select(uid => field.LinkTarget == ReferenceLinkTarget.Hybrid
            ? ReferenceDataManager.GetReferenceModelByUid(uid)?.DisplayName ?? uid
            : ReferenceComponentLinks.NameOf(field.LinkTarget, uid) ?? uid);
        return ReferenceModelSchema.JoinList(names);
    }

    private static DetailRow Row(string label, string? value) =>
        string.IsNullOrWhiteSpace(value) ? new DetailRow(label, ResourceArticleViewModel.NotFilled, true) : new DetailRow(label, value.Trim());

    // ------------------------------------------------------------- commands

    /// <summary>
    /// Add, edit and delete are offered: the signed-in account may change the library (administrators and physicists). Resources
    /// is read-only to a trainee (D163); nobody signed in (the test suite) may change it.
    /// </summary>
    public bool CanChange => Data.GlobalConfig.currentUser is not { } user || ClientAccess.CanEdit(user);

    [RelayCommand]
    private void Create()
    {
        if (!CanChange) return;
        if (IsModelsView)
            OpenModelEditor(null);
        else if (IsComponentsView)
            OpenComponentEditor(null);
        else
            OpenResourceEditor(null);
    }

    [RelayCommand]
    private void Edit()
    {
        if (!CanChange) return;
        if (IsModelsView && SelectedModel is { } m)
            OpenModelEditor(m);
        else if (IsComponentsView && SelectedComponent is { } c)
            OpenComponentEditor(c);
        else if (IsResourcesView && SelectedResource is { } r)
            OpenResourceEditor(r);
    }

    [RelayCommand]
    private void Delete()
    {
        if (!CanChange) return;
        if (IsModelsView && SelectedModel is { } model)
            Confirm($"Delete {model.DisplayName}?",
                "The reference model and all of its recorded information will be permanently removed.",
                "Reference model deleted", "Could not delete the reference model.",
                () =>
                {
                    ReferenceDataManager.DeleteReferenceModel(model.Id);
                    Models.Remove(model);
                    ModelCount = Models.Count;
                });
        else if (IsComponentsView && SelectedComponent is { } component)
            DeleteComponent(component);
        else if (IsResourcesView && SelectedResource is { } item)
            Confirm($"Delete \"{item.Title}\"?",
                DeleteMessage(item),
                "Document deleted", "Could not delete the document.",
                () =>
                {
                    ReferenceDataManager.DeleteResource(item);
                    Resources.Remove(item);
                    ResourceCount = Resources.Count;
                });
    }

    /// <summary>The selected resource's file, or null; a network link is looked for on a pool thread (<see cref="ResourceItem.IsNetworkLink"/>).</summary>
    private Task<string?> ResolveSelectedFileAsync() => SelectedResource switch
    {
        null => Task.FromResult<string?>(null),
        { IsNetworkLink: true } item => Task.Run(() => item.ResolvedFile),
        { } item => Task.FromResult(item.ResolvedFile)
    };

    [RelayCommand]
    private async Task OpenFile(Control? anchor)
    {
        if (await ResolveSelectedFileAsync() is not { } file)
        {
            NotifyUser("Resources", "The file could not be opened.", success: false);
            return;
        }

        var result = await LauncherService.OpenFileAsync(anchor, file);
        if (result == OpenFileResult.Opened) return;
        var message = result == OpenFileResult.NotAllowed
            ? "Olympus does not open this type of file. You can find it in its folder."
            : "The file could not be opened.";
        NotifyUser("Resources", message, "Show in folder", () => _ = LauncherService.ShowInFolderAsync(anchor, file));
    }

    /// <summary>Shows the selected resource's file in the viewer dialog.</summary>
    [RelayCommand]
    private async Task View()
    {
        if (!IsResourcesView || !CanView || SelectedResource is not { } item) return;
        if (await ResolveSelectedFileAsync() is not { } file)
        {
            NotifyUser("Resources", "The file could not be found.", success: false);
            return;
        }

        var viewer = new DocumentViewerViewModel(_page.Dialog, string.IsNullOrWhiteSpace(item.Title) ? item.FileName : item.Title, file);
        _page.Dialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
    }

    [RelayCommand]
    private async Task OpenFolder(Control? anchor)
    {
        if (await ResolveSelectedFileAsync() is not { } file || !await LauncherService.OpenFolderAsync(anchor, file))
            NotifyUser("Resources", "The folder could not be opened.", success: false);
    }

    [RelayCommand]
    private async Task OpenUrl(Control? anchor)
    {
        if (!await LauncherService.OpenUrlAsync(anchor, SelectedResource?.Url))
            NotifyUser("Resources", "The web address could not be opened.", success: false);
    }

    private void Confirm(string title, string message, string success, string failure, Action action)
    {
        var dialog = _page.Dialog;
        dialog.CreateDialog(title, message)
            .WithPrimaryButton("Delete", () =>
                {
                    Try("Resources", action, success, failure);
                    dialog.Close(true);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private void OpenModelEditor(ReferenceModel? existing)
    {
        var editor = new ReferenceModelEditorViewModel(_page.Dialog, Name, existing);
        _page.Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                if (editor.Result is not { } saved) return;
                ReplaceOrAdd(Models, existing, saved);
                ModelCount = Models.Count;
                SelectItem(saved);
                UpdateSelectedModel();
                NotifyUser("Resources", existing is null ? "Reference model created" : "Reference model saved");
            })
            .Show();
    }

    private void OpenResourceEditor(ResourceItem? existing)
    {
        var editor = new ResourceEditorViewModel(_page.Dialog, Name, existing);
        _page.Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                if (editor.Result is not { } saved) return;
                ReplaceOrAdd(Resources, existing, saved);
                ResourceCount = Resources.Count;
                SelectItem(saved);
                UpdateSelectedResource();
                NotifyUser("Resources", existing is null ? "Document added" : "Document saved");
            })
            .Show();
    }

    /// <summary>Puts a saved item in the list: replaces the edited one (so its row refreshes) or appends a new one.</summary>
    internal static void ReplaceOrAdd<T>(ObservableCollection<T> list, T? existing, T saved) where T : class
    {
        var index = existing is null ? -1 : list.IndexOf(existing);
        if (index >= 0) list[index] = saved;
        else list.Add(saved);
    }

    /// <summary>Selects the row of <paramref name="item"/>; false when no shown row holds it (a filter hides it).</summary>
    private static bool SelectRow<T>(FlatTreeDataGridSource<T> source, T item) where T : class
    {
        try
        {
            for (var i = 0; i < source.Rows.Count; i++)
            {
                if (!ReferenceEquals(source.Rows[i].Model, item)) continue;
                source.RowSelection!.SelectedIndex = new Avalonia.Controls.IndexPath(i);
                return true;
            }
        }
        catch (Exception e)
        {
            LogService.Error("Could not select the entry", e);
        }
        return false;
    }

    partial void OnSelectedViewChanged(string value)
    {
        ApplyFilters();
        OnPropertyChanged(nameof(SelectedItem));
        RefreshArticle();
    }
}
