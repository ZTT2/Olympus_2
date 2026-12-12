using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Training;

namespace Olympus_2.ViewModels.SimPhysics;

/// <summary>
/// The instructor case builder (SPH.15): a unit, a phantom, a setting (the fault and its size), the case file, the causes with the model
/// answer, an explanation and hints, saved as a case other staff get through sync. The image preview follows the setting.
/// </summary>
public sealed partial class CaseBuilderViewModel : ObservableObject
{
    private readonly int? _id;
    private readonly Action<PhysicsCase> _save;
    private readonly Action _cancel;

    public CaseBuilderViewModel(PhysicsCase? editing, IReadOnlyList<string> units, IReadOnlyList<string> phantoms, Action<PhysicsCase> save, Action cancel)
    {
        _save = save;
        _cancel = cancel;
        Units = units;
        Phantoms = phantoms;
        _id = editing?.Id;
        if (editing is not null)
        {
            Title = editing.Title;
            Modality = editing.Modality;
            UnitLabel = editing.UnitLabel;
            PhantomLabel = editing.PhantomLabel;
            Artifact = editing.Artifact;
            Strength = editing.Strength;
            Part = editing.Part;
            ServiceLog = editing.ServiceLog;
            _qcNumbers = string.Join(Environment.NewLine, editing.QcNumbers);
            Symptom = editing.Symptom;
            _causes = string.Join(Environment.NewLine, editing.Causes);
            Answer = editing.Answer;
            Explanation = editing.Explanation;
            _hints = string.Join(Environment.NewLine, editing.Hints);
        }

        Preview = TrainingImages.Make(Artifact, Strength);
    }

    public string Heading => _id is null ? "New case" : "Edit case";
    public IReadOnlyList<string> Units { get; }
    public IReadOnlyList<string> Phantoms { get; }
    public static IReadOnlyList<string> Modalities { get; } = ["CT", "DX"];
    public static IReadOnlyList<Choice<ArtifactKind>> Artifacts { get; } = Enum.GetValues<ArtifactKind>().Select(a => new Choice<ArtifactKind>(a, Flashcards.NameOf(a))).ToList();
    public static IReadOnlyList<Choice<MachinePart>> Parts { get; } = Enum.GetValues<MachinePart>().Select(p => new Choice<MachinePart>(p, PhysicsCases.PartLabel(p))).ToList();

    /// <summary>The fault size for the number box (a decimal, as NumericUpDown keeps it).</summary>
    public decimal? StrengthValue
    {
        get => (decimal)Strength;
        set => Strength = (double)(value ?? 0);
    }

    /// <summary>The fault picked in the list (sets <see cref="Artifact"/>).</summary>
    public Choice<ArtifactKind> ArtifactChoice
    {
        get => Artifacts.First(a => a.Value == Artifact);
        set { if (value is not null) Artifact = value.Value; }
    }

    /// <summary>The part picked in the list (sets <see cref="Part"/>).</summary>
    public Choice<MachinePart> PartChoice
    {
        get => Parts.First(p => p.Value == Part);
        set { if (value is not null) Part = value.Value; }
    }

    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _modality = "CT";
    [ObservableProperty] private string? _unitLabel;
    [ObservableProperty] private string? _phantomLabel;
    [ObservableProperty] private ArtifactKind _artifact = ArtifactKind.Cupping;
    [ObservableProperty] private double _strength = 8;
    [ObservableProperty] private MachinePart _part = MachinePart.Detector;
    [ObservableProperty] private string _serviceLog = string.Empty;
    [ObservableProperty] private string _qcNumbers = string.Empty;
    [ObservableProperty] private string _symptom = string.Empty;
    [ObservableProperty] private string _causes = string.Empty;
    [ObservableProperty] private string _answer = string.Empty;
    [ObservableProperty] private string _explanation = string.Empty;
    [ObservableProperty] private string _hints = string.Empty;
    [ObservableProperty] private string? _problem;
    [ObservableProperty] private TrainingImage _preview = TrainingImages.Make(ArtifactKind.Cupping, 8);

    partial void OnArtifactChanged(ArtifactKind value) => Preview = TrainingImages.Make(value, Strength);
    partial void OnStrengthChanged(double value) => Preview = TrainingImages.Make(Artifact, value);

    /// <summary>The case as typed (pure; not checked).</summary>
    public PhysicsCase ToCase() => new()
    {
        Id = _id, Key = _id is { } id ? TrainingCaseStore.KeyOf(id) : "new", Title = Title.Trim(), Modality = Modality,
        UnitLabel = UnitLabel?.Trim() ?? string.Empty, PhantomLabel = PhantomLabel?.Trim(), ServiceLog = ServiceLog.Trim(),
        QcNumbers = TrainingCaseStore.Lines(QcNumbers), Symptom = Symptom.Trim(), Causes = TrainingCaseStore.Lines(Causes),
        Answer = Answer.Trim(), Explanation = Explanation.Trim(), Artifact = Artifact, Strength = Strength, Part = Part,
        Hints = TrainingCaseStore.Lines(Hints), CreatedBy = GlobalConfig.currentUser?.DisplayName
    };

    [RelayCommand]
    private void Save()
    {
        Problem = null;
        var physicsCase = ToCase();
        if (TrainingCaseStore.Problem(physicsCase) is { } problem)
        {
            Problem = problem;
            return;
        }

        try
        {
            _save(physicsCase);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e) // the Problem check above already refused what Save would throw ArgumentException for
        {
            Problem = "Could not save the case. The details are in the log.";
            Services.LogService.Error("Sim Physics: save case", e);
        }
    }

    [RelayCommand]
    private void Cancel() => _cancel();

    /// <summary>Fills the answer with the first cause (a quick start when the first line is the right one).</summary>
    [RelayCommand]
    private void UseFirstCause() => Answer = TrainingCaseStore.Lines(Causes).FirstOrDefault() ?? Answer;
}
