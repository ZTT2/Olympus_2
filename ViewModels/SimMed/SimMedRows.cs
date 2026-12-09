using System.Windows.Input;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;

namespace Olympus_2.ViewModels.SimMed;

/// <summary>The workspaces of the Sim Med console (the tabs under the page header).</summary>
public enum SimMedWorkspace { Prepare, Run, Treat, Imaging, Assess, Plan }

/// <summary>The views of the Plan workspace.</summary>
public enum SimMedPlanView { Timeline, Score, Review, Runs }

/// <summary>An account a trainee can be linked to; <see cref="None"/> means a typed name.</summary>
public sealed record AccountChoice(int? Id, string Name)
{
    public static readonly AccountChoice None = new(null, "Typed name");
    public override string ToString() => Name;
}

/// <summary>
/// One person on the run being recorded (Plan › Runs): an account, or a typed name when <see cref="Account"/> is
/// <see cref="AccountChoice.None"/>; with a role. Removed through the delegate (no reference to the page, D52).
/// </summary>
public sealed partial class TraineeRow(IReadOnlyList<AccountChoice> accounts, Action<TraineeRow> remove) : ObservableObject
{
    public IReadOnlyList<AccountChoice> Accounts { get; } = accounts;
    public IReadOnlyList<string> Roles => ViewModels.SimMedViewModel.TraineeRoles;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsTypedName))] private AccountChoice _account = AccountChoice.None;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string? _role;

    public bool IsTypedName => Account.Id is null;

    [RelayCommand]
    private void Remove() => remove(this);

    /// <summary>The trainee to store, or null for an empty row.</summary>
    public SimRunTrainee? ToTrainee() =>
        Account.Id is { } id ? new SimRunTrainee(id, null, Role) { DisplayName = Account.Name }
        : string.IsNullOrWhiteSpace(Name) ? null : new SimRunTrainee(null, Name.Trim(), Role);
}

/// <summary>A saved run in Plan › Runs.</summary>
public sealed record SavedRunRow(SimRunRecord Run, bool CanDelete)
{
    public int Id => Run.Id;
    public string Title => Run.Title;
    public string When => Run.StartedAt.ToLocalTime().ToString("d MMM yyyy, HH:mm", CultureInfo.CurrentCulture);
    public string Duration => SimMedText.Clock(Run.DurationSeconds);
    public string Team => string.Join(", ", new[] { Run.TeamLabel }.Concat(Run.Trainees.Select(t =>
        string.IsNullOrWhiteSpace(t.Role) ? t.DisplayName : $"{t.Role}: {t.DisplayName}")).Where(s => !string.IsNullOrWhiteSpace(s)));
    public string By => string.IsNullOrEmpty(Run.OwnerName) ? "" : "Saved by " + Run.OwnerName;
}

/// <summary>The items of the Resus bay sheet.</summary>
public enum ResusBayItem { Bed, Monitor, IvPole, BloodValves, CrashCart, AirwayTrolley, Warmer, CtDoor }

/// <summary>
/// One pump channel on the console (Treat, Resus bay › IV pole). Created once per channel and refreshed in place, so an
/// edit in progress isn't lost. No reference to the page (D52): it starts and stops through the delegates.
/// </summary>
public sealed partial class PumpRow(char channel, Action<char, SimDrug, double> set, Action<char> stop) : ObservableObject
{
    public char Channel { get; } = channel;
    public string ChannelText => Channel.ToString();
    [ObservableProperty] private IReadOnlyList<SimDrug> _drugs = SimDrugs.Everything.Where(d => d.CanInfuse).ToList();

    /// <summary>Re-reads the library after a saved drug changed.</summary>
    public void RefreshDrugs() => Drugs = SimDrugs.Everything.Where(d => d.CanInfuse).ToList();

    [ObservableProperty] private SimDrug? _drug;
    [ObservableProperty] private decimal? _rate;
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private string _status = "Idle";

    public string UnitText => Drug?.InfusionUnit is { } u ? DoseUnits.Label(u) : "";

    partial void OnDrugChanged(SimDrug? value)
    {
        OnPropertyChanged(nameof(UnitText));
        if (!IsRunning && value is not null) Rate = (decimal)value.ReferenceInfusionRate;
    }

    [RelayCommand]
    private void Start()
    {
        if (Drug is { } d && Rate is > 0) set(Channel, d, (double)Rate.Value);
    }

    [RelayCommand]
    private void Stop() => stop(Channel);

    /// <summary>Steps the rate by a tenth of the drug's usual rate (and applies it when running).</summary>
    [RelayCommand]
    private void Faster() => Nudge(+1);

    [RelayCommand]
    private void Slower() => Nudge(-1);

    private void Nudge(int sign)
    {
        if (Drug is not { } d) return;
        var step = (decimal)d.ReferenceInfusionRate / 10;
        Rate = Math.Max(0, (Rate ?? 0) + sign * step);
        if (IsRunning) Start();
    }

    internal void Refresh(InfusionPump pump, double weightKg)
    {
        IsRunning = pump.IsRunning;
        if (pump.IsRunning)
        {
            if (Drug != pump.Drug) Drug = pump.Drug;
            var ml = DoseMath.PumpMlPerHour(pump.Drug!, pump.Rate, pump.Drug!.InfusionUnit!.Value, weightKg);
            Status = ml is { } x ? $"{x.ToString("0.#", CultureInfo.CurrentCulture)} mL/h" : "Running";
        }
        else Status = "Idle";
    }
}

/// <summary>One bleed on the console: its rate (a slider), flow now, valve opening and the controls that fit its site.</summary>
public sealed partial class BleedRow : ObservableObject
{
    private readonly Action<int, double> _setRate;
    private bool _refreshing;

    public BleedRow(Bleed bleed, Action<int, double> setRate, Action<int, BleedControl> control)
    {
        Id = bleed.Id;
        Name = BleedSites.Name(bleed.Site);
        ValveText = bleed.Valve is { } v ? $"Valve V{v}" : "No valve (internal)";
        _setRate = setRate;
        Controls = Enum.GetValues<BleedControl>().Where(c => c != BleedControl.None && BleedSites.Fits(c, bleed.Site))
            .Select(c => new BleedControlChoice(BleedSites.Name(c), new RelayCommand(() => control(Id, c)))).ToList();
        _rate = bleed.RateMlPerMin;
    }

    public int Id { get; }
    public string Name { get; }
    public string ValveText { get; }
    public IReadOnlyList<BleedControlChoice> Controls { get; }

    [ObservableProperty] private double _rate;
    [ObservableProperty] private string _flowText = "";
    [ObservableProperty] private string _controlText = "";
    [ObservableProperty] private bool _isUncontrolled;
    [ObservableProperty] private double _valveOpening;

    partial void OnRateChanged(double value)
    {
        if (!_refreshing) _setRate(Id, value);
    }

    internal void Refresh(Bleed b, double flow, double valveFullFlow)
    {
        _refreshing = true;
        try
        {
            Rate = b.RateMlPerMin;
            FlowText = $"{flow.ToString("0", CultureInfo.CurrentCulture)} mL/min now";
            ControlText = BleedSites.Name(b.Control);
            IsUncontrolled = b.Control == BleedControl.None;
            ValveOpening = b.Valve is null ? 0 : Math.Clamp(flow / valveFullFlow, 0, 1) * 100;
        }
        finally
        {
            _refreshing = false;
        }
    }
}

/// <summary>One button of a bleed's controls.</summary>
public sealed record BleedControlChoice(string Name, IRelayCommand Command);

/// <summary>An intervention button: pressed (running) while an ongoing intervention runs.</summary>
public sealed partial class InterventionRow(InterventionInfo info, IRelayCommand command) : ObservableObject
{
    public InterventionInfo Info { get; } = info;
    public string Name => Info.Name;
    public IRelayCommand Command { get; } = command;
    [ObservableProperty] private bool _isRunning;
}

/// <summary>The interventions of one ABCDE letter.</summary>
public sealed record InterventionGroup(string Letter, IReadOnlyList<InterventionRow> Items);

/// <summary>
/// One ABCDE finding on the console: the instructor picks its value; Assessed logs that the team examined it.
/// Refreshed in place from the engine (a complication can change it).
/// </summary>
public sealed partial class FindingRow : ObservableObject
{
    private readonly Action<string, string> _set;
    private bool _refreshing;

    public FindingRow(AbcdeFindingInfo info, Action<string, string> set, Action<string> assessed)
    {
        Info = info;
        _set = set;
        AssessedCommand = new RelayCommand(() => assessed(info.Key));
        _value = info.Normal;
    }

    public AbcdeFindingInfo Info { get; }
    public string Label => Info.Label;
    public IReadOnlyList<string> Options => Info.Options;
    public IRelayCommand AssessedCommand { get; }

    [ObservableProperty] private string _value;
    [ObservableProperty] private bool _isAutomatic;

    partial void OnValueChanged(string value)
    {
        if (!_refreshing && !string.IsNullOrEmpty(value)) _set(Info.Key, value);
    }

    internal void Refresh(AbcdeFindingValues values)
    {
        _refreshing = true;
        try
        {
            Value = values[Info.Key];
            IsAutomatic = values.IsAutomatic(Info.Key);
        }
        finally
        {
            _refreshing = false;
        }
    }
}

/// <summary>The findings of one ABCDE letter.</summary>
public sealed record FindingGroup(string Letter, string Name, IReadOnlyList<FindingRow> Items);

/// <summary>A complication on the console: start it, or resolve it while it is under way.</summary>
public sealed partial class ComplicationRow(ComplicationInfo info, Action<ComplicationKind, bool> toggle) : ObservableObject
{
    public ComplicationInfo Info { get; } = info;
    public string Name => Info.Name;
    public string TreatedByText => Info.TreatedBy.Count == 0 ? "No specific treatment"
        : "Treated by " + string.Join(" or ", Info.TreatedBy.Select(SimActions.Name));
    [ObservableProperty] private bool _isActive;
    public string ButtonText => IsActive ? "Resolve" : "Start";
    partial void OnIsActiveChanged(bool value) => OnPropertyChanged(nameof(ButtonText));

    [RelayCommand]
    private void Toggle() => toggle(Info.Kind, !IsActive);
}

/// <summary>A comorbidity chip: on when the sim patient has it.</summary>
public sealed partial class ComorbidityChip : ObservableObject
{
    private readonly Action<bool> _set;
    private readonly Func<SimPatient, bool> _has;
    private bool _refreshing;

    public ComorbidityChip(ComorbidityInfo info, Action<Comorbidity, bool> set)
        : this(info.ShortName, $"{info.Name}: {info.Effect}", info.Group, on => set(info.Kind, on), p => p.Has(info.Kind)) => Info = info;

    /// <summary>A saved comorbidity (D152), in the "Saved" group.</summary>
    public ComorbidityChip(CustomComorbidity custom, Action<CustomComorbidity, bool> set)
        : this(custom.ShortName, string.IsNullOrWhiteSpace(custom.Effect) ? custom.Name : $"{custom.Name}: {custom.Effect}", SavedGroup,
            on => set(custom, on), p => p.Has(custom))
    {
    }

    private ComorbidityChip(string shortName, string tip, string group, Action<bool> set, Func<SimPatient, bool> has)
    {
        ShortName = shortName;
        Tip = tip;
        Group = group;
        _set = set;
        _has = has;
    }

    public const string SavedGroup = "Saved";

    /// <summary>The built-in comorbidity; null for a saved one.</summary>
    public ComorbidityInfo? Info { get; }
    public string ShortName { get; }
    public string Tip { get; }
    public string Group { get; }
    [ObservableProperty] private bool _isOn;

    partial void OnIsOnChanged(bool value)
    {
        if (!_refreshing) _set(value);
    }

    internal void Refresh(SimPatient p)
    {
        _refreshing = true;
        try { IsOn = _has(p); }
        finally { _refreshing = false; }
    }
}

/// <summary>The comorbidities of one body system.</summary>
public sealed record ComorbidityGroup(string Name, IReadOnlyList<ComorbidityChip> Items);

/// <summary>One line of the event log, the review or the rail: time, text and kind.</summary>
public sealed record EventRow(string Time, string Text, SimEventKind Kind, string Vitals, SimEventLane Lane = SimEventLane.Other)
{
    public bool IsDanger => Kind == SimEventKind.Danger;
    public bool IsWarning => Kind == SimEventKind.Warning;
    public bool IsTeam => Kind is SimEventKind.Assessed or SimEventKind.TeamDecision;

    /// <summary>The event's lane as a word for its pill in the event log (SMD-05): Drug, Decision, Phase, Assessed, Bleeding, A to E, Note.</summary>
    public string LaneText => Kind == SimEventKind.Assessed ? "Assessed" : Lane switch
    {
        SimEventLane.Phase => "Phase",
        SimEventLane.Drugs => "Drug",
        SimEventLane.Decisions => "Decision",
        SimEventLane.Bleeding => "Bleeding",
        SimEventLane.Other => "Note",
        _ => Lane.ToString(),
    };

    /// <summary>The pill's tone: danger Bad, a warning Warn, the team's own Info, the rest Neutral.</summary>
    public string LaneTone => Kind switch
    {
        SimEventKind.Danger => "Bad",
        SimEventKind.Warning => "Warn",
        SimEventKind.Assessed or SimEventKind.TeamDecision => "Info",
        _ => "Neutral",
    };

    public static EventRow Of(SimEvent e) => new(SimMedText.Clock(e.Seconds), e.Text, e.Kind, e.Vitals.ToString(), e.Lane);
}

/// <summary>One expected action in the phase bar and the review.</summary>
public sealed record ExpectationRow(string Action, string Phase, string By, string Done, ExpectationState State)
{
    public string StateText => State switch
    {
        ExpectationState.Met => "Done",
        ExpectationState.Late => "Late",
        ExpectationState.Missed => "Missed",
        _ => "Due",
    };
    public bool IsMet => State == ExpectationState.Met;
    public bool IsLateOrMissed => State is ExpectationState.Late or ExpectationState.Missed;

    public static ExpectationRow Of(ExpectationResult r) => new(r.ActionName, r.PhaseName, "by " + SimMedText.Clock(r.BySeconds),
        r.DoneAt is { } d ? SimMedText.Clock(d) : "—", r.State);
}

/// <summary>One phase of a scenario in Prepare: name, what it does, how it moves on, what is expected.</summary>
public sealed record PhaseRow(int Number, string Name, string Entry, string Triggers, string Expected);

/// <summary>
/// An imaging order on the console: the study, where it is, Sim Rad's findings once its images are ready, and
/// <see cref="OpenImages"/> (null until there are images to open).
/// </summary>
public sealed record ImagingOrderRow(string Study, string Status, string? Findings = null, ICommand? OpenImages = null)
{
    /// <summary>True when the order has images the console can open.</summary>
    public bool CanOpen => OpenImages is not null;

    /// <summary>True when Sim Rad sent findings.</summary>
    public bool HasFindings => !string.IsNullOrWhiteSpace(Findings);
}

/// <summary>Text helpers of the Sim Med console.</summary>
public static class SimMedText
{
    /// <summary>"03:07": minutes and seconds into the run.</summary>
    public static string Clock(double seconds)
    {
        var s = (int)Math.Max(0, Math.Round(seconds));
        return $"{s / 60:00}:{s % 60:00}";
    }

    public static PhaseRow Phase(Scenario scenario, int index)
    {
        var p = scenario.Phases[index];
        var e = p.OnEntry;
        var entry = new List<string>();
        if (e.Vitals is { } v)
            entry.Add(string.Join(", ", new[]
            {
                v.HeartRate is { } hr ? $"HR {hr}" : null,
                v.Systolic is { } s ? $"BP {s}/{v.Diastolic?.ToString(CultureInfo.CurrentCulture) ?? "–"}" : null,
                v.SpO2 is { } o ? $"SpO2 {o}" : null,
                v.RespiratoryRate is { } rr ? $"RR {rr}" : null,
            }.Where(x => x is not null)));
        if (e.Rhythm is { } r) entry.Add(CardiacRhythms.Info(r).Name);
        entry.AddRange((e.Complications ?? []).Select(c => Complications.Info(c).Name));
        entry.AddRange((e.Bleeds ?? []).Select(b => $"{BleedSites.Name(b.Site)} {b.RateMlPerMin:0} mL/min"));
        entry.AddRange((e.Injuries ?? []).Select(i => InternalInjuries.Name(i.Kind, i.Grade)
            + $" ({(i.RateMlPerMin ?? InternalInjuries.DefaultRate(i.Kind, i.Grade)).ToString("0.#", CultureInfo.CurrentCulture)} mL/min)"));
        var triggers = p.Triggers.Select(t => (t.Kind == PhaseTriggerKind.AfterSeconds
            ? $"after {Clock(t.Seconds)}" : $"when {SimActions.Name(t.ActionKey!).ToLowerInvariant()} is done") + " → " + scenario.Phases[t.GoTo].Name);
        var expected = p.Expected.Select(x => $"{SimActions.Name(x.ActionKey)} by {Clock(x.BySeconds)}");
        return new PhaseRow(index + 1, p.Name, entry.Count == 0 ? "No changes" : string.Join(" · ", entry),
            string.Join("; ", triggers) is { Length: > 0 } t1 ? t1 : "Ends the scenario",
            string.Join("; ", expected) is { Length: > 0 } x1 ? x1 : "Nothing expected");
    }
}
