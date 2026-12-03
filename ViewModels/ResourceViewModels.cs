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
/// Resources page: one tab per major modality. Each tab has a selector on the left (reference unit
/// models or resources, chosen from a drop-down) and the selected entry's details on the right.
/// </summary>
public partial class ResourceViewModel : PageViewModel
{
    public const string ModelsView = "Reference Models";
    public const string ResourcesView = "Resources";

    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;
    [ObservableProperty] private ModalityResourcesViewModel? _selectedTab;

    protected override ToastManager? Toasts => Toast;

    public ObservableCollection<ModalityResourcesViewModel> Tabs { get; } = new();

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
        SelectedTab = Tabs.FirstOrDefault();
        Reload();
    }

    /// <summary>Reloads every tab from the database.</summary>
    [RelayCommand]
    public void Reload()
    {
        _ = Loading.Run("the reference models and resources",
            () => (Models: ReferenceDataManager.GetReferenceModels(), Resources: ReferenceDataManager.GetResources(),
                Components: ReferenceComponents.GetComponents()),
            loaded =>
            {
                foreach (var tab in Tabs)
                    tab.Load(loaded.Models.Where(m => string.Equals(m.Modality, tab.Name, StringComparison.OrdinalIgnoreCase)),
                        loaded.Resources.Where(r => string.Equals(r.Modality, tab.Name, StringComparison.OrdinalIgnoreCase)),
                        loaded.Components.Where(c => c.Kind == tab.ComponentKind));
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
    public string ModelHeader => $"{Name.ToUpperInvariant()} REFERENCE MODEL";
    public string ResourceHeader => $"{Name.ToUpperInvariant()} RESOURCE";

    /// <summary>The General tab only has resources (reference models belong to a modality).</summary>
    public bool IsGeneral => Group.IsGeneral;

    /// <summary>Show the models / resources selector (not on the General tab, which has only resources).</summary>
    public bool HasViewChoice => ViewOptions.Length > 1;

    public string[] ViewOptions { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsModelsView), nameof(IsResourcesView), nameof(IsComponentsView), nameof(ListTitle), nameof(CreateTip),
        nameof(EditTip), nameof(DeleteTip), nameof(CanEdit), nameof(EmptyListText), nameof(ShowEmptyList),
        nameof(ShowNoSelection), nameof(NoSelectionText), nameof(CreateText), nameof(FilterPlaceholder), nameof(NoMatches), nameof(Summary), nameof(DetailTitle))]
    private string _selectedView = ResourceViewModel.ModelsView;

    public bool IsModelsView => !IsGeneral && SelectedView != ResourceViewModel.ResourcesView && !IsComponentsView;
    public bool IsResourcesView => !IsModelsView && !IsComponentsView;

    /// <summary>How many entries the current list holds ("6 reference models"), shown in the page header row.</summary>
    public string Summary => IsModelsView
        ? ModelCount.Plural("reference model")
        : IsComponentsView
            ? $"{ComponentCount.Plural(ComponentLower)}"
            : ResourceCount.Plural("resource");

    public string ListTitle => IsModelsView ? $"{Name} reference models" : IsComponentsView ? ComponentPlural : $"{Name} resources";
    public string CreateTip => (IsModelsView ? "Create a reference model" : IsComponentsView ? "Create a catalogue entry" : "Add a resource") + " (Ctrl+N)";
    public string EditTip => (IsModelsView ? "Edit the selected reference model" : IsComponentsView ? "Edit the selected catalogue entry" : "Edit the selected resource") + " (F2)";
    public string DeleteTip => (IsModelsView ? "Delete the selected reference model" : IsComponentsView ? "Delete the selected catalogue entry" : "Delete the selected resource") + " (Delete)";

    /// <summary>Placeholder of the filter box: names the fields the current list is filtered by.</summary>
    public string FilterPlaceholder => IsModelsView
        ? "Filter by make, model or type"
        : IsComponentsView
            ? "Filter by make, model or specification"
            : "Filter by title, publisher, year or type";
    public string CreateText => IsModelsView ? "Create Reference Model" : IsComponentsView ? $"Add {ComponentTitle}" : "Add Resource";

    // ------------------------------------------------------------- lists

    public BulkObservableCollection<ReferenceModel> Models { get; } = new();
    public BulkObservableCollection<ResourceItem> Resources { get; } = new();

    public FlatTreeDataGridSource<ReferenceModel> ModelSource { get; }
    public FlatTreeDataGridSource<ResourceItem> ResourceSource { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyList), nameof(EmptyListText), nameof(ShowNoSelection), nameof(NoSelectionText), nameof(NoMatches), nameof(Summary))]
    private int _modelCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyList), nameof(EmptyListText), nameof(ShowNoSelection), nameof(NoSelectionText), nameof(NoMatches), nameof(Summary))]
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
            ? $"No {ComponentLower}s yet."
            : $"No {Name} resources yet";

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
            .WithReadOnlyText("Make", m => m.Make)
            .WithReadOnlyText("Model", m => m.Model)
            .WithReadOnlyText("Type", m => m.UnitType)
            .WithReadOnlyText("Filled", m => m.Completeness);

    private FlatTreeDataGridSource<ResourceItem> BuildResourceSource() =>
        new FlatTreeDataGridSource<ResourceItem>(Resources)
            .WithTrimmedText("Title", r => r.Title, TrimmedGridColumns.Share(2))
            .WithTrimmedText("Type", r => r.SubType, TrimmedGridColumns.Share())
            .WithReadOnlyText("Year", r => r.Year)
            .WithReadOnlyText("File", r => r.FileType);

    // ------------------------------------------------------------- selection and details

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedModel), nameof(CanEdit), nameof(ShowNoSelection), nameof(DetailTitle))]
    private ReferenceModel? _selectedModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedResource), nameof(CanEdit), nameof(ShowNoSelection),
        nameof(CanOpenFile), nameof(CanView), nameof(CanOpenUrl), nameof(FileStatus), nameof(DetailTitle))]
    private ResourceItem? _selectedResource;

    /// <summary>The detail pane's title: the selected reference model or resource, or "Details" while nothing is selected.</summary>
    public string DetailTitle => (IsModelsView ? SelectedModel?.DisplayName : IsComponentsView ? SelectedComponent?.DisplayName : SelectedResource?.Title) is { Length: > 0 } name ? name : "Details";

    [ObservableProperty] private IReadOnlyList<DetailSection> _modelSections = Array.Empty<DetailSection>();

    public bool HasSelectedModel => SelectedModel is not null;
    public bool HasSelectedResource => SelectedResource is not null;
    public bool CanEdit => IsModelsView ? HasSelectedModel : IsComponentsView ? HasSelectedComponent : HasSelectedResource;

    /// <summary>Show the "pick something" placeholder on the right while nothing is selected.</summary>
    public bool ShowNoSelection => !CanEdit;

    /// <summary>What deleting a resource does to its file, for the confirmation message.</summary>
    public static string DeleteMessage(ResourceItem item) => item switch
    {
        { HasFile: false } => "The resource will be permanently removed.",
        _ when ReferenceDataManager.IsInResourceLibrary(item.FilePath) =>
            "The resource and its copy in the Olympus resources folder will be permanently removed.",
        _ => "The resource will be removed from Olympus. The linked file itself is not deleted."
    };

    public string NoSelectionText => (IsModelsView ? 0 : IsComponentsView ? 1 : 2, ShowEmptyList) switch
    {
        (0, true) => "A reference model's details appear here once you create one",
        (0, false) => "Select a reference model to see its details",
        (1, true) => $"A {ComponentLower}'s details appear here once you add one",
        (1, false) => $"Select a {ComponentLower} to see its details",
        (_, true) => "A resource's details appear here once you add one",
        _ => "Select a resource to see its details"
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
        if (DetailsTabIndex == PerformanceTab) EnsurePerformance();
    }

    private void UpdateSelectedResource() => SelectedResource = ResourceSource.RowSelection?.SelectedItem;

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
        string.IsNullOrWhiteSpace(value) ? new DetailRow(label, "—", true) : new DetailRow(label, value.Trim());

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
                "Resource deleted", "Could not delete the resource.",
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
                Select(ModelSource, saved);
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
                Select(ResourceSource, saved);
                UpdateSelectedResource();
                NotifyUser("Resources", existing is null ? "Resource added" : "Resource saved");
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

    private static void Select<T>(FlatTreeDataGridSource<T> source, T item) where T : class
    {
        try
        {
            for (var i = 0; i < source.Rows.Count; i++)
            {
                if (!ReferenceEquals(source.Rows[i].Model, item)) continue;
                source.RowSelection!.SelectedIndex = new Avalonia.Controls.IndexPath(i);
                return;
            }
        }
        catch (Exception e)
        {
            LogService.Error("Could not select the saved entry", e);
        }
    }

    partial void OnSelectedViewChanged(string value) => ApplyFilters();
}
