using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Adds a unit to a site or edits one. The make and model are chosen from the reference unit models on
/// the Resources page (filtered by modality), so every unit is an instance of a known make and model
/// and its test results can be compared with the rest of that model's fleet.
/// </summary>
public partial class UnitEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Sites _site;
    private readonly Units? _existing;
    private IReadOnlyList<ReferenceModel> _referenceModels = Array.Empty<ReferenceModel>();
    private bool _photoChanged;

    /// <summary>An older unit whose make and model aren't a reference model: kept as they are unless changed.</summary>
    private (string? Make, string? Model)? _legacy;

    /// <summary>A new unit's starting values (Duplicate Unit, Add replacement unit now); null for a blank new unit.</summary>
    private readonly Units? _template;

    /// <summary>Duplicate Unit: the unit whose components the new unit gets once it is added.</summary>
    private int? _componentsFrom;

    /// <summary>Add replacement unit now: the retired unit the new unit is linked to as its replacement once it is added.</summary>
    private int? _replaces;

    private string? _title;
    private string? _lead;

    public UnitEditorViewModel(DialogManager dialog, Sites site, Units? existing = null,
        IReadOnlyList<ReferenceModel>? referenceModels = null, Units? template = null)
    {
        _dialog = dialog;
        _site = site;
        _existing = existing;
        _template = existing is null ? template : null;
        if (referenceModels is not null) UseReferenceModels(referenceModels);
        else _ = Loading.Run("reference models", () => ReferenceDataManager.GetReferenceModels(), models =>
        {
            UseReferenceModels(models);
            _referenceModelsLoaded = true;
        });
        if (referenceModels is not null) _referenceModelsLoaded = true;
        _ = Loading.Run("test intervals", () => TestSchedule.GetIntervals(), intervals => UseIntervals(intervals));
        RefreshIntervalChoices(existing?.TestIntervalMonths);
        // The dialog has no banner: a read that failed is told to the user here. Save refuses only without the reference models.
        if (Loading.HasError) ValidationMessage = ReadFailedMessage();

        ChangedBanner = new RecordChangedBannerViewModel("Units", existing?.id, ReloadFromDatabase);
        if (existing is not null) Fill(existing);
        else if (_template is not null) Fill(_template);
    }

    /// <summary>
    /// Duplicate Unit: a new unit at the same site with <paramref name="source"/>'s modality, make, model, reference model and test
    /// interval (<see cref="Units.DuplicateOf"/>); its components are fitted to the new unit when it is added. Nothing is saved
    /// until Add Unit.
    /// </summary>
    public static UnitEditorViewModel ForDuplicate(DialogManager dialog, Sites site, Units source) =>
        new(dialog, site, template: Units.DuplicateOf(source))
        {
            _componentsFrom = source.id,
            _title = "Duplicate Unit",
            _lead = $"A copy of the {Units.LabelWithSerial(source)}: the same make, model, test interval and components. " +
                    "Enter the serial number and room."
        };

    /// <summary>
    /// Add replacement unit now (Retire Unit): a new unit at the retired unit's site with its modality and room; once added, the
    /// retired unit names it as its replacement.
    /// </summary>
    public static UnitEditorViewModel ForReplacement(DialogManager dialog, Sites site, Units retired) =>
        new(dialog, site, template: Units.ReplacementOf(retired))
        {
            _replaces = retired.id,
            _title = "Add Replacement Unit",
            _lead = $"The unit that replaces the {Units.LabelWithSerial(retired)}. Its room, location, department, primary physicist, test interval and service contact are copied; choose its make and model and enter its serial number."
        };

    /// <summary>"Changed on another computer by …. Reload" while this unit is open (3b W6).</summary>
    public RecordChangedBannerViewModel ChangedBanner { get; }

    private void Fill(Units existing)
    {
        _filling = true;
        Modality = Modalities.Normalize(existing.Modality);   // lists the makes
        Make = existing.Make?.Trim();                         // lists the models
        Model = existing.Model?.Trim();
        SerialNumber = existing.SerialNumber;
        ModelNumber = existing.ModelNumber;
        LocalID = existing.LocalID;
        Department = existing.Department;
        Room = existing.Room;
        Notes = existing.Notes;
        Owner = existing.Owner;
        ManufactureDate = existing.ManufactureDate;
        ServiceStatus = UnitServiceStatus.Normalize(existing.ServiceStatus);
        InstallDate = existing.InstallDate;
        AcceptanceTestDate = existing.AcceptanceTestDate;
        SoftwareVersion = existing.SoftwareVersion;
        DetectorSerial = existing.DetectorSerial;
        TubeSerial = existing.TubeSerial;
        Location = existing.Location;
        RegulatedIn = Models.Compliance.RegulationLibrary.FindCode(existing.RegulatedIn)?.Code;
        ServiceContact = existing.ServiceContact;
        ServiceContract = existing.ServiceContract;
        WarrantyEndDate = existing.WarrantyEndDate;
        ServiceContractEndDate = existing.ServiceContractEndDate;
        var previous = Photo;
        Photo = ImageService.TryLoad(existing.PhotoPath);
        _photoChanged = false;
        if (!ReferenceEquals(previous, Photo)) previous?.Dispose();
        RefreshIntervalChoices(existing.TestIntervalMonths);
        FillFeatures(existing);
    }

    /// <summary>Reload (the banner): the unit as it is now in the database; unsaved edits here are dropped.</summary>
    private void ReloadFromDatabase()
    {
        if (_existing?.id is not { } id || EquipmentManager.GetUnit(id) is not { } fresh) return;
        _existing.CopyFrom(fresh);
        UseReferenceModels(_referenceModels);   // the make and model choices for the fresh unit
        Fill(fresh);
        CustomIntervalMonths = null;
        ValidationMessage = Loading.HasError ? ReadFailedMessage() : null;
        ModalityError = MakeError = ModelError = SerialNumberError = CustomIntervalError = null;
    }

    // True once the reference models are in hand (passed in, or read). Without them Save would unlink the unit from its model.
    private bool _referenceModelsLoaded;

    private string ReadFailedMessage() => $"{Loading.Error} Close this dialog and open it again.";

    private void UseIntervals(IReadOnlyDictionary<string, int> intervals)
    {
        _standardIntervals = intervals;
        RefreshIntervalChoices(SelectedInterval?.Months);
    }

    /// <summary>Takes the reference models; for an older unit, works out whether its make and model are among them.</summary>
    private void UseReferenceModels(IReadOnlyList<ReferenceModel> models)
    {
        _referenceModels = models;
        // A duplicated older unit keeps its make and model too; a replacement's blank make and model are not a legacy pair.
        var basis = _existing ?? (_template?.Make is null ? null : _template);
        _legacy = basis is not null && FindReference(basis.Modality, basis.Make, basis.Model) is null
            ? (basis.Make?.Trim(), basis.Model?.Trim())
            : null;
        RefreshMakes();
        RefreshModels();
        Hints();
    }

    // ------------------------------------------------------------------ test interval

    private IReadOnlyDictionary<string, int> _standardIntervals = new Dictionary<string, int>();

    /// <summary>The modality's standard interval first, then intervals for this unit only.</summary>
    [ObservableProperty] private IReadOnlyList<IntervalChoice> _intervalOptions = Array.Empty<IntervalChoice>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomInterval))]
    private IntervalChoice? _selectedInterval;

    /// <summary>"Custom…" is chosen: the months field is shown and its value is saved as the interval override.</summary>
    public bool IsCustomInterval => SelectedInterval?.IsCustom == true;

    /// <summary>The months typed for a custom interval override.</summary>
    [ObservableProperty] private string? _customIntervalMonths;

    private int? StandardInterval =>
        _standardIntervals.TryGetValue(Modalities.Normalize(Modality) ?? string.Empty, out var m) ? m : TestSchedule.DefaultIntervalMonths;

    /// <summary>Rebuilds the choices (the standard one names the modality's interval) and keeps the selection.</summary>
    private void RefreshIntervalChoices(int? months)
    {
        var options = TestSchedule.UnitChoices(StandardInterval, months);
        IntervalOptions = options;
        SelectedInterval = options.FirstOrDefault(o => o.Months == months) ?? options[0];
    }

    public bool IsNew => _existing is null;
    public string DialogTitle => _title ?? (IsNew ? "Add New Unit" : "Edit Unit");

    public string Description => _lead ?? (IsNew
        ? "Choose the modality, then the make and model from the Resources reference models."
        : "Update the unit details below.");

    public string SiteDisplayName => $"Site: {_site.Name ?? "Selected site"}";
    public string SaveText => IsNew ? "Add Unit" : "Save Changes";
    public LucideIconKind SaveIcon => IsNew ? LucideIconKind.Plus : LucideIconKind.Save;

    public string[] ModalityOptions => Modalities.All;

    [ObservableProperty] private string? _modality;
    [ObservableProperty] private string? _make;
    [ObservableProperty] private string? _model;
    [ObservableProperty] private string? _serialNumber;
    [ObservableProperty] private string? _modelNumber;
    [ObservableProperty] private string? _localID;
    [ObservableProperty] private string? _department;
    [ObservableProperty] private string? _room;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private string? _owner;
    [ObservableProperty] private DateTime? _manufactureDate;
    [ObservableProperty] private string _serviceStatus = UnitServiceStatus.InService;
    [ObservableProperty] private DateTime? _installDate;
    [ObservableProperty] private DateTime? _acceptanceTestDate;
    [ObservableProperty] private string? _softwareVersion;
    [ObservableProperty] private string? _location;

    /// <summary>The unit's own jurisdiction code (a mobile unit); null: its site's.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RegulatedInTitle))]
    private string? _regulatedIn;

    /// <summary>The first choice of Regulated in: no jurisdiction of its own.</summary>
    public const string SitesJurisdiction = "Its site's state";

    /// <summary>Its site's, then every state or region ("Texas"; outside the United States "Bavaria, Germany").</summary>
    public IReadOnlyList<string> RegulatedInOptions { get; } =
        Models.Compliance.RegulationLibrary.Countries.SelectMany(c => Models.Compliance.RegulationLibrary.RegionsOf(c.Code)).Select(RegionTitle).Prepend(SitesJurisdiction).ToArray();

    public string RegulatedInTitle
    {
        get => Models.Compliance.RegulationLibrary.FindCode(RegulatedIn) is { } place ? RegionTitle(place) : SitesJurisdiction;
        set => RegulatedIn = Models.Compliance.RegulationLibrary.Countries.SelectMany(c => Models.Compliance.RegulationLibrary.RegionsOf(c.Code))
            .FirstOrDefault(r => RegionTitle(r) == value)?.Code;
    }

    private static string RegionTitle(Models.Compliance.Jurisdiction region) =>
        region.Parent is null || region.Parent == Models.Compliance.RegulationLibrary.DefaultCountry
            ? region.Name
            : $"{region.Name}, {Models.Compliance.RegulationLibrary.FindCode(region.Parent)?.CountryTitle ?? region.Parent}";
    [ObservableProperty] private string? _serviceContact;
    [ObservableProperty] private string? _serviceContract;

    /// <summary>The last day of the warranty (EQM.13).</summary>
    [ObservableProperty] private DateTime? _warrantyEndDate;

    /// <summary>The last day of the service contract (EQM.13).</summary>
    [ObservableProperty] private DateTime? _serviceContractEndDate;

    /// <summary>In service and Out of service; Retired only for a retired unit (Retire Unit… retires one, with its date and reason).</summary>
    public IReadOnlyList<string> ServiceStatusOptions => IsRetiredUnit
        ? UnitServiceStatus.All
        : UnitServiceStatus.All.Where(s => s != UnitServiceStatus.Retired).ToList();

    /// <summary>The unit is retired: its service status changes only through Return to Service.</summary>
    public bool IsRetiredUnit => _existing?.IsRetired == true;

    public bool CanChangeServiceStatus => !IsRetiredUnit;

    public string ServiceStatusTip => IsRetiredUnit
        ? "This unit is retired. Return to Service (the unit's menu) puts it back in service."
        : "Out-of-service units are not counted as overdue. To retire a unit, use Retire Unit… in the unit's menu.";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPhoto))]
    private Bitmap? _photo;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _modalityError;
    [ObservableProperty] private string? _makeError;
    [ObservableProperty] private string? _modelError;
    [ObservableProperty] private string? _serialNumberError;
    [ObservableProperty] private string? _customIntervalError;

    partial void OnSerialNumberChanged(string? value) => SerialNumberError = null;
    partial void OnCustomIntervalMonthsChanged(string? value) => CustomIntervalError = null;

    public bool HasPhoto => Photo != null;
    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // ------------------------------------------------------------------ make and model choices

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMakes), nameof(ReferenceHint), nameof(ShowReferenceHint))]
    private IReadOnlyList<string> _makeOptions = Array.Empty<string>();

    [ObservableProperty] private IReadOnlyList<string> _modelOptions = Array.Empty<string>();

    public bool HasMakes => MakeOptions.Count > 0;

    /// <summary>Why the make list is empty, or that this older unit isn't linked to a reference model.</summary>
    public string ReferenceHint => (Modality, HasMakes, IsUnlinkedLegacy) switch
    {
        (null, _, _) => "Choose a modality to list its makes and models.",
        (_, _, true) => "This unit's make and model aren't in the Resources reference models, so it can't be compared " +
                        "with others of its kind. Add them on the Resources page, or pick a listed make and model.",
        (_, false, _) => $"No {ModalityGroup.ForModality(Modality)?.Name ?? Modality} reference models yet. " +
                         "Add the make and model on the Resources page first.",
        _ => string.Empty
    };

    public bool ShowReferenceHint => ReferenceHint.Length > 0;

    private bool IsUnlinkedLegacy =>
        _legacy is { } l && SameText(Make, l.Make) && SameText(Model, l.Model) && FindReference(Modality, Make, Model) is null;

    /// <summary>Reference models a unit of this modality can be: same group, and the same unit type when one is set.</summary>
    private IEnumerable<ReferenceModel> ModelsFor(string? modality)
    {
        var group = ModalityGroup.ForModality(modality)?.Name;
        if (group is null) return Enumerable.Empty<ReferenceModel>();
        return _referenceModels.Where(m =>
            string.Equals(m.Modality, group, StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(m.UnitType) || Modalities.Is(m.UnitType, Modalities.Normalize(modality)!)));
    }

    private ReferenceModel? FindReference(string? modality, string? make, string? model) =>
        ModelsFor(modality).FirstOrDefault(m => SameText(m.Make, make) && SameText(m.Model, model));

    private static bool SameText(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    private void RefreshMakes()
    {
        var makes = ModelsFor(Modality).Select(m => m.Make!.Trim());
        if (_legacy is { Make: { } legacyMake }) makes = makes.Append(legacyMake);
        MakeOptions = makes.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private void RefreshModels()
    {
        var models = ModelsFor(Modality).Where(m => SameText(m.Make, Make)).Select(m => m.Model!.Trim());
        if (_legacy is { Make: var lm, Model: { } legacyModel } && SameText(lm, Make)) models = models.Append(legacyModel);
        ModelOptions = models.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    partial void OnModalityChanged(string? value)
    {
        ModalityError = null;
        RefreshIntervalChoices(SelectedInterval?.Months);
        RefreshMakes();
        if (Make is not null && !MakeOptions.Contains(Make, StringComparer.OrdinalIgnoreCase)) Make = null;
        else RefreshModels();
        Hints();
    }

    partial void OnMakeChanged(string? value)
    {
        MakeError = null;
        // Keep the option's own spelling so the combo box shows it selected.
        var match = MakeOptions.FirstOrDefault(m => SameText(m, value));
        if (match is not null && match != value)
        {
            Make = match;
            return;
        }

        RefreshModels();
        if (Model is not null && !ModelOptions.Contains(Model, StringComparer.OrdinalIgnoreCase)) Model = null;
        Hints();
    }

    partial void OnModelChanged(string? value)
    {
        ModelError = null;
        var match = ModelOptions.FirstOrDefault(m => SameText(m, value));
        if (match is not null && match != value) Model = match;
        Hints();
    }

    private void Hints()
    {
        OnPropertyChanged(nameof(ReferenceHint));
        OnPropertyChanged(nameof(ShowReferenceHint));
        RefreshFeatures();
    }

    // ------------------------------------------------------------------ commands

    [RelayCommand]
    private void Save()
    {
        ModalityError = MakeError = ModelError = SerialNumberError = CustomIntervalError = null;
        if (!_referenceModelsLoaded)
        {
            // Without the reference models an older unit would be saved unlinked from its model.
            ValidationMessage = "Could not load reference models, so the unit was not saved. Close this dialog and open it again.";
            return;
        }

        // The NOT NULL columns of the Units table.
        var required = new RequiredFields()
            .Need("Modality", Modality, e => ModalityError = e)
            .Need("Manufacturer", Make, e => MakeError = e)
            .Need("Model", Model, e => ModelError = e)
            .Need("Serial Number", SerialNumber, e => SerialNumberError = e);
        if (required.Message is { } missing)
        {
            ValidationMessage = missing;
            required.ShowFieldErrors();
            return;
        }

        var reference = FindReference(Modality, Make, Model);
        if (reference is null && !IsUnlinkedLegacy)
        {
            ValidationMessage = ModelError = "Choose a make and model from the Resources reference models.";
            return;
        }

        var interval = SelectedInterval?.Months;
        if (IsCustomInterval)
        {
            if (!TestSchedule.TryParseCustom(CustomIntervalMonths, out var custom))
            {
                ValidationMessage = CustomIntervalError = "Test interval: " + TestSchedule.CustomProblem;
                return;
            }

            interval = custom;
        }

        // Work on a copy: the unit in the list changes only after the save succeeded.
        var unit = _existing?.Clone() ?? new Units { SiteID = _site.SiteID };
        unit.Modality = Modality;
        unit.Make = reference?.Make?.Trim() ?? Make?.Trim();
        unit.Model = reference?.Model?.Trim() ?? Model?.Trim();
        unit.ReferenceModelID = reference?.Id;
        unit.SerialNumber = SerialNumber?.Trim();
        unit.ModelNumber = ModelNumber?.Trim();
        unit.LocalID = LocalID?.Trim();
        unit.Department = Department?.Trim();
        unit.Room = Room?.Trim();
        unit.Notes = Notes;
        unit.Owner = Owner?.Trim();
        unit.TestIntervalMonths = interval;
        unit.ManufactureDate = ManufactureDate?.Date;
        unit.ServiceStatus = UnitServiceStatus.ToStored(ServiceStatus);
        unit.InstallDate = InstallDate?.Date;
        unit.AcceptanceTestDate = AcceptanceTestDate?.Date;
        unit.SoftwareVersion = Blank(SoftwareVersion);
        unit.DetectorSerial = Blank(DetectorSerial);
        unit.TubeSerial = Blank(TubeSerial);
        unit.Features = Features.ToStored();
        unit.Location = Blank(Location);
        unit.RegulatedIn = RegulatedIn;
        unit.ServiceContact = Blank(ServiceContact);
        unit.ServiceContract = Blank(ServiceContract);
        unit.WarrantyEndDate = WarrantyEndDate?.Date;
        unit.ServiceContractEndDate = ServiceContractEndDate?.Date;

        // A new file name for each new photo: a save that fails (a duplicate serial number) or a unit sharing another
        // unit's serial number never replaces another unit's photo file.
        var previousPhoto = unit.PhotoPath;
        string? newPhoto = null;
        if (Photo != null && (IsNew || _photoChanged))
        {
            string? saved = null;
            var photoFailure = Attempt(() => saved = ImageService.SavePng(Photo, GlobalConfig.assetPath_Units,
                $"{unit.SiteID}_{unit.SerialNumber}_{Guid.NewGuid().ToString("N")[..8]}"), "Could not save the unit photo.");
            if (photoFailure is not null)
            {
                ValidationMessage = photoFailure;
                return;
            }
            newPhoto = saved;
            unit.PhotoPath = newPhoto;
        }

        var duplicate = false;
        ValidationMessage = Attempt(() =>
        {
            if (!IsNew)
            {
                duplicate = !EquipmentManager.EditUnit(unit);
                return;
            }

            duplicate = !EquipmentManager.AddUnit(unit);
            if (duplicate || unit.id is not { } added) return;
            if (_componentsFrom is { } from) EquipmentManager.CopyComponents(from, added);
            if (_replaces is { } retired) EquipmentManager.SetReplacement(retired, added);
        }, "Could not save the unit.");
        if (duplicate) ValidationMessage = SerialNumberError = $"A unit with serial number {unit.SerialNumber} already exists.";
        if (ValidationMessage is not null)
        {
            ImageService.DeleteStored(newPhoto, GlobalConfig.assetPath_Units);
            return;
        }

        _existing?.CopyFrom(unit);

        // The replaced photo's file goes, unless another unit still shows it.
        if (newPhoto is not null && previousPhoto is not null && previousPhoto != newPhoto
            && !EquipmentManager.GetUnits().Any(u => u.id != unit.id && u.PhotoPath == previousPhoto))
            ImageService.DeleteStored(previousPhoto, GlobalConfig.assetPath_Units);

        Result = _existing ?? unit;
        ChangedBanner.Dispose();
        if (SheetClose is { } close) close(true);
        else _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    /// <summary>Trimmed text, or null when nothing was typed.</summary>
    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>The saved unit (after a successful save).</summary>
    public Units? Result { get; private set; }

    [RelayCommand]
    private void Cancel()
    {
        ChangedBanner.Dispose();
        if (SheetClose is { } close) close(false);
        else _dialog.Close(this);
    }

    /// <summary>
    /// Set when the editor is shown in the Site Workspace's side sheet (SWS-01) instead of as a dialog: it closes the sheet, true
    /// after a save.
    /// </summary>
    public Action<bool>? SheetClose { get; set; }

    [RelayCommand]
    private async Task LoadImage(Control? anchor)
    {
        var bitmap = await ImageService.PickImageAsync(anchor, "Select Unit Image");
        if (bitmap is null) return;
        SetPhoto(bitmap);
    }

    /// <summary>A new photo chosen for the unit (saved with the unit).</summary>
    internal void SetPhoto(Bitmap bitmap)
    {
        var previous = Photo;
        Photo = bitmap;
        _photoChanged = true;
        if (!ReferenceEquals(previous, bitmap)) previous?.Dispose();   // the view shows the new one by now
    }
}
