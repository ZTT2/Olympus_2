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

/// <summary>A label and value in the details panel; a reference model's value may carry its source pill (RES.05).</summary>
public sealed record DetailRow(string Label, string Value, bool IsEmpty = false, FieldSourcePill? Source = null)
{
    public bool HasSource => Source is not null;
}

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
        ModelSource.RowSelection!.SingleSelect = false;   // Set Field acts on several models (RES.07)
        ModelSource.RowSelection!.SelectionChanged += (_, _) =>
        {
            UpdateSelectedModel();
            OnModelSelectionCountChanged();
        };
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
        nameof(IsModelsChecked), nameof(IsComponentsChecked), nameof(IsResourcesChecked), nameof(CanBulkEdit))]
    private string _selectedView = ResourceViewModel.ModelsView;

    public bool IsModelsView => !IsGeneral && SelectedView != ResourceViewModel.ResourcesView && !IsComponentsView;
    public bool IsResourcesView => !IsModelsView && !IsComponentsView;

    /// <summary>How many entries the current list holds ("6 reference models"), shown beside the category segments.</summary>
    public string Summary => IsModelsView
        ? _shownModelCount == ModelCount ? ModelCount.Plural("reference model") : $"{_shownModelCount} of {ModelCount.Plural("reference model")}"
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
    public string CreateTip => (IsModelsView ? "Add a reference model" : IsComponentsView ? "Add a catalogue entry" : "Add a document") + " (Ctrl+N)";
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
    public string CreateText => IsModelsView ? "Add Reference Model" : IsComponentsView ? $"Add {ComponentTitle}" : "Add Document";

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
                ? !Models.Any(m => ModelMatches(m, text) && PassesLibraryFilters(m))
                : !Resources.Any(r => ResourceMatches(r, text, SubTypeFilter));
        }
    }

    /// <summary>Empties the filter text and puts the type filter back on "All types".</summary>
    [RelayCommand]
    private void ClearFilter()
    {
        FilterText = string.Empty;
        SubTypeFilter = AllTypes;
        if (IsModelsView) ClearLibraryFilters?.Invoke();
    }

    /// <summary>
    /// The Library's Manufacturer, Product Line and Site filters for this tab's reference models (set by the Library), so the
    /// Simple view's table shows what the Library's tree and overview show.
    /// </summary>
    internal Func<ReferenceModel, bool>? LibraryModelFilter { get; set; }

    /// <summary>Puts the Library's Manufacturer, Product Line and Site filters back on All (the table's Clear Filter).</summary>
    internal Action? ClearLibraryFilters { get; set; }

    private bool PassesLibraryFilters(ReferenceModel m) => LibraryModelFilter?.Invoke(m) ?? true;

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
            ApplyFiltersSoon();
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

    /// <summary>How many reference models the table shows after the filters (the Summary's "12 of 91").</summary>
    private int _shownModelCount;

    /// <summary>Filters the tables again (after the filter text, the type, or a Library filter changed).</summary>
    internal void ApplyFilters()
    {
        var text = _filterText.Trim();
        if (text.Length == 0 && LibraryModelFilter is null)
            ModelSource.Filter(null);
        else
            ModelSource.Filter(m => ModelMatches(m, text) && PassesLibraryFilters(m));
        _shownModelCount = Models.Count(m => ModelMatches(m, text) && PassesLibraryFilters(m));
        OnPropertyChanged(nameof(Summary));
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
            // How complete the specification is, as an S5 pill (RES-06): Specs empty, Partly filled 6/14, Complete, Name unconfirmed
            .WithTemplateColumn<ReferenceModel>("Specifications", new Avalonia.Controls.Templates.FuncDataTemplate<ReferenceModel>((m, _) =>
                m is not null && ModelSpecStatus.TablePill(m) is { } pill
                    ? Controls.StatusBadgeCell.Create(pill.Label, pill.Tone)
                    : new Avalonia.Controls.TextBlock()));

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
    public const int ProtocolsTab = 2;
    public const int LinkedUnitsTab = 3;
    public const int SoftwareTab = 4;

    public bool IsCt => string.Equals(Name, ModalityGroup.CT, StringComparison.OrdinalIgnoreCase);

    [ObservableProperty] private int _detailsTabIndex = BasicDetailsTab;

    /// <summary>Read-only averages for the selected model, worked out when its tab is opened.</summary>
    [ObservableProperty] private PerformanceAveragesViewModel? _selectedModelPerformance;

    /// <summary>The selected CT model's default protocols, read-only.</summary>
    [ObservableProperty] private CtProtocolsViewModel? _selectedModelProtocols;

    partial void OnDetailsTabIndexChanged(int value)
    {
        if (value == PerformanceTab) EnsurePerformance();
        if (value == SoftwareTab) EnsureSoftware();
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
        SelectedModelSoftware = null;
        if (DetailsTabIndex == SoftwareTab) EnsureSoftware();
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
            ? SelectedModel is { } model ? ResourceArticleViewModel.ForModel(model, _page.Usage.UnitsOf(model), ShowFieldSources) : null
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

    /// <summary>
    /// Details of a model grouped by schema section; values for fields no longer in the schema go under "Other". With
    /// <paramref name="showSources"/> each filled field carries its source pill (RES.05).
    /// </summary>
    public static IReadOnlyList<DetailSection> BuildSections(ReferenceModel model, bool showSources = false)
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
                .Select(f => Row(f.DisplayLabel, DisplayValue(f, model[f.Key])) with
                {
                    Source = showSources ? FieldSourcePill.ForSaved(model.Sources, f.Key, model[f.Key]) : null
                }).ToList()));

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
        // The opener records the read on the Library shelf (RES.01).
        var outcome = await DocumentOpener.OpenAsync(_page.Dialog, item);
        if (DocumentOpener.Problem(outcome) is { } problem) NotifyUser("Resources", problem, success: false);
        else _page.Library.RefreshShelf();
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
        // RES-03: in the page's wide side sheet, so the list and the article stay in view
        _page.OpenSheet(editor, ok =>
            {
                if (!ok || editor.Result is not { } saved) return;
                ReplaceOrAdd(Models, existing, saved);
                ModelCount = Models.Count;
                SelectItem(saved);
                UpdateSelectedModel();
                NotifyUser("Resources", existing is null ? "Reference model created" : "Reference model saved");
            });
    }

    private void OpenResourceEditor(ResourceItem? existing)
    {
        var editor = new ResourceEditorViewModel(_page.Dialog, Name, existing);
        _page.OpenSheet(editor, ok =>
            {
                if (!ok || editor.Result is not { } saved) return;
                ReplaceOrAdd(Resources, existing, saved);
                ResourceCount = Resources.Count;
                SelectItem(saved);
                UpdateSelectedResource();
                NotifyUser("Resources", existing is null ? "Document added" : "Document saved");
            });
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
