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
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One editable reference-model field in the editor.</summary>
public partial class ReferenceFieldEditor : ObservableObject
{
    /// <summary>Shown first in drop-downs; choosing it clears the value.</summary>
    public const string NotSpecified = "—";

    public ReferenceFieldEditor(ReferenceField field, string? value)
    {
        Field = field;
        _value = value;
        Options = new[] { NotSpecified }.Concat(field.Options).ToArray();
        _selectedOption = string.IsNullOrWhiteSpace(value) ? NotSpecified : value;
    }

    public ReferenceField Field { get; }
    public string Label => Field.DisplayLabel;
    public string Placeholder => Field.Hint ?? (Field.Kind == ReferenceFieldKind.Number ? "Number" : "");
    public bool IsChoice => Field.Kind is ReferenceFieldKind.Choice or ReferenceFieldKind.YesNo;
    public bool IsTextEntry => !IsChoice;
    public IReadOnlyList<string> Options { get; }

    [ObservableProperty] private string? _value;
    [ObservableProperty] private string _selectedOption;

    /// <summary>The value to store (null when empty or "not specified").</summary>
    public string? EffectiveValue
    {
        get
        {
            var v = IsChoice ? SelectedOption : Value;
            return string.IsNullOrWhiteSpace(v) || v == NotSpecified ? null : v.Trim();
        }
    }
}

public sealed record ReferenceFieldSection(string Name, IReadOnlyList<ReferenceFieldEditor> Fields)
{
    public string Header => Name.ToUpperInvariant();
}

/// <summary>
/// Create or edit a reference unit model. Tabs: Basic Details (make, model, unit type and the modality's
/// fields), Performance Averages (read-only, tabulated from matching units) and, for CT, Default
/// Manufacturer Protocols.
/// </summary>
public partial class ReferenceModelEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ReferenceModel? _existing;

    public ReferenceModelEditorViewModel(DialogManager dialog, string modality, ReferenceModel? existing)
    {
        _dialog = dialog;
        _existing = existing;
        Modality = modality;
        UnitTypeOptions = ModalityGroup.Find(modality)?.Modalities ?? Array.Empty<string>();

        _make = existing?.Make;
        _model = existing?.Model;
        _notes = existing?.Notes;
        _unitType = existing?.UnitType ?? (UnitTypeOptions.Count == 1 ? UnitTypeOptions[0] : null);

        var fields = ReferenceModelSchema.FieldsFor(modality);
        Sections = ReferenceModelSchema.SectionsFor(modality)
            .Select(name => new ReferenceFieldSection(name, fields.Where(f => f.Section == name)
                .Select(f => new ReferenceFieldEditor(f, existing?[f.Key])).ToList()))
            .ToList();

        if (IsCt) Protocols = new CtProtocolsViewModel(existing, editable: true);
    }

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
    public IReadOnlyList<ReferenceFieldSection> Sections { get; }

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

        var errors = Sections.SelectMany(s => s.Fields)
            .Select(f => ReferenceModelSchema.Validate(f.Field, f.EffectiveValue))
            .Where(e => e is not null).ToList();
        if (errors.Count > 0)
        {
            ValidationMessage = string.Join(" ", errors);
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
        model.Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim();
        foreach (var f in Sections.SelectMany(s => s.Fields))
            model[f.Field.Key] = f.EffectiveValue;
        Protocols?.ApplyTo(model);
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
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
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
    }

    public string Modality { get; }
    public bool IsNew => _existing is null;
    public string DialogTitle => IsNew ? $"Add {Modality} Resource" : "Edit Resource";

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
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Documents")
                {
                    Patterns = new[] { "*.pdf", "*.doc", "*.docx", "*.xls", "*.xlsx", "*.ppt", "*.pptx", "*.txt", "*.md", "*.csv", "*.rtf" }
                },
                FilePickerFileTypes.ImageAll,
                FilePickerFileTypes.All
            }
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
        item.Publisher = Blank(Publisher);
        item.Year = Blank(Year);
        item.Description = Blank(Description);
        item.Url = Blank(Url);

        ValidationMessage = Attempt(() =>
        {
            item.FilePath = NewFile is null
                ? Blank(StoredPath)
                : CopyIntoLibrary ? ReferenceDataManager.CopyIntoLibrary(NewFile, Modality) : NewFile;

            if (item.Id is null) ReferenceDataManager.AddResource(item);
            else ReferenceDataManager.UpdateResource(item);
        }, "Could not save the resource.");
        if (ValidationMessage is not null) return;

        Result = item;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
