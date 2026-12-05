using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Phantoms;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// A phantom the New Study dialog offers: a built-in synthetic one (by <c>key@version</c>), a voxel phantom (D259, by
/// <c>voxel:key@version</c>, a stub definition) or a saved one (by id), with its definition JSON.
/// </summary>
public sealed partial class PhantomChoice : ObservableObject
{
    public PhantomChoice(string name, string json, string? builtInKey, int? savedId)
    {
        Name = name;
        Json = json;
        BuiltInKey = builtInKey;
        SavedId = savedId;
    }

    public string Name { get; }

    /// <summary>The definition (the study's snapshot).</summary>
    public string Json { get; }

    public string? BuiltInKey { get; }

    public int? SavedId { get; }

    public string Source => BuiltInKey is null ? PhantomRow.MineSource
        : BuiltInKey.StartsWith(SimulationRequestMapper.RealPhantomKeyPrefix, StringComparison.Ordinal) ? PhantomRow.RealSource : PhantomRow.BuiltInSource;

    /// <summary>The thumbnail's accessible name.</summary>
    public string ThumbnailName => $"Axial slice of {Name}";

    /// <summary>An axial slice (drawn into the simulation cache), or null until it is drawn.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasThumbnail))]
    private Bitmap? _thumbnail;

    public bool HasThumbnail => Thumbnail is not null;
}

/// <summary>A segment of the New Study dialog's modality filter; checking it filters the simulated units.</summary>
public sealed partial class ModalityOption(string name, Action<string> select) : ObservableObject
{
    public string Name { get; } = name;

    [ObservableProperty] private bool _isSelected;

    partial void OnIsSelectedChanged(bool value)
    {
        if (value) select(Name);
    }
}

/// <summary>A simulated unit the New Study dialog offers: built-in or saved, with its definition JSON and modality.</summary>
public sealed record UnitChoice(string Name, string Modality, string Json, string? BuiltInKey, int? SavedId)
{
    public string Source => BuiltInKey is null ? PhantomRow.MineSource : PhantomRow.BuiltInSource;

    public string Detail => $"{Modality} · {Source}";
}

/// <summary>
/// The New Study dialog (plan §3.8): a name (prefilled "phantom · simulated unit · day"), a synthetic phantom picker
/// (built-ins first, with thumbnails) and a simulated unit picker filtered by modality (only modalities that exist are
/// offered; the filter shows once there is more than one), and Create, which saves a Draft study with snapshots of both.
/// </summary>
public sealed partial class NewStudyViewModel : ViewModelBase, IDisposable
{
    private readonly DialogManager? _dialog;
    private bool _nameEdited;
    private bool _settingName;
    private bool _disposed;

    public NewStudyViewModel(DialogManager? dialog)
    {
        _dialog = dialog;
        Phantoms = ReadPhantoms(out var newerPhantoms);
        Units = ReadUnits(out var newerUnits);
        NewerVersionNote = SavedDefinitions.NewerNote(newerPhantoms, newerUnits);
        Modalities = Units.Select(u => u.Modality).Distinct(StringComparer.Ordinal)
            .Select(m => new ModalityOption(m, selected => SelectedModality = selected)).ToList();
        _selectedModality = Modalities.FirstOrDefault()?.Name;
        if (Modalities.Count > 0) Modalities[0].IsSelected = true;
        _selectedPhantom = Phantoms.FirstOrDefault();
        _visibleUnits = UnitsOf(_selectedModality);
        _selectedUnit = _visibleUnits.FirstOrDefault();
        SuggestName();
        ThumbnailsTask = DrawThumbnailsAsync();
    }

    public string DialogTitle => "New Study";

    public string Subtitle => "Pick a synthetic or voxel phantom and a simulated unit. The study starts as a Draft; Acquire makes its images.";

    /// <summary>Built-in phantoms first (by key), then your own (by name).</summary>
    public IReadOnlyList<PhantomChoice> Phantoms { get; }

    /// <summary>Says how many saved phantoms and units a newer Olympus wrote and are left out; null when none were.</summary>
    public string? NewerVersionNote { get; }

    public bool HasNewerVersionNote => NewerVersionNote is not null;

    /// <summary>Every simulated unit, built-ins first.</summary>
    public IReadOnlyList<UnitChoice> Units { get; }

    /// <summary>The modalities of the simulated units that exist (CT in v1).</summary>
    public IReadOnlyList<ModalityOption> Modalities { get; }

    /// <summary>The modality filter shows only when there is a choice.</summary>
    public bool HasModalityChoice => Modalities.Count > 1;

    [ObservableProperty] private string? _selectedModality;

    /// <summary>The simulated units of the selected modality.</summary>
    [ObservableProperty] private IReadOnlyList<UnitChoice> _visibleUnits;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private PhantomChoice? _selectedPhantom;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private UnitChoice? _selectedUnit;

    [ObservableProperty] private string? _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>The Draft study Create made (the page opens it), or null.</summary>
    public int? CreatedStudyId { get; private set; }

    /// <summary>The phantom thumbnails being drawn (tests await it).</summary>
    public Task ThumbnailsTask { get; }

    partial void OnSelectedModalityChanged(string? value)
    {
        VisibleUnits = UnitsOf(value);
        if (SelectedUnit is null || !VisibleUnits.Contains(SelectedUnit)) SelectedUnit = VisibleUnits.FirstOrDefault();
    }

    partial void OnSelectedPhantomChanged(PhantomChoice? value) => SuggestName();

    partial void OnSelectedUnitChanged(UnitChoice? value) => SuggestName();

    partial void OnNameChanged(string? value)
    {
        if (!_settingName) _nameEdited = true;
        ValidationMessage = null;
    }

    /// <summary>"phantom · simulated unit · 14 Nov", until the user types a name of their own.</summary>
    private void SuggestName()
    {
        if (_nameEdited) return;
        _settingName = true;
        Name = SuggestedName(SelectedPhantom?.Name, SelectedUnit?.Name, DateTime.Now);
        _settingName = false;
    }

    /// <summary>The prefilled name, cut to the study name's limit.</summary>
    internal static string SuggestedName(string? phantom, string? unit, DateTime day)
    {
        var parts = new[] { phantom, unit, day.ToString("d MMM", CultureInfo.CurrentCulture) }.Where(p => !string.IsNullOrWhiteSpace(p));
        var name = string.Join(" · ", parts);
        return name.Length <= SimulationManager.MaxNameLength ? name : name[..SimulationManager.MaxNameLength].TrimEnd();
    }

    private bool CanCreate() => SelectedPhantom is not null && SelectedUnit is not null;

    /// <summary>Saves a Draft study with snapshots of the phantom and the simulated unit and a new seed, then closes.</summary>
    [RelayCommand(CanExecute = nameof(CanCreate))]
    private void Create()
    {
        ValidationMessage = null;
        if (SelectedPhantom is not { } phantom || SelectedUnit is not { } unit) return;
        var study = new SimulatedStudy
        {
            Name = Name ?? string.Empty,
            BuiltInPhantomKey = phantom.BuiltInKey,
            PhantomId = phantom.SavedId,
            PhantomSnapshotJson = phantom.Json,
            BuiltInUnitKey = unit.BuiltInKey,
            SimulatedUnitId = unit.SavedId,
            UnitSnapshotJson = unit.Json,
            Quality = SimulationQuality.Realistic,
            Seed = Random.Shared.NextInt64(1, int.MaxValue),
        };
        ValidationMessage = Attempt(() => CreatedStudyId = SimulationManager.CreateStudy(study), "Could not create the study.");
        if (ValidationMessage is not null) return;
        _dialog?.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog?.Close(this);

    private IReadOnlyList<UnitChoice> UnitsOf(string? modality) => Units.Where(u => u.Modality == modality).ToList();

    private static List<PhantomChoice> ReadPhantoms(out int newer)
    {
        var registry = BuiltInDefinitions.Phantoms;
        var choices = registry.KeysAtVersion.Select(k => k.Split('@')[0]).Distinct(StringComparer.Ordinal)
            .Select(registry.Latest)
            .Select(p => new PhantomChoice(p.Name, PhantomJson.Write(p), p.KeyAtVersion, null)).ToList();
        // D259: the real-anatomy phantoms on this computer, by their voxel key
        var folder = Olympus_2.Services.SimRad.SimRadVoxelPhantoms.ForApp();
        foreach (var real in Olympus_2.Services.SimRad.SimRadVoxelPhantoms.RealPhantoms.Where(r => System.IO.File.Exists(folder.PathOf(r.File))))
        {
            var stub = new PhantomDefinition(1, real.File.Key, real.File.Version, real.Name, real.UsedFor, [new PhantomModule("patient", [])]);
            choices.Add(new PhantomChoice(real.Name, PhantomJson.Write(stub), SimulationRequestMapper.RealPhantomKey(real), null));
        }
        newer = 0;
        foreach (var saved in PhantomManager.All())
        {
            if (SavedDefinitions.TryRead(saved.DefinitionJson, PhantomJson.Read, "phantom", saved.Name, out var isNewer) is not null)
                choices.Add(new PhantomChoice(saved.Name, saved.DefinitionJson, null, saved.Id));
            else if (isNewer) newer++;
        }
        return choices;
    }

    private static List<UnitChoice> ReadUnits(out int newer)
    {
        var registry = BuiltInDefinitions.Units;
        var choices = registry.KeysAtVersion.Select(k => k.Split('@')[0]).Distinct(StringComparer.Ordinal)
            .Select(registry.Latest)
            .Select(u => new UnitChoice(u.Name, ModalityName(u.Modality), SimulatedUnitJson.Write(u), u.KeyAtVersion, null)).ToList();
        newer = 0;
        // A saved simulated unit is offered when its parameters are a whole simulated unit definition (the Edit Simulated
        // Unit dialog, step 6.9, saves them so); that definition is the study's snapshot.
        foreach (var saved in SimulatedUnitManager.All())
        {
            if (SavedDefinitions.TryRead(saved.ParametersJson, SimulatedUnitJson.Read, "simulated unit", saved.Name, out var isNewer) is { } definition)
                choices.Add(new UnitChoice(saved.Name, ModalityName(definition.Modality), saved.ParametersJson, null, saved.Id));
            else if (isNewer) newer++;
        }
        return choices;
    }

    /// <summary>The modality as the dialog names it.</summary>
    public static string ModalityName(SimulatedUnitModality modality) => modality switch
    {
        SimulatedUnitModality.Ct => "CT",
        _ => modality.ToString(),
    };

    private async Task DrawThumbnailsAsync()
    {
        var store = SimulationStore.Default;
        foreach (var phantom in Phantoms)
        {
            if (_disposed) return;
            var real = phantom.BuiltInKey is { } key ? Olympus_2.Services.SimRad.SimRadVoxelPhantoms.RealPhantoms.FirstOrDefault(r => SimulationRequestMapper.RealPhantomKey(r) == key) : null;
            var path = real is null ? await SimulationThumbnails.PhantomThumbnailAsync(store, phantom.Json)
                : await SimulationThumbnails.VoxelSliceAsync(store, real.File.Key + "@" + real.File.Version.ToString(CultureInfo.InvariantCulture),
                    () => Olympus_2.Services.SimRad.SimRadVoxelPhantoms.ForApp().TryLoad(real.File), PhantomSliceOrientation.Axial);
            if (path is not null && !_disposed) phantom.Thumbnail = StudiesTabViewModel.LoadBitmap(path);
        }
    }

    /// <summary>The dialog closed: stops the thumbnail loop and disposes the bitmaps it drew.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var phantom in Phantoms)
        {
            var bitmap = phantom.Thumbnail;
            phantom.Thumbnail = null;
            bitmap?.Dispose();
        }
    }
}
