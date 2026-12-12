using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// The Sim Med engine: everything that happens to the simulated patient besides the instructor's own vitals. Drugs
/// (boluses and pumps), interventions, bleeding (through the blood rig's valves), complications, the rhythm, ABCDE
/// findings, imaging orders, scheduled steps, a running scenario, and the event log the review is built from.
/// <see cref="Step"/> takes the vitals the instructor set (the monitor's ramp) and returns what the patient shows.
/// With nothing given and nothing wrong it returns them unchanged. Pure: time moves only through <see cref="Step"/>.
/// Teaching behaviour, not a clinical model.
/// </summary>
public sealed partial class PatientPhysiology
{
    private readonly IInfusionDevice _infusionDevice;
    private readonly IBloodValveController _valves;
    private readonly ISimImagingProvider _imaging;
    private readonly List<DrugOnBoard> _boluses = [];
    private readonly List<InfusionPump> _pumps = InfusionPump.Channels.Select(c => new InfusionPump(c)).ToList();
    private readonly List<Bleed> _bleeds = [];
    private readonly List<InternalInjury> _injuries = [];
    private readonly List<ActiveComplication> _complications = [];
    private readonly Dictionary<InterventionKind, double> _running = new();
    private readonly Dictionary<InterventionKind, double> _done = new();
    private readonly List<SimEvent> _events = [];
    private readonly List<ImagingOrder> _orders = [];
    private readonly List<ScheduledStep> _scheduled = [];
    private readonly List<(string Key, double At)> _actions = [];
    private readonly Dictionary<int, double> _valveSent = new();

    public PatientPhysiology(SimPatient? patient = null, IInfusionDevice? infusionDevice = null,
        IBloodValveController? valves = null, ISimImagingProvider? imaging = null)
    {
        Patient = (patient ?? SimPatient.Default).Clamped();
        _infusionDevice = infusionDevice ?? new SimulatedInfusionDevice();
        _valves = valves ?? new SimulatedBloodValves();
        _imaging = imaging ?? new PendingSimImaging();
        Current = PatientPresets.NormalAdult.Vitals;
    }

    public SimPatient Patient { get; private set; }

    /// <summary>Seconds since the run started.</summary>
    public double Seconds { get; private set; }

    /// <summary>What the patient showed at the last step.</summary>
    public PatientVitals Current { get; private set; }

    public CardiacRhythm Rhythm { get; private set; } = CardiacRhythm.Sinus;
    public RhythmInfo RhythmInfo => CardiacRhythms.Info(Rhythm);
    public EcgMorphology Morphology { get; private set; } = EcgMorphology.Normal;
    public AbcdeFindingValues Findings { get; } = new();

    public IReadOnlyList<DrugOnBoard> Boluses => _boluses;
    public IReadOnlyList<InfusionPump> Pumps => _pumps;
    public IReadOnlyList<Bleed> Bleeds => _bleeds;
    public IReadOnlyList<InternalInjury> Injuries => _injuries;
    public IReadOnlyList<ActiveComplication> ComplicationsUnderWay => _complications;
    public IReadOnlyList<SimEvent> Events => _events;
    public IReadOnlyList<ImagingOrder> ImagingOrders => _orders;
    public IReadOnlyList<ScheduledStep> Scheduled => _scheduled;

    /// <summary>Interventions running now (oxygen, CPR, warming…) and when each started.</summary>
    public IReadOnlyDictionary<InterventionKind, double> RunningInterventions => _running;

    public string InfusionDeviceName => _infusionDevice.Name;
    public string ValveControllerName => _valves.Name;
    public int ValveCount => _valves.ValveCount;

    /// <summary>Blood lost so far, mL, and fluid or blood given that stays in the circulation, mL.</summary>
    public double BloodLossMl { get; private set; }
    public double VolumeGivenMl { get; private set; }

    /// <summary>Net loss as a fraction of the blood volume (0 when made up by fluid and blood).</summary>
    public double BloodLossFraction =>
        Math.Max(0, BloodLossMl - VolumeGivenMl) / (BloodLoss.BloodVolumeMlPerKg * Patient.WeightKg);

    public ScenarioRun? Scenario { get; private set; }

    /// <summary>Raised when a scenario phase asks the monitor to move to new vitals.</summary>
    public event EventHandler<VitalsRequest>? VitalsRequested;

    /// <summary>Raised for every event logged.</summary>
    public event EventHandler<SimEvent>? Logged;

    /// <summary>The first time the team did <paramref name="actionKey"/>, seconds into the run; null if never.</summary>
    public double? FirstDone(string actionKey)
    {
        foreach (var (key, at) in _actions) if (key == actionKey) return at;
        return null;
    }

    // ---- patient ----

    public void SetPatient(SimPatient patient)
    {
        Patient = patient.Clamped();
        Log($"Patient: {Patient.Name}, {Patient.AgeYears} y, {Patient.WeightKg.ToString("0.#", CultureInfo.CurrentCulture)} kg");
    }

    public void SetComorbidity(Comorbidity comorbidity, bool present)
    {
        if (Patient.Has(comorbidity) == present) return;
        Patient = Patient.With(comorbidity, present);
        Log((present ? "Added " : "Removed ") + Comorbidities.Info(comorbidity).Name);
    }

    public void SetComorbidity(CustomComorbidity comorbidity, bool present)
    {
        if (Patient.Has(comorbidity) == present) return;
        Patient = Patient.With(comorbidity, present);
        Log((present ? "Added " : "Removed ") + comorbidity.Name);
    }

    // ---- drugs ----

    /// <summary>Gives a bolus of <paramref name="amount"/> in the drug's bolus unit. False for a drug that is only infused.</summary>
    public bool GiveBolus(SimDrug drug, double amount)
    {
        if (!drug.CanBolus || !double.IsFinite(amount) || amount <= 0) return false;
        var intensity = amount / drug.ReferenceBolus;
        _boluses.Add(new DrugOnBoard(drug, intensity, Seconds));
        if (drug.VolumeFraction > 0) VolumeGivenMl += amount * drug.VolumeFraction;
        if (drug.Reverses is { } reversed) Reverse(reversed);

        var unit = DoseUnits.Label(drug.BolusUnit);
        var total = DoseUnits.IsPerKg(drug.BolusUnit)
            ? $" ({DoseMath.Total(amount, drug.BolusUnit, Patient.WeightKg).ToString("0.#", CultureInfo.CurrentCulture)} {unit.Replace("/kg", "")})"
            : "";
        Log($"{drug.Name} {amount.ToString("0.###", CultureInfo.CurrentCulture)} {unit}{total} IV bolus",
            intensity > 2.5 ? SimEventKind.Warning : SimEventKind.Note, SimEventLane.Drugs, drug.Key);

        DrugSideEffects(drug);
        TreatComplications(drug.Key, drug.Name);
        Acted(drug.Key);
        return true;
    }

    /// <summary>Runs <paramref name="drug"/> on pump <paramref name="channel"/> at <paramref name="rate"/> (the drug's infusion unit; 0 stops it).</summary>
    public bool SetInfusion(char channel, SimDrug drug, double rate)
    {
        var pump = _pumps.FirstOrDefault(p => p.Channel == channel);
        if (pump is null || !drug.CanInfuse || !double.IsFinite(rate) || rate < 0) return false;
        if (pump.Drug != drug || pump.OnBoard is null) pump.OnBoard = new DrugOnBoard(drug, 0, Seconds);
        pump.Drug = drug;
        pump.Rate = rate;
        var mlPerHour = DoseMath.PumpMlPerHour(drug, rate, drug.InfusionUnit!.Value, Patient.WeightKg) ?? 0;
        _infusionDevice.Apply(new InfusionCommand(channel, rate > 0 ? mlPerHour : 0, drug.Name));
        Log(rate > 0
                ? $"Pump {channel}: {drug.Name} {rate.ToString("0.###", CultureInfo.CurrentCulture)} {DoseUnits.Label(drug.InfusionUnit.Value)} ({mlPerHour.ToString("0.#", CultureInfo.CurrentCulture)} mL/h)"
                : $"Pump {channel}: stopped",
            SimEventKind.Note, SimEventLane.Drugs, rate > 0 ? drug.Key : null);
        if (rate > 0)
        {
            TreatComplications(drug.Key, drug.Name);
            Acted(drug.Key);
        }
        return true;
    }

    public void StopInfusion(char channel)
    {
        var pump = _pumps.FirstOrDefault(p => p.Channel == channel);
        if (pump?.Drug is { } drug && pump.IsRunning) SetInfusion(channel, drug, 0);
    }

    private void Reverse(string key)
    {
        foreach (var d in _boluses.Where(d => d.Drug.Key == key))
        {
            d.Plasma *= 0.15;
            d.EffectSite *= 0.3;
        }
        foreach (var p in _pumps.Where(p => p.OnBoard?.Drug.Key == key))
        {
            p.OnBoard!.Plasma *= 0.15;
            p.OnBoard.EffectSite *= 0.3;
        }
    }

    /// <summary>Drug effects that depend on the patient: lytics and bleeding, MH, torsades, adenosine in pre-excited AF.</summary>
    private void DrugSideEffects(SimDrug drug)
    {
        if (drug.IsLytic)
        {
            Log("Lytic given: bleeding risk raised", SimEventKind.Warning, SimEventLane.Bleeding);
            StartBleed(BleedSite.IvSite, 10);
            var risky = Patient.Modifiers.Bleeding >= 1.5 || Patient.Has(Comorbidity.PreviousStroke) || Patient.AgeYears >= 75;
            if (risky)
                Schedule(90, "Intracranial haemorrhage (lytic)", p => p.StartComplication(ComplicationKind.IntracranialHaemorrhage), log: false);
        }
        if (drug.Key == "succinylcholine" && Patient.Has(Comorbidity.MalignantHyperthermiaSusceptible))
            StartComplication(ComplicationKind.MalignantHyperthermia);
        if (drug.Key == "amiodarone" && Patient.Has(Comorbidity.LongQt))
            Schedule(45, "Torsades (long QT)", p => p.SetRhythm(CardiacRhythm.Torsades), log: false);
        if (drug.Key == "adenosine" && Patient.Has(Comorbidity.PreExcitation) && Rhythm == CardiacRhythm.AtrialFibrillation)
            Schedule(8, "VF (adenosine in pre-excited AF)", p => p.SetRhythm(CardiacRhythm.VentricularFibrillation), log: false);
    }

    // ---- interventions ----

    /// <summary>
    /// Does an intervention. One that keeps running (oxygen, CPR, warming) starts, or stops if already running; one done
    /// once (intubation, a shock) is recorded.
    /// </summary>
    public void Perform(InterventionKind kind)
    {
        var info = Interventions.Info(kind);
        var lane = SimEventLanes.Of(info.Letter);
        if (info.Ongoing && _running.ContainsKey(kind))
        {
            Stop(kind);
            return;
        }
        if (info.Ongoing) _running[kind] = Seconds;
        else _done[kind] = Seconds;
        Log((info.Ongoing ? "Started: " : "Done: ") + info.Name, SimEventKind.Note, lane, info.Key);

        switch (kind)
        {
            case InterventionKind.Intubation or InterventionKind.SurgicalAirway:
                Findings.Set("airway", "Secured (ETT)");
                _running[InterventionKind.Ventilator] = Seconds;
                break;
            case InterventionKind.Transfusion:
                VolumeGivenMl += 350;
                break;
            case InterventionKind.Defibrillation:
                Shock(RhythmInfo.IsShockable);
                break;
            case InterventionKind.Cardioversion:
                Shock(Rhythm is CardiacRhythm.AtrialFibrillation or CardiacRhythm.AtrialFlutter
                    or CardiacRhythm.SupraventricularTachycardia or CardiacRhythm.VentricularTachycardia);
                break;
            case InterventionKind.PelvicBinder:
                foreach (var b in _bleeds.Where(b => b.Site == BleedSite.Pelvis)) ControlBleed(b.Id, BleedControl.PelvicBinder);
                break;
        }
        TreatComplications(info.Key, info.Name);
        Acted(info.Key);
    }

    public void Stop(InterventionKind kind)
    {
        if (!_running.Remove(kind)) return;
        var info = Interventions.Info(kind);
        Log("Stopped: " + info.Name, SimEventKind.Note, SimEventLanes.Of(info.Letter));
    }

    private void Shock(bool converts)
    {
        if (converts) SetRhythm(CardiacRhythm.Sinus);
        else Log("Shock delivered: no change in rhythm", SimEventKind.Warning, SimEventLane.C);
    }

    // ---- bleeding ----

    /// <summary>Starts a bleed. External bleeding takes the next free valve of the blood rig.</summary>
    public Bleed StartBleed(BleedSite site, double rateMlPerMin)
    {
        var valve = BleedSites.IsExternal(site) ? BloodLoss.FreeValve(_bleeds, _valves.ValveCount) : null;
        var bleed = new Bleed(_bleeds.Count + 1, site, rateMlPerMin, valve);
        _bleeds.Add(bleed);
        if (site is not BleedSite.IvSite && BleedSites.IsExternal(site)) Findings.Set("wounds", BleedSites.Name(site));
        Log($"Bleeding: {BleedSites.Name(site)} {rateMlPerMin.ToString("0", CultureInfo.CurrentCulture)} mL/min" +
            (valve is { } v ? $" on valve V{v}" : ""), SimEventKind.Danger, SimEventLane.Bleeding);
        return bleed;
    }

    public void SetBleedRate(int bleedId, double rateMlPerMin)
    {
        if (_bleeds.FirstOrDefault(b => b.Id == bleedId) is not { } b) return;
        b.RateMlPerMin = Math.Max(0, rateMlPerMin);
        Log($"Bleed rate: {BleedSites.Name(b.Site)} {b.RateMlPerMin.ToString("0", CultureInfo.CurrentCulture)} mL/min", SimEventKind.Note, SimEventLane.Bleeding);
    }

    /// <summary>Applies a bleed control (pressure, packing, tourniquet…). False when it doesn't fit the site.</summary>
    public bool ControlBleed(int bleedId, BleedControl control)
    {
        if (_bleeds.FirstOrDefault(b => b.Id == bleedId) is not { } b || !BleedSites.Fits(control, b.Site)) return false;
        b.Control = control;
        var key = BleedSites.Key(control);
        Log($"{BleedSites.Name(control)}: {BleedSites.Name(b.Site)}" + (b.Valve is { } v ? control == BleedControl.Tourniquet
                ? $", valve V{v} closed" : $", valve V{v} throttled" : ""),
            SimEventKind.Note, SimEventLane.Bleeding, control == BleedControl.None ? null : key);
        if (control != BleedControl.None) Acted(key);
        return true;
    }

    /// <summary>A bleed's flow now, mL/min: its rate after control, the patient's coagulation, lytics and tranexamic acid.</summary>
    public double EffectiveRate(Bleed b)
    {
        var haemophiliaPressure = b.Control == BleedControl.DirectPressure && Patient.Has(Comorbidity.Haemophilia) ? 2 : 1;
        return b.RateMlPerMin * BleedSites.Factor(b.Control) * Patient.Modifiers.Bleeding * _clottingFactor * haemophiliaPressure;
    }

    // ---- internal injuries (D207) ----

    /// <summary>True while the abdomen finding is the engine's own (an injury set it); the instructor setting it stops that.</summary>
    private bool _abdomenByEngine;

    /// <summary>
    /// Starts an internal injury: its own bleed (no valve: the blood stays inside) at <paramref name="rateMlPerMin"/> or the grade's
    /// default, and the abdomen finding the injury sets. Laparotomy or embolisation stops the bleed; tranexamic acid, lytics and the
    /// patient's coagulation change it as they change every bleed.
    /// </summary>
    public InternalInjury StartInjury(InternalInjuryKind kind, int grade, double? rateMlPerMin = null)
    {
        grade = InternalInjuries.ClampGrade(grade);
        var info = InternalInjuries.Info(kind);
        var rate = rateMlPerMin is { } r && double.IsFinite(r) ? Math.Max(0, r) : InternalInjuries.DefaultRate(kind, grade);
        Log("Injury: " + InternalInjuries.Name(kind, grade), SimEventKind.Danger, SimEventLane.Bleeding);
        var injury = new InternalInjury(_injuries.Count + 1, kind, grade, Seconds, StartBleed(info.Site, rate));
        _injuries.Add(injury);
        if (info.Intraperitoneal && (_abdomenByEngine || Findings["abdomen"] == AbcdeFindings.Find("abdomen")!.Normal))
        {
            Findings.Set("abdomen", info.AbdomenFinding);
            _abdomenByEngine = true;
        }
        return injury;
    }

    /// <summary>Blood in the peritoneum so far, mL: what the intraperitoneal injuries have lost (FAST and CT see it).</summary>
    public double HaemoperitoneumMl => _injuries.Where(i => i.Info.Intraperitoneal).Sum(i => i.Bleed.LostMl);

    /// <summary>A large haemoperitoneum distends the abdomen, while the abdomen finding is still the engine's.</summary>
    private void TrackAbdomen()
    {
        if (_abdomenByEngine && HaemoperitoneumMl >= InternalInjuries.DistendedMl && Findings["abdomen"] != DistendedAbdomen)
            Findings.Set("abdomen", DistendedAbdomen);
    }

    private const string DistendedAbdomen = "Distended, tender";

    /// <summary>What a FAST shows now: free fluid once the haemoperitoneum passes <see cref="InternalInjuries.FastPositiveMl"/>.</summary>
    public string FastFinding()
    {
        var ml = HaemoperitoneumMl;
        if (ml < InternalInjuries.FastPositiveMl) return "FAST negative: no free fluid seen.";
        return ml >= InternalInjuries.DistendedMl
            ? "FAST positive: large volume of free fluid (Morison's pouch, splenorenal space and pelvis)."
            : "FAST positive: free fluid in Morison's pouch.";
    }

    // ---- complications, rhythm, findings ----

    public void StartComplication(ComplicationKind kind)
    {
        if (_complications.Any(c => c.Kind == kind && c.IsActive)) return;
        var c = new ActiveComplication(kind, Seconds);
        _complications.Add(c);
        foreach (var (key, value) in c.Info.Findings) Findings.Set(key, value);
        if (kind == ComplicationKind.IntracranialHaemorrhage) BrainBleedStarted(c.Info);
        Log("Complication: " + c.Info.Name, SimEventKind.Danger, LaneOf(kind));
    }

    // ---- the brain bleed's own GCS (D193) ----

    /// <summary>
    /// The GCS the intracranial haemorrhage alone causes (Sim Rad contract v3), which sizes the bleed on CT; null without one. Set when
    /// the bleed starts (the scenario's GCS, else the complication's own finding), then by the instructor's GCS finding only while
    /// nothing else could explain it (<see cref="SomethingElseLowersGcs"/>): a sedated, overdosed or fitting patient's GCS leaves it.
    /// </summary>
    public int? BrainBleedGcs { get; private set; }

    /// <summary>The running scenario's brain bleed choices, or null (no scenario, or all "Auto").</summary>
    private ScenarioBrainBleed? BrainBleedChoice => Scenario?.Scenario.BrainBleed;

    /// <summary>Drug classes that lower the GCS (the team can't read the bleed's own GCS through them); custom drugs by their class.</summary>
    private static readonly HashSet<string> GcsLoweringClasses =
        new(StringComparer.OrdinalIgnoreCase) { "Induction", "Sedation", "Sedative", "Analgesia", "Opioid", "Paralytic" };

    private void BrainBleedStarted(ComplicationInfo info)
    {
        var choice = BrainBleedChoice;
        if (choice?.Gcs is { } gcs) Findings.Set("gcs", Math.Clamp(gcs, 3, 15).ToString(CultureInfo.InvariantCulture));
        if (choice?.Side is { } side) Findings.Set("pupils", side == SimBodySide.Left ? "Left blown" : "Right blown");
        BrainBleedGcs = choice?.Gcs is { } g ? Math.Clamp(g, 3, 15) : SimImagingNeuro.ParseGcs(info.Findings.GetValueOrDefault("gcs"));
    }

    /// <summary>
    /// True when a cause other than the brain bleed could explain a low GCS: another active complication that sets a GCS (opioid
    /// overdose, status epilepticus, hypoglycaemia…), a sedative, induction agent, opioid or paralytic still acting, or a secured airway.
    /// </summary>
    private bool SomethingElseLowersGcs() =>
        _complications.Any(c => c.IsActive && c.Kind != ComplicationKind.IntracranialHaemorrhage && c.Info.Findings.ContainsKey("gcs"))
        || _boluses.Concat(_pumps.Select(p => p.OnBoard).OfType<DrugOnBoard>())
            .Any(d => d.EffectSite > 0.05 && GcsLoweringClasses.Contains(d.Drug.DrugClass))
        || _done.ContainsKey(InterventionKind.Intubation) || _done.ContainsKey(InterventionKind.SurgicalAirway);

    private bool BrainBleedActive => _complications.Any(c => c.IsActive && c.Kind == ComplicationKind.IntracranialHaemorrhage);

    public void ResolveComplication(ComplicationKind kind)
    {
        if (_complications.FirstOrDefault(c => c.Kind == kind && c.IsActive) is not { } c) return;
        c.ResolvedAt = Seconds;
        Log("Resolved: " + c.Info.Name, SimEventKind.Note, LaneOf(kind));
    }

    private void TreatComplications(string actionKey, string what)
    {
        foreach (var c in _complications.Where(c => c.IsActive && c.Info.TreatedBy.Contains(actionKey)).ToList())
        {
            c.ResolvedAt = Seconds;
            Log($"{c.Info.Name}: treated with {what}", SimEventKind.Note, LaneOf(c.Kind));
        }
    }

    private static SimEventLane LaneOf(ComplicationKind k) => k switch
    {
        ComplicationKind.Laryngospasm or ComplicationKind.Anaphylaxis => SimEventLane.A,
        ComplicationKind.TensionPneumothorax or ComplicationKind.Haemothorax or ComplicationKind.OpioidOverdose => SimEventLane.B,
        ComplicationKind.IntracranialHaemorrhage or ComplicationKind.IschaemicStroke or ComplicationKind.Hypoglycaemia
            or ComplicationKind.StatusEpilepticus => SimEventLane.D,
        ComplicationKind.Hypothermia or ComplicationKind.HeatStroke or ComplicationKind.MalignantHyperthermia => SimEventLane.E,
        _ => SimEventLane.C,
    };

    public void SetRhythm(CardiacRhythm rhythm)
    {
        if (rhythm == Rhythm) return;
        Rhythm = rhythm;
        var info = CardiacRhythms.Info(rhythm);
        Log("Rhythm: " + info.Name, info.HasPulse ? SimEventKind.Note : SimEventKind.Danger, SimEventLane.C);
    }

    /// <summary>The instructor sets what the team will find.</summary>
    public void SetFinding(string key, string value)
    {
        Findings.Set(key, value);
        if (key == "abdomen") _abdomenByEngine = false;
        // The instructor describing the bleed: only while nothing else could have lowered the GCS (D193), and only downwards: a bleed
        // does not shrink in minutes, so a better GCS later leaves its size where it was (D194).
        if (key == "gcs" && BrainBleedActive && !SomethingElseLowersGcs() && SimImagingNeuro.ParseGcs(value) is { } gcs)
            BrainBleedGcs = BrainBleedGcs is { } was ? Math.Min(was, gcs) : gcs;
        var f = AbcdeFindings.Find(key)!;
        Log($"Finding set: {f.Label} {value}", SimEventKind.Note, SimEventLanes.Of(f.Letter));
    }

    /// <summary>Records that the team examined a finding, with what they found then.</summary>
    public void RecordAssessed(string key)
    {
        var f = AbcdeFindings.Find(key) ?? throw new ArgumentException($"Unknown ABCDE finding '{key}'.", nameof(key));
        var actionKey = SimActions.AssessedPrefix + key;
        Log($"Assessed {f.Label.ToLowerInvariant()}: {Findings[key]}", SimEventKind.Assessed, SimEventLanes.Of(f.Letter), actionKey);
        Acted(actionKey);
    }

    /// <summary>Records a decision the team made.</summary>
    public void RecordDecision(string decision)
    {
        if (string.IsNullOrWhiteSpace(decision)) return;
        Log("Decision: " + decision.Trim(), SimEventKind.TeamDecision, SimEventLane.Decisions);
    }

    /// <summary>An instructor's note in the log.</summary>
    public void Note(string text) => Log(text);

    public ImagingOrder OrderImaging(ImagingStudy study)
    {
        var order = new ImagingOrder(_orders.Count + 1, study, Seconds);
        _orders.Add(order);
        Log("Imaging ordered: " + study.Name, SimEventKind.Note, SimEventLane.E, study.Key);
        Acted(study.Key);
        return order;
    }

    // ---- scheduling and scenarios ----

    /// <summary>Runs <paramref name="run"/> <paramref name="inSeconds"/> from now.</summary>
    public ScheduledStep Schedule(double inSeconds, string label, Action<PatientPhysiology> run, bool log = true)
    {
        var step = new ScheduledStep(Seconds + Math.Max(0, inSeconds), label, run);
        _scheduled.Add(step);
        if (log) Log($"Scheduled {(inSeconds <= 0 ? "now" : "in " + VitalsTransition.Label(inSeconds)[5..])}: {label}");
        return step;
    }

    public void CancelScheduled(ScheduledStep step)
    {
        if (_scheduled.Remove(step)) Log("Cancelled: " + step.Label);
    }

    /// <summary>Starts a scenario: its patient, then its first phase.</summary>
    public void StartScenario(Scenario scenario, SimDifficulty? difficulty = null)
    {
        if (scenario.Problems().Count > 0) throw new ArgumentException("The scenario has problems: " + scenario.Problems()[0], nameof(scenario));
        Patient = scenario.Patient.Clamped();
        Scenario = new ScenarioRun(scenario, Seconds);
        _difficulty = difficulty ?? scenario.Difficulty ?? SimDifficulty.Standard;
        Scenario.Deterioration = SimDifficulties.Deterioration(_difficulty);
        Log("Scenario: " + scenario.Name + (_difficulty == SimDifficulty.Standard ? "" : $" ({_difficulty})"), SimEventKind.Note, SimEventLane.Phase);
        VitalsRequested?.Invoke(this, new VitalsRequest(Patch(scenario.Baseline), 0));
        EnterPhase(0, instant: true);
    }

    private static VitalsPatch Patch(PatientVitals v) =>
        new(v.HeartRate, v.RespiratoryRate, v.SpO2, v.EtCo2, v.Temperature, v.ArtSystolic, v.ArtDiastolic, v.Cvp);

    /// <summary>Moves the running scenario to phase <paramref name="index"/> (the instructor can also jump).</summary>
    public void EnterPhase(int index, bool instant = false)
    {
        if (Scenario is not { } run || index < 0 || index >= run.Scenario.Phases.Count) return;
        run.Enter(index, Seconds);
        var phase = run.Phase;
        Log($"Phase {index + 1}: {phase.Name}", SimEventKind.Note, SimEventLane.Phase);
        var entry = phase.OnEntry;
        if (entry.Vitals is { } patch) VitalsRequested?.Invoke(this, new VitalsRequest(patch, instant ? 0 : 30));
        if (entry.Rhythm is { } r) SetRhythm(r);
        foreach (var c in entry.Complications ?? []) StartComplication(c);
        foreach (var b in entry.Bleeds ?? []) StartBleed(b.Site, b.RateMlPerMin);
        foreach (var i in entry.Injuries ?? []) StartInjury(i.Kind, i.Grade, i.RateMlPerMin);
    }

    public IReadOnlyList<ExpectationResult> Expectations() =>
        Scenario?.Expectations(Seconds, FirstDone) ?? [];

    private void Acted(string actionKey)
    {
        _actions.Add((actionKey, Seconds));
        if (Scenario is not { } run) return;
        var t = run.Phase.Triggers.FirstOrDefault(t => t.Kind == PhaseTriggerKind.WhenAction && t.ActionKey == actionKey);
        if (t is not null) EnterPhase(t.GoTo);
    }

    // ---- log ----

    private void Log(string text, SimEventKind kind = SimEventKind.Note, SimEventLane lane = SimEventLane.Other, string? actionKey = null)
    {
        var e = new SimEvent(Seconds, text, kind, lane, VitalsSnapshot.Of(Current), actionKey);
        _events.Add(e);
        Logged?.Invoke(this, e);
    }
}
