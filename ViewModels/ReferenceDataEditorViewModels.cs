using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Create or edit a reference unit model. Tabs: Basic Details (make, model, unit type and the modality's
/// fields), Performance Averages (read-only, tabulated from matching units) and, for CT, Default
/// Manufacturer Protocols.
/// </summary>
public partial class ReferenceModelEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ReferenceModel? _existing;

    public ReferenceModelEditorViewModel(DialogManager dialog, string modality, ReferenceModel? existing,
        Func<ReferenceLinkTarget, string?, IReadOnlyList<LinkOption>>? linkSource = null)
    {
        _dialog = dialog;
        _existing = existing;
        Modality = modality;
        UnitTypeOptions = ModalityGroup.Find(modality)?.Modalities ?? Array.Empty<string>();

        _make = existing?.Make;
        _model = existing?.Model;
        _notes = existing?.Notes;
        _unitType = existing?.UnitType ?? (UnitTypeOptions.Count == 1 ? UnitTypeOptions[0] : null);

        // An older model opens with its new fields filled from the keys they replaced (D116); those keys go on save.
        if (existing is not null)
        {
            foreach (var (key, value) in existing.Values) _values[key] = value;
            _upgrade = ReferenceModelSchema.Upgrade(existing);
            foreach (var (key, value) in _upgrade.Values) _values[key] = value;
        }

        _linkSource = linkSource ?? DefaultLinkSource;
        BuildSections();

        if (IsCt) Protocols = new CtProtocolsViewModel(existing, editable: true);
    }

    private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly ReferenceModelUpgrade? _upgrade;
    private readonly Func<ReferenceLinkTarget, string?, IReadOnlyList<LinkOption>> _linkSource;

    /// <summary>
    /// The records a link field of a model of <paramref name="unitType"/> may pick. Hybrid: the CT reference models (and
    /// MR for PET); component catalogues: their entries.
    /// </summary>
    public static IReadOnlyList<LinkOption> DefaultLinkSource(ReferenceLinkTarget target, string? unitType)
    {
        if (target != ReferenceLinkTarget.Hybrid) return ReferenceComponentLinks.OptionsFor(target);
        var groups = Olympus_2.Data.Modalities.Is(unitType, Olympus_2.Data.Modalities.NMPET)
            ? new[] { ModalityGroup.CT, ModalityGroup.MRI }
            : new[] { ModalityGroup.CT };
        return groups.SelectMany(ReferenceDataManager.GetReferenceModels)
            .Where(m => !string.IsNullOrWhiteSpace(m.Uid))
            .Select(m => new LinkOption(m.Uid!, m.DisplayName)).ToList();
    }

    /// <summary>
    /// Builds the field sections for the chosen unit type: Core and Recommended fields in <see cref="Sections"/>,
    /// Optional ones in <see cref="MoreSections"/> (shown under More details). Values typed so far are kept.
    /// </summary>
    private void BuildSections()
    {
        foreach (var editor in ReferenceFieldSections.All(Sections, MoreSections))
            _values[editor.Field.Key] = editor.EffectiveValue;

        (Sections, MoreSections) = ReferenceFieldSections.Build(ReferenceModelSchema.FieldsFor(Modality, UnitType),
            f => _values.GetValueOrDefault(f.Key), target => ReferenceFieldSections.SafeLinks(_linkSource, target, UnitType));
    }

    partial void OnUnitTypeChanged(string? value) => BuildSections();

    public const int BasicDetailsTab = 0;
    public const int PerformanceTab = 1;
    public const int ProtocolsTab = 2;

    public string Modality { get; }

    public bool IsCt => string.Equals(Modality, ModalityGroup.CT, StringComparison.OrdinalIgnoreCase);

    /// <summary>The Default Manufacturer Protocols tab (CT only).</summary>
    public CtProtocolsViewModel? Protocols { get; }

    [ObservableProperty] private int _selectedTabIndex = BasicDetailsTab;

    /// <summary>
    /// The Performance Averages tab, worked out when the tab is opened (and again if the make or model
    /// changes while it is showing).
    /// </summary>
    [ObservableProperty] private PerformanceAveragesViewModel? _performance;

    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value == PerformanceTab) RefreshPerformance();
    }

    partial void OnMakeChanged(string? value)
    {
        MakeError = null;
        PerformanceInputsChanged();
    }

    partial void OnModelChanged(string? value)
    {
        ModelError = null;
        PerformanceInputsChanged();
    }

    private void PerformanceInputsChanged()
    {
        if (SelectedTabIndex == PerformanceTab) RefreshPerformance();
        else Performance = null;
    }

    public void RefreshPerformance() => Performance = PerformanceAveragesViewModel.For(Modality, Make, Model, _existing?.Id);
    public bool IsNew => _existing is null;
    public string Title => IsNew ? $"New {Modality} Reference Model" : $"Edit {_existing!.DisplayName}";

    public string Subtitle =>
        $"Baseline information recorded for every {Modality} make and model. Make and model are required; " +
        "fill in what you know and leave the rest blank.";

    public IReadOnlyList<string> UnitTypeOptions { get; }
    public bool HasUnitTypeChoice => UnitTypeOptions.Count > 1;
    /// <summary>The Core and Recommended fields of the chosen unit type, by section.</summary>
    [ObservableProperty] private IReadOnlyList<ReferenceFieldSection> _sections = Array.Empty<ReferenceFieldSection>();

    /// <summary>The Optional fields, shown under the collapsed More details.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMoreSections))]
    private IReadOnlyList<ReferenceFieldSection> _moreSections = Array.Empty<ReferenceFieldSection>();

    public bool HasMoreSections => MoreSections.Count > 0;

    [ObservableProperty] private string? _make;
    [ObservableProperty] private string? _model;
    [ObservableProperty] private string? _unitType;
    [ObservableProperty] private string? _notes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _makeError;
    [ObservableProperty] private string? _modelError;

    /// <summary>The saved model (set when Save succeeds).</summary>
    public ReferenceModel? Result { get; private set; }

    /// <summary>Builds the model from the form; returns null and sets <see cref="ValidationMessage"/> when invalid.</summary>
    public ReferenceModel? BuildModel()
    {
        MakeError = ModelError = null;
        if (string.IsNullOrWhiteSpace(Make) || string.IsNullOrWhiteSpace(Model))
        {
            ValidationMessage = "Enter the make and model.";
            if (string.IsNullOrWhiteSpace(Make)) MakeError = ValidationMessage;
            if (string.IsNullOrWhiteSpace(Model)) ModelError = ValidationMessage;
            SelectedTabIndex = BasicDetailsTab;
            return null;
        }

        if (ReferenceFieldSections.ValidateFields(Sections, MoreSections) is { } fieldErrors)
        {
            ValidationMessage = fieldErrors;
            SelectedTabIndex = BasicDetailsTab;
            return null;
        }

        var protocolErrors = Protocols?.Validate().ToList() ?? new List<string>();
        if (protocolErrors.Count > 0)
        {
            ValidationMessage = string.Join(" ", protocolErrors);
            SelectedTabIndex = ProtocolsTab;
            return null;
        }

        var model = _existing?.Clone() ?? new ReferenceModel();
        model.Modality = Modality;
        model.Make = Make.Trim();
        model.Model = Model.Trim();
        model.UnitType = string.IsNullOrWhiteSpace(UnitType) ? null : UnitType;
        model.Notes = Notes.NullIfBlank();
        foreach (var key in _upgrade?.Replaced ?? new HashSet<string>()) model.Values.Remove(key);
        foreach (var (key, value) in _upgrade?.Values ?? new Dictionary<string, string>()) model[key] = value;
        foreach (var f in ReferenceFieldSections.All(Sections, MoreSections))
            model[f.Field.Key] = f.EffectiveValue;
        Protocols?.ApplyTo(model);
        ApplyAcceptedSources(model);   // Fill from Document (RES.06): an accepted value keeps its page
        return model;
    }

    [RelayCommand]
    private void Save()
    {
        if (BuildModel() is not { } model) return;
        ValidationMessage = Attempt(() =>
        {
            if (model.Id is null) ReferenceDataManager.AddReferenceModel(model);
            else ReferenceDataManager.UpdateReferenceModel(model);
        }, "Could not save the reference model.");
        if (ValidationMessage is not null) return;

        Result = model;
        CloseEditor(true);
    }

    [RelayCommand]
    private void Cancel() => CloseEditor(false);
}

/// <summary>Add or edit a resource: its details and the file (copied into Olympus or linked) and/or web address.</summary>
public partial class ResourceEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ResourceItem? _existing;

    public ResourceEditorViewModel(DialogManager dialog, string modality, ResourceItem? existing)
    {
        _dialog = dialog;
        _existing = existing;
        Modality = modality;
        _title = existing?.Title;
        _subType = existing?.SubType ?? ResourceSubTypes.For(modality)[0];
        _publisher = existing?.Publisher;
        _year = existing?.Year;
        _description = existing?.Description;
        _url = existing?.Url;
        _storedPath = existing?.FilePath;
        _reviewDate = existing?.ReviewDate;
        // RES.04: the documents that may replace this one (every other saved document), newest title order.
        SupersededOptions = new[] { new SupersededOption(null, "Current (not replaced)") }
            .Concat(ReferenceDataManager.GetResources()
                .Where(r => r.Id is not null && r.Id != existing?.Id)
                .OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)
                .Select(r => new SupersededOption(r.Id, $"{r.Title} ({r.Modality})")))
            .ToList();
        _supersededBy = SupersededOptions.FirstOrDefault(o => o.Id == existing?.SupersededById) ?? SupersededOptions[0];
    }

    /// <summary>The day the document is due for review (RES.04); empty for none.</summary>
    [ObservableProperty] private DateTime? _reviewDate;

    public IReadOnlyList<SupersededOption> SupersededOptions { get; }

    /// <summary>The newer document that replaces this one (RES.04).</summary>
    [ObservableProperty] private SupersededOption _supersededBy;

    public string Modality { get; }
    public bool IsNew => _existing is null;
    public string DialogTitle => IsNew ? $"Add {Modality} Document" : "Edit Document";

    public string Subtitle =>
        "Choose a file (PDF, document, spreadsheet …) and/or a web address. Files are copied into the " +
        "Olympus resources folder unless you choose to link them where they are.";

    public IReadOnlyList<string> SubTypeOptions => ResourceSubTypes.For(Modality);

    [ObservableProperty] private string? _title;
    [ObservableProperty] private string _subType;
    [ObservableProperty] private string? _publisher;
    [ObservableProperty] private string? _year;
    [ObservableProperty] private string? _description;
    [ObservableProperty] private string? _url;

    /// <summary>A newly chosen file (full path on this machine); null keeps the stored file.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileDisplay), nameof(HasFile), nameof(HasNewFile))]
    private string? _newFile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileDisplay), nameof(HasFile))]
    private string? _storedPath;

    /// <summary>Copy a newly chosen file into Assets/Resources (true) or store a link to where it is.</summary>
    [ObservableProperty] private bool _copyIntoLibrary = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _titleError;
    [ObservableProperty] private string? _urlError;

    partial void OnTitleChanged(string? value) => TitleError = null;
    partial void OnUrlChanged(string? value) => UrlError = null;

    public bool HasFile => NewFile is not null || !string.IsNullOrWhiteSpace(StoredPath);
    public bool HasNewFile => NewFile is not null;
    public string FileDisplay => NewFile ?? StoredPath ?? "No file chosen";

    public ResourceItem? Result { get; private set; }

    /// <summary>Q5: an image pasted from the clipboard is used as the file (a new file only).</summary>
    [RelayCommand]
    private void PasteImage(PastedImage? image)
    {
        if (image is not null) UseFile(image.WriteTemporaryFile());
    }

    /// <summary>Uses a file chosen outside the picker (tests, drag and drop).</summary>
    public void UseFile(string path)
    {
        NewFile = path;
        if (string.IsNullOrWhiteSpace(Title))
            Title = Path.GetFileNameWithoutExtension(path);
    }

    [RelayCommand]
    private async Task BrowseFile(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a resource file",
            AllowMultiple = false,
            FileTypeFilter = AttachableFileTypes.PickerFilter()
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            UseFile(path);
    }

    [RelayCommand]
    private void ClearFile()
    {
        NewFile = null;
        StoredPath = null;
    }

    [RelayCommand]
    private void Save()
    {
        TitleError = UrlError = null;
        if (string.IsNullOrWhiteSpace(Title))
        {
            ValidationMessage = TitleError = "Enter a title.";
            return;
        }

        if (!HasFile && string.IsNullOrWhiteSpace(Url))
        {
            ValidationMessage = "Choose a file or enter a web address.";
            return;
        }

        if (!string.IsNullOrWhiteSpace(Url) && !Services.LauncherService.TryMakeWebUri(Url, out _))
        {
            ValidationMessage = UrlError = "The web address doesn't look right (e.g. https://www.acr.org/…).";
            return;
        }

        if (NewFile is not null && !File.Exists(NewFile))
        {
            ValidationMessage = "The chosen file no longer exists.";
            return;
        }

        var item = _existing?.Clone() ?? new ResourceItem();
        item.Modality = Modality;
        item.Title = Title.Trim();
        item.SubType = SubType;
        item.Publisher = Publisher.NullIfBlank();
        item.Year = Year.NullIfBlank();
        item.Description = Description.NullIfBlank();
        item.Url = Url.NullIfBlank();
        item.ReviewDate = ReviewDate?.Date;
        item.SupersededById = SupersededBy?.Id;

        ValidationMessage = Attempt(() =>
        {
            item.FilePath = NewFile is null
                ? StoredPath.NullIfBlank()
                : CopyIntoLibrary ? ReferenceDataManager.CopyIntoLibrary(NewFile, Modality) : NewFile;

            if (item.Id is null) ReferenceDataManager.AddResource(item);
            else ReferenceDataManager.UpdateResource(item);
        }, "Could not save the resource.");
        if (ValidationMessage is not null) return;

        Result = item;
        CloseEditor(true);
    }

    [RelayCommand]
    private void Cancel() => CloseEditor(false);

}

/// <summary>A choice of the document editor's Replaced by list (RES.04): a document, or none.</summary>
public sealed record SupersededOption(int? Id, string Label)
{
    public override string ToString() => Label;
}
