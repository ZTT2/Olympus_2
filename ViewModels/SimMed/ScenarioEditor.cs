using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;

namespace Olympus_2.ViewModels.SimMed;

/// <summary>A labelled value for an editor's pickers ("No change" is a null value).</summary>
public sealed record Choice<T>(string Name, T Value)
{
    public override string ToString() => Name;
}

/// <summary>
/// Prepare › scenario editor (D152): the scenario's name and brief, the patient (with built-in and saved comorbidities),
/// the resting vitals, and its phases (what each does on entry, how it moves on, what is expected of the team).
/// <see cref="Build"/> makes the <see cref="Scenario"/>; <see cref="Problems"/> says what stops it from being saved.
/// No reference to the page (D52): the page saves what <see cref="Build"/> returns.
/// </summary>
public sealed partial class ScenarioEditor : ObservableObject
{
    public ScenarioEditor(Scenario scenario, int savedId, bool canEdit)
    {
        SavedId = savedId;
        CanEdit = canEdit;
        _name = scenario.Name;
        _brief = scenario.Brief;
        var p = scenario.Patient;
        _patientName = p.Name;
        _age = p.AgeYears;
        _sex = p.Sex;
        _weight = (decimal)p.WeightKg;
        _height = (decimal)p.HeightCm;
        _allergies = p.Allergies;
        _complaint = p.PresentingComplaint;
        Comorbidities = Models.SimMed.Comorbidities.All.Select(c => new EditorChip(c.Name, c.ShortName, Changed) { IsOn = p.Has(c.Kind), Kind = c.Kind })
            .Concat(Models.SimMed.Comorbidities.Custom.Select(c => new EditorChip(c.Name, c.ShortName, Changed) { IsOn = p.Has(c), Custom = c }))
            .ToList();
        // A saved comorbidity the patient has that this installation's library lacks is kept, shown as on.
        foreach (var missing in p.CustomComorbidities.Where(c => Models.SimMed.Comorbidities.FindCustom(c.Key) is null))
            Comorbidities.Add(new EditorChip(missing.Name, missing.ShortName, Changed) { IsOn = true, Custom = missing });
        Baseline = new VitalsEditor(scenario.Baseline, Changed);
        var bleed = scenario.BrainBleed;
        // A kind the editor doesn't offer yet (one Sim Rad can't paint) is kept, listed after the offered ones.
        var kinds = SimBrainBleedTypes.Offered.ToList();
        if (bleed?.Type is { } kept && !kinds.Contains(kept)) kinds.Add(kept);
        BleedTypes = [AutoBleedType, .. kinds.Select(k => new Choice<SimBrainBleedType?>(SimBrainBleedTypes.Name(k), k))];
        _bleedType = BleedTypes.First(c => c.Value == bleed?.Type);
        _bleedSide = BleedSides.First(c => c.Value == bleed?.Side);
        _bleedGcs = bleed?.Gcs;
        _difficulty = scenario.Difficulty ?? SimDifficulty.Standard;
        foreach (var q in scenario.Questions ?? []) Questions.Add(new QuestionEditor(q.Question, q.Answer, RemoveQuestion, Changed));
        foreach (var phase in scenario.Phases) Phases.Add(new PhaseEditor(this, phase));
        foreach (var (phase, source) in Phases.Zip(scenario.Phases)) phase.LoadTriggers(source);
        Phases.CollectionChanged += (_, _) => PhasesChanged();
        _ready = true;
        PhasesChanged();
        IsDirty = false;   // the first check above is part of building the editor, not a change
    }

    /// <summary>The saved scenario's id; 0 for a new one (or a copy).</summary>
    public int SavedId { get; }

    /// <summary>False for a built-in scenario or one a client account may not change: it can only be copied.</summary>
    public bool CanEdit { get; }

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _brief;
    [ObservableProperty] private string _patientName;
    [ObservableProperty] private decimal? _age;
    [ObservableProperty] private PatientSex _sex;
    [ObservableProperty] private decimal? _weight;
    [ObservableProperty] private decimal? _height;
    [ObservableProperty] private string _allergies;
    [ObservableProperty] private string _complaint;
    [ObservableProperty] private string _problemText = string.Empty;

    public IReadOnlyList<PatientSex> Sexes { get; } = Enum.GetValues<PatientSex>();
    public List<EditorChip> Comorbidities { get; }
    public VitalsEditor Baseline { get; }
    public ObservableCollection<PhaseEditor> Phases { get; } = [];

    /// <summary>The phases by name, for "moves on to".</summary>
    public IReadOnlyList<Choice<int>> PhaseTargets { get; private set; } = [];

    public IReadOnlyList<Choice<string>> Actions { get; } = SimActions.All().Select(a => new Choice<string>(a.Name, a.Key)).ToList();

    public bool HasProblems => ProblemText.Length > 0;

    // ---- brain bleed (D193): used when this scenario's patient has an intracranial haemorrhage ----

    private static readonly Choice<SimBrainBleedType?> AutoBleedType = new("Auto (by injury, age and lytics)", null);

    /// <summary>Brain bleed type: Auto (Sim Rad's rule), then the kinds Sim Rad paints.</summary>
    public IReadOnlyList<Choice<SimBrainBleedType?>> BleedTypes { get; }

    /// <summary>Brain bleed side: Auto (the blown pupil's side), left or right.</summary>
    public static IReadOnlyList<Choice<SimBodySide?>> BleedSides { get; } =
        [new("Auto (pupil)", null), new("Left", SimBodySide.Left), new("Right", SimBodySide.Right)];

    [ObservableProperty] private Choice<SimBrainBleedType?> _bleedType;
    [ObservableProperty] private Choice<SimBodySide?> _bleedSide;

    /// <summary>The GCS the bleed alone causes, 3-15; empty for the complication's own (9).</summary>
    [ObservableProperty] private decimal? _bleedGcs;

    partial void OnBleedTypeChanged(Choice<SimBrainBleedType?> value) => Changed();
    partial void OnBleedSideChanged(Choice<SimBodySide?> value) => Changed();
    partial void OnBleedGcsChanged(decimal? value) => Changed();

    /// <summary>The brain bleed as edited; null when every part is Auto.</summary>
    public ScenarioBrainBleed? BrainBleed()
    {
        var bleed = new ScenarioBrainBleed(BleedType?.Value, BleedSide?.Value,
            BleedGcs is { } g ? Math.Clamp((int)Math.Round(g), 3, 15) : null);
        return bleed.IsAuto ? null : bleed;
    }

    partial void OnNameChanged(string value) => Changed();
    partial void OnProblemTextChanged(string value) => OnPropertyChanged(nameof(HasProblems));

    // ---- difficulty (SMD.12), patient questions (SMD.08), phase map (SMD.09) ----

    public IReadOnlyList<SimDifficulty> Difficulties => SimDifficulties.All;

    [ObservableProperty] private SimDifficulty _difficulty;

    partial void OnDifficultyChanged(SimDifficulty value) => Changed();

    /// <summary>The questions the team may ask the patient or family, with the answers the instructor releases.</summary>
    public ObservableCollection<QuestionEditor> Questions { get; } = [];

    [RelayCommand]
    private void AddQuestion()
    {
        Questions.Add(new QuestionEditor(string.Empty, string.Empty, RemoveQuestion, Changed));
        Changed();
    }

    private void RemoveQuestion(QuestionEditor q)
    {
        Questions.Remove(q);
        Changed();
    }

    /// <summary>The phases as edited, as a flow chart: triggers as arrows, unreached phases marked.</summary>
    [ObservableProperty] private PhaseMap _map = PhaseMap.Empty;

    /// <summary>What the map shows wrong: phases nothing reaches, or no end phase.</summary>
    public IReadOnlyList<string> MapWarnings => Map.Warnings();

    partial void OnMapChanged(PhaseMap value) => OnPropertyChanged(nameof(MapWarnings));

    [RelayCommand]
    private void AddPhase() => Phases.Add(new PhaseEditor(this, new ScenarioPhase($"Phase {Phases.Count + 1}", PhaseEntry.Nothing, [], [])));

    internal void Remove(PhaseEditor phase)
    {
        var index = Phases.IndexOf(phase);
        if (index < 0) return;
        Phases.RemoveAt(index);
        // Triggers that pointed past the removed phase move down one; those that pointed at it are dropped.
        foreach (var p in Phases) p.PhaseRemoved(index);
    }

    internal void Move(PhaseEditor phase, int by)
    {
        var from = Phases.IndexOf(phase);
        var to = from + by;
        if (from < 0 || to < 0 || to >= Phases.Count) return;
        Phases.Move(from, to);
        foreach (var p in Phases) p.PhaseMoved(from, to);
    }

    /// <summary>Resting vitals that suit the patient's comorbidities (normal adult values moved by them).</summary>
    [RelayCommand]
    private void SuggestBaseline() => Baseline.Load(Patient().SuggestedBaseline(PatientPresets.NormalAdult.Vitals));

    private void PhasesChanged()
    {
        PhaseTargets = Phases.Select((p, i) => new Choice<int>($"{i + 1}. {p.Name}", i)).ToList();
        OnPropertyChanged(nameof(PhaseTargets));
        foreach (var p in Phases) p.TargetsChanged();
        Changed();
    }

    internal void PhaseRenamed() => PhasesChanged();

    // Checks wait until the editor is built: the parts report changes while they are made.
    private readonly bool _ready;

    /// <summary>True once a field changed after the editor opened: the side sheet asks before Esc or Cancel throws it away (SMD-07).</summary>
    [ObservableProperty] private bool _isDirty;

    internal void Changed()
    {
        if (!_ready) return;
        IsDirty = true;
        var scenario = Build();
        ProblemText = string.Join(" ", scenario.Problems());
        Map = scenario.Phases.All(p => p.Triggers.All(t => t.GoTo >= 0 && t.GoTo < scenario.Phases.Count)) ? PhaseMap.Of(scenario) : Map;
    }

    public SimPatient Patient() => new SimPatient(
            string.IsNullOrWhiteSpace(PatientName) ? "Sim Patient" : PatientName.Trim(), (int)(Age ?? 45), Sex, (double)(Weight ?? 80),
            (double)(Height ?? 175), (Allergies ?? string.Empty).Trim(), (Complaint ?? string.Empty).Trim(),
            Comorbidities.Where(c => c.IsOn && c.Kind is not null).Select(c => c.Kind!.Value).ToHashSet())
        { CustomComorbidities = Comorbidities.Where(c => c.IsOn && c.Custom is not null).Select(c => c.Custom!).ToList() }.Clamped();

    /// <summary>The scenario as edited.</summary>
    public Scenario Build() =>
        new((Name ?? string.Empty).Trim(), (Brief ?? string.Empty).Trim(), Patient(), Baseline.Build(), Phases.Select(p => p.Build()).ToList())
        {
            BrainBleed = BrainBleed(),
            Difficulty = Difficulty == SimDifficulty.Standard ? null : Difficulty,
            Questions = Questions.Count == 0 ? null : Questions.Select(q => new PatientQuestion((q.Question ?? string.Empty).Trim(), (q.Answer ?? string.Empty).Trim())).ToList(),
        };
}

/// <summary>A question the team may ask the patient or family, and its answer, in the scenario editor (SMD.08).</summary>
public sealed partial class QuestionEditor(string question, string answer, Action<QuestionEditor> remove, Action changed) : ObservableObject
{
    [ObservableProperty] private string _question = question;
    [ObservableProperty] private string _answer = answer;

    partial void OnQuestionChanged(string value) => changed();
    partial void OnAnswerChanged(string value) => changed();

    [RelayCommand]
    private void Remove() => remove(this);
}

/// <summary>A comorbidity on/off in the scenario editor: a built-in one (<see cref="Kind"/>) or a saved one (<see cref="Custom"/>).</summary>
public sealed partial class EditorChip(string name, string shortName, Action changed) : ObservableObject
{
    public string Name { get; } = name;
    public string ShortName { get; } = shortName;
    public Comorbidity? Kind { get; init; }
    public CustomComorbidity? Custom { get; init; }
    public ComplicationKind? ComplicationKind { get; init; }
    [ObservableProperty] private bool _isOn;
    partial void OnIsOnChanged(bool value) => changed();
}

/// <summary>A full set of vitals in an editor (the scenario's resting vitals).</summary>
public sealed partial class VitalsEditor : ObservableObject
{
    private readonly Action _changed;

    public VitalsEditor(PatientVitals v, Action changed)
    {
        _changed = changed;
        Load(v);
    }

    [ObservableProperty] private decimal? _heartRate;
    [ObservableProperty] private decimal? _respiratoryRate;
    [ObservableProperty] private decimal? _spO2;
    [ObservableProperty] private decimal? _etCo2;
    [ObservableProperty] private decimal? _temperature;
    [ObservableProperty] private decimal? _systolic;
    [ObservableProperty] private decimal? _diastolic;
    [ObservableProperty] private decimal? _cvp;

    public void Load(PatientVitals v)
    {
        HeartRate = v.HeartRate;
        RespiratoryRate = v.RespiratoryRate;
        SpO2 = v.SpO2;
        EtCo2 = v.EtCo2;
        Temperature = (decimal)v.Temperature;
        Systolic = v.ArtSystolic;
        Diastolic = v.ArtDiastolic;
        Cvp = v.Cvp;
        _changed();
    }

    public PatientVitals Build()
    {
        int I(decimal? d, int fallback) => d is { } x ? (int)Math.Round(x) : fallback;
        var n = PatientPresets.NormalAdult.Vitals;
        var sys = I(Systolic, n.ArtSystolic);
        var dia = I(Diastolic, n.ArtDiastolic);
        return new PatientVitals(I(HeartRate, n.HeartRate), I(RespiratoryRate, n.RespiratoryRate), I(SpO2, n.SpO2), I(EtCo2, n.EtCo2),
            (double)(Temperature ?? (decimal)n.Temperature), sys, dia, I(Cvp, n.Cvp), sys, dia).Clamped();
    }
}

/// <summary>One phase in the scenario editor.</summary>
public sealed partial class PhaseEditor : ObservableObject
{
    private readonly ScenarioEditor _owner;

    public PhaseEditor(ScenarioEditor owner, ScenarioPhase phase)
    {
        _owner = owner;
        _name = phase.Name;
        _cue = phase.Cue ?? string.Empty;
        var v = phase.OnEntry.Vitals;
        _heartRate = v?.HeartRate;
        _respiratoryRate = v?.RespiratoryRate;
        _spO2 = v?.SpO2;
        _systolic = v?.Systolic;
        _diastolic = v?.Diastolic;
        _temperature = v?.Temperature is { } t ? (decimal)t : null;
        _rhythm = Rhythms.First(r => r.Value == phase.OnEntry.Rhythm);
        Complications = Models.SimMed.Complications.All
            .Select(c => new EditorChip(c.Name, c.Name, owner.Changed) { IsOn = phase.OnEntry.Complications?.Contains(c.Kind) == true, ComplicationKind = c.Kind })
            .ToList();
        foreach (var b in phase.OnEntry.Bleeds ?? []) Bleeds.Add(new BleedEditor(b.Site, b.RateMlPerMin, Bleeds.Remove, owner.Changed));
        foreach (var i in phase.OnEntry.Injuries ?? []) Injuries.Add(new InjuryEditor(i, Injuries.Remove, owner.Changed));
        foreach (var e in phase.Expected) Expected.Add(new ExpectedEditor(this, e.ActionKey, e.BySeconds));
    }

    [ObservableProperty] private string _name;
    [ObservableProperty] private decimal? _heartRate;
    [ObservableProperty] private decimal? _respiratoryRate;
    [ObservableProperty] private decimal? _spO2;
    [ObservableProperty] private decimal? _systolic;
    [ObservableProperty] private decimal? _diastolic;
    [ObservableProperty] private decimal? _temperature;
    [ObservableProperty] private Choice<CardiacRhythm?> _rhythm;

    /// <summary>What the instructor says or does as the phase starts (SMD.19, on the cue sheet).</summary>
    [ObservableProperty] private string _cue;

    partial void OnCueChanged(string value) => _owner.Changed();

    public static IReadOnlyList<Choice<CardiacRhythm?>> Rhythms { get; } =
        [new("No change", null), .. CardiacRhythms.All.Select(r => new Choice<CardiacRhythm?>(r.Name, r.Rhythm))];

    public IReadOnlyList<BleedSite> Sites { get; } = BleedSites.Startable;
    public List<EditorChip> Complications { get; }
    public ObservableCollection<BleedEditor> Bleeds { get; } = [];

    /// <summary>The internal injuries this phase starts (D207); one present on arrival goes in the first phase.</summary>
    public ObservableCollection<InjuryEditor> Injuries { get; } = [];
    public ObservableCollection<TriggerEditor> Triggers { get; } = [];
    public ObservableCollection<ExpectedEditor> Expected { get; } = [];
    public ScenarioEditor Owner => _owner;

    partial void OnNameChanged(string value) => _owner.PhaseRenamed();

    internal void LoadTriggers(ScenarioPhase phase)
    {
        foreach (var t in phase.Triggers) Triggers.Add(new TriggerEditor(this, t));
    }

    [RelayCommand] private void Remove() => _owner.Remove(this);
    [RelayCommand] private void MoveUp() => _owner.Move(this, -1);
    [RelayCommand] private void MoveDown() => _owner.Move(this, +1);

    [RelayCommand]
    private void AddBleed() => Bleeds.Add(new BleedEditor(BleedSite.LeftThigh, 120, Bleeds.Remove, _owner.Changed));

    [RelayCommand]
    private void AddInjury()
    {
        Injuries.Add(new InjuryEditor(new InjuryStart(InternalInjuryKind.LiverLaceration, 3), Injuries.Remove, _owner.Changed));
        _owner.Changed();
    }

    [RelayCommand]
    private void AddTrigger()
    {
        var next = Math.Min(_owner.Phases.IndexOf(this) + 1, _owner.Phases.Count - 1);
        Triggers.Add(new TriggerEditor(this, PhaseTrigger.After(120, Math.Max(0, next))));
        _owner.Changed();
    }

    [RelayCommand]
    private void AddExpected()
    {
        Expected.Add(new ExpectedEditor(this, _owner.Actions[0].Value, 120));
        _owner.Changed();
    }

    internal void Changed() => _owner.Changed();

    internal void TargetsChanged()
    {
        foreach (var t in Triggers) t.TargetsChanged();
    }

    internal void PhaseRemoved(int index)
    {
        foreach (var t in Triggers.ToList())
        {
            if (t.GoTo == index) Triggers.Remove(t);
            else if (t.GoTo > index) t.GoTo--;
        }
    }

    internal void PhaseMoved(int from, int to)
    {
        foreach (var t in Triggers)
            if (t.GoTo == from) t.GoTo = to;
            else if (from < to && t.GoTo > from && t.GoTo <= to) t.GoTo--;
            else if (from > to && t.GoTo >= to && t.GoTo < from) t.GoTo++;
    }

    public ScenarioPhase Build()
    {
        int? I(decimal? d) => d is { } x ? (int)Math.Round(x) : null;
        var vitals = new VitalsPatch(I(HeartRate), I(RespiratoryRate), I(SpO2), null, Temperature is { } t ? (double)t : null, I(Systolic), I(Diastolic));
        var hasVitals = vitals != new VitalsPatch();
        var complications = Complications.Where(c => c.IsOn).Select(c => c.ComplicationKind!.Value).ToList();
        var bleeds = Bleeds.Select(b => new BleedStart(b.Site, (double)(b.Rate ?? 0))).Where(b => b.RateMlPerMin > 0).ToList();
        var injuries = Injuries.Select(i => i.Build()).ToList();
        var entry = new PhaseEntry(hasVitals ? vitals : null, Rhythm.Value, complications.Count == 0 ? null : complications, bleeds.Count == 0 ? null : bleeds,
            injuries.Count == 0 ? null : injuries);
        return new ScenarioPhase((Name ?? string.Empty).Trim(), entry, Triggers.Select(t => t.Build()).ToList(),
            Expected.Select(e => new ExpectedAction(e.Action?.Value ?? string.Empty, (double)(e.BySeconds ?? 0))).ToList())
        {
            Cue = string.IsNullOrWhiteSpace(Cue) ? null : Cue.Trim(),
        };
    }
}

/// <summary>A bleed a phase starts, in the editor.</summary>
public sealed partial class BleedEditor(BleedSite site, double rate, Func<BleedEditor, bool> remove, Action changed) : ObservableObject
{
    [ObservableProperty] private BleedSite _site = site;
    [ObservableProperty] private decimal? _rate = (decimal)rate;
    partial void OnSiteChanged(BleedSite value) => changed();
    partial void OnRateChanged(decimal? value) => changed();

    [RelayCommand]
    private void Remove()
    {
        remove(this);
        changed();
    }
}

/// <summary>
/// An internal injury a phase starts, in the editor (D207): its kind, AAST grade and bleed rate; an empty rate is the grade's default,
/// shown as the placeholder.
/// </summary>
public sealed partial class InjuryEditor : ObservableObject
{
    private readonly Func<InjuryEditor, bool> _remove;
    private readonly Action _changed;

    public InjuryEditor(InjuryStart injury, Func<InjuryEditor, bool> remove, Action changed)
    {
        _remove = remove;
        _changed = changed;
        _kind = Kinds.First(k => k.Value == injury.Kind);
        // A grade outside I-V (a hand-edited file) is kept, so the scenario's problem says so instead of the editor hiding it.
        _grade = Grades.FirstOrDefault(g => g.Value == injury.Grade) ?? new Choice<int>(injury.Grade.ToString(System.Globalization.CultureInfo.InvariantCulture), injury.Grade);
        _rate = injury.RateMlPerMin is { } r ? (decimal)r : null;
    }

    public static IReadOnlyList<Choice<InternalInjuryKind>> Kinds { get; } =
        InternalInjuries.All.Select(i => new Choice<InternalInjuryKind>(i.Name, i.Kind)).ToList();

    public static IReadOnlyList<Choice<int>> Grades { get; } =
        Enumerable.Range(InternalInjuries.MinGrade, InternalInjuries.MaxGrade - InternalInjuries.MinGrade + 1)
            .Select(g => new Choice<int>("Grade " + InternalInjuries.GradeName(g), g)).ToList();

    [ObservableProperty] private Choice<InternalInjuryKind> _kind;
    [ObservableProperty] private Choice<int> _grade;

    /// <summary>The internal bleed rate, mL/min; empty for the grade's default.</summary>
    [ObservableProperty] private decimal? _rate;

    /// <summary>"Auto: 10" (the grade's default, mL/min), shown while the rate is empty.</summary>
    public string RatePlaceholder => "Auto: " + DefaultRate.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture);

    // A ComboBox may clear its selection while it is built: fall back to the first kind and grade III.
    private InternalInjuryKind KindNow => Kind?.Value ?? Kinds[0].Value;
    private int GradeNow => Grade?.Value ?? 3;

    private double DefaultRate => InternalInjuries.DefaultRate(KindNow, GradeNow);

    partial void OnKindChanged(Choice<InternalInjuryKind> value)
    {
        OnPropertyChanged(nameof(RatePlaceholder));
        _changed();
    }

    partial void OnGradeChanged(Choice<int> value)
    {
        OnPropertyChanged(nameof(RatePlaceholder));
        _changed();
    }

    partial void OnRateChanged(decimal? value) => _changed();

    [RelayCommand]
    private void Remove()
    {
        _remove(this);
        _changed();
    }

    public InjuryStart Build() => new(KindNow, GradeNow, Rate is { } r ? (double)r : null);
}

/// <summary>How a phase moves on, in the editor: after a time or when an action is done, to a phase.</summary>
public sealed partial class TriggerEditor : ObservableObject
{
    private readonly PhaseEditor _phase;

    public TriggerEditor(PhaseEditor phase, PhaseTrigger trigger)
    {
        _phase = phase;
        _isWhenAction = trigger.Kind == PhaseTriggerKind.WhenAction;
        _seconds = (decimal)trigger.Seconds;
        _action = phase.Owner.Actions.FirstOrDefault(a => a.Value == trigger.ActionKey) ?? phase.Owner.Actions[0];
        _goTo = trigger.GoTo;
        _target = phase.Owner.PhaseTargets.ElementAtOrDefault(trigger.GoTo);
    }

    public static IReadOnlyList<string> Kinds { get; } = ["After a time", "When the team does"];

    [ObservableProperty] private bool _isWhenAction;
    [ObservableProperty] private decimal? _seconds;
    [ObservableProperty] private Choice<string>? _action;
    [ObservableProperty] private Choice<int>? _target;

    private int _goTo;

    public int GoTo
    {
        get => _goTo;
        set
        {
            _goTo = value;
            TargetsChanged();
        }
    }

    public string Kind
    {
        get => IsWhenAction ? Kinds[1] : Kinds[0];
        set => IsWhenAction = value == Kinds[1];
    }

    public IReadOnlyList<Choice<string>> Actions => _phase.Owner.Actions;
    public IReadOnlyList<Choice<int>> Targets => _phase.Owner.PhaseTargets;

    partial void OnIsWhenActionChanged(bool value)
    {
        OnPropertyChanged(nameof(Kind));
        _phase.Changed();
    }

    partial void OnSecondsChanged(decimal? value) => _phase.Changed();
    partial void OnActionChanged(Choice<string>? value) => _phase.Changed();

    partial void OnTargetChanged(Choice<int>? value)
    {
        if (value is not null) _goTo = value.Value;
        _phase.Changed();
    }

    internal void TargetsChanged()
    {
        OnPropertyChanged(nameof(Targets));
        Target = Targets.ElementAtOrDefault(_goTo);
    }

    [RelayCommand]
    private void Remove()
    {
        _phase.Triggers.Remove(this);
        _phase.Changed();
    }

    public PhaseTrigger Build() => IsWhenAction
        ? new PhaseTrigger(PhaseTriggerKind.WhenAction, 0, Action?.Value, _goTo)
        : new PhaseTrigger(PhaseTriggerKind.AfterSeconds, (double)(Seconds ?? 0), null, _goTo);
}

/// <summary>Something the team should do in a phase, by a time, in the editor.</summary>
public sealed partial class ExpectedEditor : ObservableObject
{
    private readonly PhaseEditor _phase;

    public ExpectedEditor(PhaseEditor phase, string actionKey, double bySeconds)
    {
        _phase = phase;
        _action = phase.Owner.Actions.FirstOrDefault(a => a.Value == actionKey) ?? new Choice<string>(SimActions.Name(actionKey), actionKey);
        _bySeconds = (decimal)bySeconds;
    }

    public IReadOnlyList<Choice<string>> Actions => _phase.Owner.Actions;
    [ObservableProperty] private Choice<string>? _action;
    [ObservableProperty] private decimal? _bySeconds;
    partial void OnActionChanged(Choice<string>? value) => _phase.Changed();
    partial void OnBySecondsChanged(decimal? value) => _phase.Changed();

    [RelayCommand]
    private void Remove()
    {
        _phase.Expected.Remove(this);
        _phase.Changed();
    }
}
