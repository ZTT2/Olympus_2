using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Phantoms;
using Olympus_2.Models.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A number field of the Edit Simulated Unit dialog: label, unit, one-line hint, allowed range, whole numbers or not.</summary>
public sealed partial class UnitNumberField : ObservableObject
{
    public UnitNumberField(string label, string unit, string hint, double min, double max, double value, bool whole = false)
    {
        Label = label;
        Unit = unit;
        Hint = hint;
        Min = min;
        Max = max;
        IsWhole = whole;
        _text = value.ToString(whole ? "0" : "0.###", CultureInfo.InvariantCulture);
    }

    public string Label { get; }
    public string Unit { get; }
    public string Hint { get; }
    public double Min { get; }
    public double Max { get; }
    public bool IsWhole { get; }

    public string LabelWithUnit => string.IsNullOrEmpty(Unit) ? Label : $"{Label} ({Unit})";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(HasError))]
    private string _text;

    /// <summary>The typed value (a point or this computer's decimal mark, like the Reconstruct dialog), or NaN when the text is not a number.</summary>
    public double Value => Models.NumberText.ParseTyped(Text, CultureInfo.CurrentCulture).Value ?? double.NaN;

    public string? Error
    {
        get
        {
            var v = Value;
            var range = string.Create(CultureInfo.InvariantCulture, $"{Min:0.###} to {Max:0.###}") + (string.IsNullOrEmpty(Unit) ? "" : " " + Unit);
            if (double.IsNaN(v) || v < Min || v > Max) return IsWhole ? $"{Label} must be a whole number from {range}." : $"{Label} must be a number from {range}.";
            return IsWhole && v != Math.Floor(v) ? $"{Label} must be a whole number from {range}." : null;
        }
    }

    public bool HasError => Error is not null;
}

/// <summary>A group of number fields of the Edit Simulated Unit dialog (Technique, Geometry, Detector, Filtration).</summary>
public sealed record UnitFieldGroup(string Name, IReadOnlyList<UnitNumberField> Fields);

/// <summary>A scatter model the dialog offers, with its label.</summary>
public sealed record ScatterChoice(ScatterModel Model, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The Edit Simulated Unit dialog (plan §3.6): the CT parameters of a simulated unit in groups (technique with the kV default and
/// range, mAs and rotation time; geometry; detector; filtration, bowtie and grid) and its physics defaults (scatter model, scatter
/// correction, bone correction, noise). Save checks the whole definition with the library's own rules and saves it as your unit
/// (<see cref="SimulatedUnitManager"/>): <c>ParametersJson</c> is a full simulated unit definition, <c>PhysicsJson</c> the defaults.
/// A built-in is never changed: editing one saves a copy.
/// </summary>
public sealed partial class EditSimulatedUnitViewModel : ViewModelBase
{
    // Ranges are our choice, around clinical CT (no source): they keep a typo from making a unit the simulation can't run.
    private const double MinKv = 40, MaxKv = 150, MinMas = 1, MaxMas = 1000, MinRotationS = 0.2, MaxRotationS = 5;
    private const double MinRows = 1, MaxRows = 320, MinRowWidthMm = 0.1, MaxRowWidthMm = 10, MinChannels = 16, MaxChannels = 4096;
    private const double MinFanDeg = 10, MaxFanDeg = 80, MinViews = 90, MaxViews = 5000, MinSidMm = 300, MaxSidMm = 1000;
    private const double MinSddMm = 500, MaxSddMm = 1500, MinFieldMm = 100, MaxFieldMm = 800, MaxAlMm = 20, MaxCuMm = 2;

    private readonly DialogManager? _dialog;
    private readonly SimulatedUnitDefinition _start;
    private readonly SimulatedUnit? _saved;

    /// <param name="dialog">The page's dialogs.</param>
    /// <param name="start">The definition the fields start from.</param>
    /// <param name="physics">The physics defaults they start from.</param>
    /// <param name="saved">Your unit being changed, or null to save a new one (New Simulated Unit, Edit a Copy).</param>
    /// <param name="isNew">New Simulated Unit (the title and the suggested name say so).</param>
    public EditSimulatedUnitViewModel(DialogManager? dialog, SimulatedUnitDefinition start, SimulatedUnitPhysics physics, SimulatedUnit? saved, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(start);
        _dialog = dialog;
        _start = start;
        _saved = saved;
        IsNew = isNew;
        var ct = start.Ct ?? throw new ArgumentException("Only CT simulated units can be edited.", nameof(start));
        var t = ct.Technique;
        var g = ct.Geometry;
        var d = ct.Detector;
        KvDefault = new("Tube voltage", "kV", "The kV a new study starts with.", MinKv, MaxKv, t.KvDefault);
        KvMin = new("Lowest kV", "kV", "The lowest kV a study may use.", MinKv, MaxKv, t.KvMin);
        KvMax = new("Highest kV", "kV", "The highest kV a study may use.", MinKv, MaxKv, t.KvMax);
        MAs = new("Tube current-time product", "mAs", "Per rotation. Noise ∝ 1/√mAs.", MinMas, MaxMas, t.MAs);
        RotationTime = new("Rotation time", "s", "One gantry rotation.", MinRotationS, MaxRotationS, t.RotationTimeS);
        SourceToIsocentre = new("Source to isocentre", "mm", "Distance from the focal spot to the centre of rotation.", MinSidMm, MaxSidMm, g.SourceToIsocentreMm);
        SourceToDetector = new("Source to detector", "mm", "Distance from the focal spot to the detector; more than to the isocentre.", MinSddMm, MaxSddMm, g.SourceToDetectorMm);
        FanAngle = new("Fan angle", "°", "The full fan of the beam.", MinFanDeg, MaxFanDeg, g.FanAngleDeg);
        ScanField = new("Scan field diameter", "mm", "The widest object the fan covers.", MinFieldMm, MaxFieldMm, g.ScanFieldDiameterMm);
        Views = new("Views per rotation", "", "More views reduce view aliasing (streaks at the edge).", MinViews, MaxViews, g.ViewsPerRotation, whole: true);
        Rows = new("Detector rows", "", "Rows along the scanner axis.", MinRows, MaxRows, d.Rows, whole: true);
        RowWidth = new("Row width at the isocentre", "mm", "The thinnest slice the unit can acquire.", MinRowWidthMm, MaxRowWidthMm, d.RowWidthAtIsocentreMm);
        Channels = new("Channels per row", "", "Detector elements across the fan.", MinChannels, MaxChannels, d.Channels, whole: true);
        Aluminium = new("Aluminium filtration", "mm Al", "Inherent plus added filtration before the bowtie, aluminium-equivalent.", 0, MaxAlMm, ct.Filtration.AluminiumEquivalentMm);
        Copper = new("Copper filtration", "mm Cu", "Added copper; hardens the beam.", 0, MaxCuMm, ct.Filtration.CopperMm);
        Groups =
        [
            new("TECHNIQUE", [KvDefault, KvMin, KvMax, MAs, RotationTime]),
            new("GEOMETRY", [SourceToIsocentre, SourceToDetector, FanAngle, ScanField, Views]),
            new("DETECTOR", [Rows, RowWidth, Channels]),
            new("FILTRATION", [Aluminium, Copper]),
        ];
        _quarterDetectorOffset = d.QuarterDetectorOffset;
        Bowties = ct.Bowties.Select(b => b.Name).ToList();
        _defaultBowtie = ct.DefaultBowtie;
        _antiScatterGrid = ct.AntiScatterGrid;
        ScatterChoices = Enum.GetValues<ScatterModel>().Select(m => new ScatterChoice(m, ScatterLabel(m))).ToList();
        _scatter = ScatterChoices.First(c => c.Model == physics.Scatter);
        _scatterCorrection = physics.ScatterCorrection;
        _boneCorrection = physics.BoneCorrection;
        _noise = physics.Noise;
        _name = saved?.Name ?? (isNew ? "New simulated unit" : $"{start.Name} (copy)");
        foreach (var field in Groups.SelectMany(group => group.Fields))
        {
            field.PropertyChanged += (_, _) =>
            {
                ValidationMessage = null;
                IsDirty = true;
            };
        }
        // Any change of a choice or the name marks the side sheet dirty (SRD-05: Esc asks before it drops the change).
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not (nameof(IsDirty) or nameof(ValidationMessage) or nameof(HasValidationMessage))) IsDirty = true;
        };
    }

    /// <summary>A field changed since the form opened (the side sheet's unsaved-changes guard).</summary>
    [ObservableProperty] private bool _isDirty;

    /// <summary>
    /// Closes the side sheet the form is shown in (SRD-05: true when it saved); null when it is a dialog, which the page's
    /// <see cref="DialogManager"/> closes.
    /// </summary>
    public Action<bool>? CloseSheet { get; set; }

    /// <summary>The side sheet's Primary: Save for your own unit, Save as Mine for a copy of a built-in.</summary>
    public string SaveText => _saved is not null ? "Save" : "Save as Mine";

    public bool IsNew { get; }

    public string DialogTitle => _saved is not null ? "Edit Simulated Unit" : IsNew ? "New Simulated Unit" : "Edit a Copy";

    public string Subtitle => _saved is not null
        ? "Change your simulated unit. Studies already made keep their own copy of it."
        : $"Starts from {_start.Name}. Save makes your own simulated unit; built-in units can't be changed.";

    [ObservableProperty] private string _name;

    public UnitNumberField KvDefault { get; }
    public UnitNumberField KvMin { get; }
    public UnitNumberField KvMax { get; }
    public UnitNumberField MAs { get; }
    public UnitNumberField RotationTime { get; }
    public UnitNumberField SourceToIsocentre { get; }
    public UnitNumberField SourceToDetector { get; }
    public UnitNumberField FanAngle { get; }
    public UnitNumberField ScanField { get; }
    public UnitNumberField Views { get; }
    public UnitNumberField Rows { get; }
    public UnitNumberField RowWidth { get; }
    public UnitNumberField Channels { get; }
    public UnitNumberField Aluminium { get; }
    public UnitNumberField Copper { get; }

    /// <summary>The number fields, by group (the view lists them).</summary>
    public IReadOnlyList<UnitFieldGroup> Groups { get; }

    [ObservableProperty] private bool _quarterDetectorOffset;

    /// <summary>The bowtie filters the unit has; the default is the one a new study uses.</summary>
    public IReadOnlyList<string> Bowties { get; }

    [ObservableProperty] private string _defaultBowtie;

    [ObservableProperty] private bool _antiScatterGrid;

    public IReadOnlyList<ScatterChoice> ScatterChoices { get; }

    [ObservableProperty] private ScatterChoice _scatter;

    [ObservableProperty] private bool _scatterCorrection;

    [ObservableProperty] private bool _boneCorrection;

    [ObservableProperty] private bool _noise;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>The simulated unit Save made or changed, or null.</summary>
    public int? SavedUnitId { get; private set; }

    /// <summary>The scatter model's label (plan §3.4: Off / Kernel / Monte Carlo).</summary>
    public static string ScatterLabel(ScatterModel model) => model switch
    {
        ScatterModel.Kernel => "Kernel",
        ScatterModel.MonteCarlo => "Monte Carlo",
        _ => "Off",
    };

    partial void OnNameChanged(string value) => ValidationMessage = null;

    /// <summary>The definition the fields describe, checked by the library; throws <see cref="InvalidDataException"/> naming the problem.</summary>
    public SimulatedUnitDefinition BuildDefinition()
    {
        var ct = _start.Ct!;
        var key = _saved is not null || _start.Key.EndsWith(ParametricCopySuffix, StringComparison.Ordinal) ? _start.Key : _start.Key + ParametricCopySuffix;
        var description = _saved is not null ? _start.Description : $"Based on {_start.Name} ({_start.KeyAtVersion}), changed in Olympus.";
        var definition = _start with
        {
            Key = key, Version = 1, Name = (Name ?? string.Empty).Trim(), Description = description,
            Ct = ct with
            {
                Technique = new CtTechniqueDefaults(KvDefault.Value, KvMin.Value, KvMax.Value, MAs.Value, RotationTime.Value),
                Geometry = new CtGantryGeometry(SourceToIsocentre.Value, SourceToDetector.Value, FanAngle.Value, ScanField.Value, (int)Views.Value),
                Detector = new CtDetectorLayout((int)Rows.Value, RowWidth.Value, (int)Channels.Value, QuarterDetectorOffset),
                Filtration = new BeamFiltration(Aluminium.Value, Copper.Value),
                DefaultBowtie = DefaultBowtie,
                AntiScatterGrid = AntiScatterGrid,
            },
        };
        definition.Validate();
        return definition;
    }

    /// <summary>The ending of a copied simulated unit's key, as for phantoms.</summary>
    public const string ParametricCopySuffix = "-copy";

    /// <summary>The physics defaults chosen.</summary>
    public SimulatedUnitPhysics Physics => new(Scatter.Model, ScatterCorrection, BoneCorrection, Noise);

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (string.IsNullOrWhiteSpace(Name))
        {
            ValidationMessage = SimulatedUnitManager.EmptyNameMessage;
            return;
        }
        if (Groups.SelectMany(g => g.Fields).FirstOrDefault(f => f.HasError) is { } bad)
        {
            ValidationMessage = bad.Error;
            return;
        }
        SimulatedUnitDefinition definition;
        try
        {
            definition = BuildDefinition();
        }
        catch (InvalidDataException e)
        {
            // The library's own check (kV default within its range, detector beyond the isocentre, …): its sentence names the problem.
            ValidationMessage = e.Message;
            return;
        }
        ValidationMessage = Attempt(() =>
        {
            SavedUnitId = SimulatedUnitManager.Save(new SimulatedUnit
            {
                Id = _saved?.Id ?? 0, Name = Name, Modality = NewStudyViewModel.ModalityName(definition.Modality),
                BasedOnKey = _saved?.BasedOnKey ?? _start.KeyAtVersion, SourceUnitId = _saved?.SourceUnitId, SourceLabel = _saved?.SourceLabel,
                ParametersJson = SimulatedUnitJson.Write(definition), PhysicsJson = Physics.ToJson(),
            });
        }, "Could not save the simulated unit.");
        if (ValidationMessage is not null) return;
        IsDirty = false;
        if (CloseSheet is { } close) close(true);
        else _dialog?.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        if (CloseSheet is { } close) close(false);
        else _dialog?.Close(this);
    }
}
