using System;
using System.Linq;

namespace Olympus_2.Models.SimMed;

public sealed partial class PatientPhysiology
{
    /// <summary>Seconds the ECG changes take to follow the patient's state (time constant).</summary>
    public const double EcgTimeConstant = 20;

    private double _clottingFactor = 1;
    private double _desaturation;
    private double _temperatureDrift;
    private bool _stLogged, _brugadaLogged;

    /// <summary>
    /// Runs the patient on by <paramref name="dt"/> seconds from the instructor's vitals <paramref name="manual"/> and
    /// returns what the patient shows. Scheduled steps and scenario triggers fire first.
    /// </summary>
    public PatientVitals Step(PatientVitals manual, double dt)
    {
        if (!double.IsFinite(dt) || dt <= 0) return Current;
        Seconds += dt;
        RunScheduled();
        ScenarioTick();

        var m = Patient.Modifiers;
        var fx = new Effects { DrugStrength = SimDifficulties.DrugStrength(Difficulty) };
        var worse = SimDifficulties.Deterioration(Difficulty);
        var brugadaDrive = 0.0;
        var clotting = 1.0;

        foreach (var d in _boluses)
        {
            Pharmacology.Step(d, dt, m.HalfLife);
            Add(fx, d, m, ref brugadaDrive, ref clotting);
        }
        _boluses.RemoveAll(d => d.Plasma < Pharmacology.Negligible && d.EffectSite < Pharmacology.Negligible);
        foreach (var p in _pumps.Where(p => p.OnBoard is not null))
        {
            Pharmacology.Step(p.OnBoard!, dt, m.HalfLife, p.Intensity);
            Add(fx, p.OnBoard!, m, ref brugadaDrive, ref clotting);
        }
        _clottingFactor = clotting;

        double hr = manual.HeartRate + fx.HeartRate, sbp = manual.ArtSystolic + fx.Systolic,
            dbp = manual.ArtDiastolic + fx.Diastolic, rr = manual.RespiratoryRate + fx.Respiratory,
            spo2 = manual.SpO2 + fx.SpO2, etco2 = manual.EtCo2 + fx.EtCo2;

        // Bleeding: the net loss drives the haemorrhage response.
        foreach (var b in _bleeds)
        {
            var lost = EffectiveRate(b) * worse * dt / 60;
            b.LostMl += lost;
            BloodLossMl += lost;
        }
        TrackAbdomen();
        var f = BloodLossFraction * m.Shock;
        if (f > 0.08) { hr += Math.Min(70, (f - 0.08) * 260); rr += Math.Min(14, f * 35); }
        if (f > 0.2) { sbp -= Math.Min(90, (f - 0.2) * 320); dbp -= Math.Min(55, (f - 0.2) * 200); }

        // Complications develop over their onset and fade after treatment.
        double temperatureShift = 0, stShift = 0;
        foreach (var c in _complications)
        {
            var k = c.Strength(Seconds) * worse;
            if (k <= 0) continue;
            var e = c.Info.Effect;
            hr += e.HeartRate * k;
            sbp += e.Systolic * k;
            dbp += e.Diastolic * k;
            rr += e.RespiratoryRate * k * (e.RespiratoryRate < 0 ? m.RespiratoryDepression : 1);
            spo2 += e.SpO2 * k * (e.SpO2 < 0 ? m.RespiratoryDepression : 1);
            etco2 += e.EtCo2 * k;
            temperatureShift += c.Info.TemperatureChange * (c.IsActive ? Math.Min(1, (Seconds - c.StartedAt) / c.Info.OnsetSeconds) : k);
            stShift += c.Info.StShiftMv * k;
        }

        // Warming and cooling move the temperature slowly (°C per minute).
        var warming = (Running(InterventionKind.WarmBlankets) ? 0.05 : 0) + (Running(InterventionKind.ForcedAirWarmer) ? 0.1 : 0)
                      - (Running(InterventionKind.IcePacks) ? 0.08 : 0) - (Running(InterventionKind.EvaporativeCooling) ? 0.15 : 0);
        _temperatureDrift = Math.Clamp(_temperatureDrift + warming * dt / 60, -8, 6);
        var temp = manual.Temperature + temperatureShift + _temperatureDrift;

        // Breathing: apnoea desaturates; bagging or a ventilator breathes for the patient.
        var ventilated = Running(InterventionKind.BagValveMask) || Running(InterventionKind.Ventilator);
        if (rr < 6 && !ventilated) _desaturation += dt * (6 - Math.Max(0, rr)) * 0.08 * m.ApnoeaDesaturation;
        else _desaturation = Math.Max(0, _desaturation - dt * (ventilated ? 1.5 : 0.6));
        spo2 -= _desaturation;
        etco2 += _desaturation * 0.5;
        if (ventilated) { rr = Math.Max(rr, 14); spo2 = Math.Max(spo2, 93); }
        if (Running(InterventionKind.Oxygen) && rr > 4) spo2 += Math.Min(6, 100 - spo2);

        // The rhythm sets or scales the rate; without a pulse there is no pressure.
        var rhythm = RhythmInfo;
        if (rhythm.FixedRate is { } fixedRate) hr = fixedRate;
        else hr *= rhythm.RateFactor;
        if (Rhythm == CardiacRhythm.VentricularTachycardia) { sbp *= 0.65; dbp *= 0.7; }
        if (Rhythm == CardiacRhythm.ThirdDegreeBlock) sbp *= 0.8;
        if (!rhythm.HasPulse)
        {
            sbp = 0;
            dbp = 0;
            spo2 = Math.Min(spo2, Current.SpO2 - dt * 0.6);
            etco2 = Math.Min(etco2, 12);
            if (Running(InterventionKind.Cpr)) { sbp = 55; dbp = 18; etco2 = 16; }
        }
        else
        {
            if (Running(InterventionKind.Pacing) && (Rhythm == CardiacRhythm.ThirdDegreeBlock || hr < 50)) { hr = 70; sbp += 15; }
            if (Patient.Has(Comorbidity.Pacemaker) && hr > 0) hr = Math.Max(hr, 60);
        }

        dbp = Math.Min(dbp, Math.Max(0, sbp - 8));
        int R(double x) => (int)Math.Round(x, MidpointRounding.AwayFromZero);
        int sbpI = R(Math.Max(0, sbp)), dbpI = R(Math.Max(0, dbp));
        var v = new PatientVitals(R(hr), R(rr), R(spo2), R(etco2), Math.Round(temp, 1), sbpI, dbpI, manual.Cvp,
            manual.NibpSystolic + (sbpI - manual.ArtSystolic), manual.NibpDiastolic + (dbpI - manual.ArtDiastolic)).Clamped();
        if (v.NibpDiastolic >= v.NibpSystolic && v.NibpSystolic > 0) v = v with { NibpDiastolic = Math.Max(0, v.NibpSystolic - 8) };

        UpdateMorphology(v, dt, brugadaDrive, stShift);
        Findings.Track(v, rhythm);
        DriveValves();
        AdvanceImaging();
        Current = v;
        return v;
    }

    private bool Running(InterventionKind kind) => _running.ContainsKey(kind);

    private sealed class Effects
    {
        public double HeartRate, Systolic, Diastolic, Respiratory, SpO2, EtCo2;

        /// <summary>The difficulty's drug strength (SMD.12): every drug's effect is multiplied by it.</summary>
        public double DrugStrength = 1;
    }

    private static void Add(Effects fx, DrugOnBoard d, ResponseModifiers m, ref double brugadaDrive, ref double clotting)
    {
        var intensity = d.EffectSite;
        if (intensity <= 0) return;
        var r = Pharmacology.Response(intensity) * fx.DrugStrength;
        var e = d.Drug.Effect;
        fx.HeartRate += e.HeartRate * r * (e.HeartRate > 0 ? m.HeartRateRise : 1);
        fx.Systolic += e.Systolic * r * (e.Systolic < 0 ? m.PressureFall : 1);
        fx.Diastolic += e.Diastolic * r * (e.Diastolic < 0 ? m.PressureFall : 1);
        fx.Respiratory += e.RespiratoryRate * r * (e.RespiratoryRate < 0 ? m.RespiratoryDepression : 1);
        fx.SpO2 += e.SpO2 * r * (e.SpO2 < 0 ? m.RespiratoryDepression : 1);
        fx.EtCo2 += e.EtCo2 * r;
        if (d.Drug.BrugadaThreshold is { } threshold) brugadaDrive += Math.Max(0, (intensity - threshold) / 1.2);
        if (intensity > 0.05)
        {
            if (d.Drug.IsLytic) clotting = Math.Max(clotting, 2.2);
            if (d.Drug.BleedingFactor != 1) clotting *= d.Drug.BleedingFactor;
        }
    }

    /// <summary>
    /// Demand ischaemia (ST depression, then T-wave inversion) with coronary disease when heart rate, pressure or hypoxia
    /// climb; a Brugada pattern in V1 with latent Brugada under high-dose ketamine or fever; ST shift from complications.
    /// </summary>
    private void UpdateMorphology(PatientVitals v, double dt, double brugadaDrive, double stShift)
    {
        var demand = Math.Max(0, (v.HeartRate - 105) / 40.0) + Math.Max(0, (v.ArtSystolic - 170) / 50.0)
                     + Math.Max(0, (90 - v.SpO2) / 15.0);
        var coronary = Patient.Has(Comorbidity.CoronaryArteryDisease) || Patient.Has(Comorbidity.PreviousMyocardialInfarction);
        var st = (coronary ? -Math.Min(0.25, demand * 0.14) : -Math.Min(0.08, Math.Max(0, demand - 1) * 0.05)) + stShift;
        var tInversion = coronary && demand > 0.9 ? Math.Min(1, demand - 0.9) : 0;
        var brugada = Patient.Has(Comorbidity.LatentBrugada)
            ? Math.Min(1, brugadaDrive + Math.Max(0, v.Temperature - 38.3))
            : 0;

        var a = Math.Min(1, dt / EcgTimeConstant);
        var now = Morphology;
        Morphology = new EcgMorphology(now.StShiftMv + (st - now.StShiftMv) * a,
            now.TWaveInversion + (tInversion - now.TWaveInversion) * a, now.Brugada + (brugada - now.Brugada) * a);

        if (!_stLogged && Morphology.StShiftMv <= -0.08)
        {
            _stLogged = true;
            Log("ECG: ST depression developing", SimEventKind.Warning, SimEventLane.C);
        }
        if (!_brugadaLogged && Morphology.Brugada > 0.5)
        {
            _brugadaLogged = true;
            Log("ECG: coved ST elevation in V1 (Brugada type 1 pattern)", SimEventKind.Danger, SimEventLane.C);
        }
    }

    /// <summary>Opens each valve of the blood rig in proportion to its bleed's flow; sends only real changes.</summary>
    private void DriveValves()
    {
        foreach (var b in _bleeds)
        {
            if (b.Valve is not { } valve) continue;
            var fraction = Math.Clamp(EffectiveRate(b) / _valves.FullFlowMlPerMin, 0, 1);
            if (_valveSent.TryGetValue(valve, out var last) && Math.Abs(last - fraction) < 0.01 && !(fraction == 0 && last != 0)) continue;
            _valveSent[valve] = fraction;
            _valves.Apply(new ValveCommand(valve, fraction));
        }
    }

    private void AdvanceImaging()
    {
        foreach (var o in _orders)
        {
            if (o.Status == ImagingOrderStatus.Ordered && Seconds - o.OrderedAt >= ImagingOrder.ToTableSeconds)
            {
                o.Status = ImagingOrderStatus.OnTable;
                Log("On the table: " + o.Study.Name, SimEventKind.Note, SimEventLane.E);
                // A study run at the scanner console starts now; the patient stays on the table until its images come back (D269).
                if (_imaging is ISimImagingConsole console && console.AtConsole(o.Study))
                {
                    o.Making = _imaging.MakeImagesAsync(ImagingRequest(o)).WaitAsync(console.ConsoleTimeout);
                    Log("At the scanner console: " + o.Study.Name, SimEventKind.Note, SimEventLane.E);
                }
            }
            else if (o.Status == ImagingOrderStatus.OnTable && o.Making is null
                     && Seconds - o.OrderedAt >= ImagingOrder.ToTableSeconds + ImagingOrder.ScanSeconds)
            {
                o.Making = _imaging.MakeImagesAsync(ImagingRequest(o)).WaitAsync(SimImagingContract.TimeoutFor(o.Study.Modality));
                FinishImages(o);
            }
            else if (o.Status == ImagingOrderStatus.OnTable)
            {
                FinishImages(o);
            }
        }
    }

    /// <summary>The Sim Rad contract request for <paramref name="o"/>: the patient as they are when the scan ends.</summary>
    private SimImagingRequest ImagingRequest(ImagingOrder o) => new(
        SimImagingContract.Version, o.Id, o.Study, Patient, Seconds, BloodLossMl,
        _bleeds.Select(b => new SimImagingBleed(b.Site, EffectiveRate(b), b.Control)).ToList(),
        _complications.Where(c => c.IsActive).Select(c => c.Kind).ToList(),
        _orders.Any(e => e != o && e.Study.WithContrast && e.Making is not null),
        _boluses.Any(d => d.Drug.IsLytic) || _pumps.Any(p => p.OnBoard?.Drug.IsLytic == true))
    {
        Neuro = NeuroNow(),
        Injuries = _injuries.Select(i => new SimImagingInjury(i.Kind, i.Info.Organ, i.Info.Side, i.Grade, Seconds - i.StartedAt,
            i.Bleed.LostMl, EffectiveRate(i.Bleed) >= InternalInjuries.ActiveBleedMlPerMin)).ToList(),
        Interventions = _done.OrderBy(d => d.Value).Select(d => new SimImagingIntervention(d.Key, Seconds - d.Value, ChestSide(d.Key))).ToList(),
    };

    /// <summary>
    /// The side a chest drain or needle decompression went in (contract v5): Sim Med's haemothorax is left-sided and its tension
    /// pneumothorax right-sided, so a drain goes left when the run has had a haemothorax (active or resolved), else right; a needle right.
    /// </summary>
    private SimBodySide? ChestSide(InterventionKind kind) => kind switch
    {
        InterventionKind.ChestTube => _complications.Any(c => c.Kind == ComplicationKind.Haemothorax) ? SimBodySide.Left : SimBodySide.Right,
        InterventionKind.NeedleDecompression => SimBodySide.Right,
        _ => null,
    };

    /// <summary>
    /// The neuro picture for the Sim Rad contract: GCS, blown pupil, weak side, and how long the brain bleed has run (v2); with a
    /// brain bleed, the GCS it alone causes and the scenario's bleed type and side (v3, D193).
    /// </summary>
    private SimImagingNeuro NeuroNow()
    {
        var ich = _complications.FirstOrDefault(c => c.IsActive && c.Kind == ComplicationKind.IntracranialHaemorrhage);
        var choice = ich is null ? null : BrainBleedChoice;
        return new SimImagingNeuro(
            SimImagingNeuro.ParseGcs(Findings["gcs"]),
            SimImagingNeuro.ParseSide(Findings["pupils"], "blown"),
            SimImagingNeuro.ParseSide(Findings["motor"], "weak"),
            ich is null ? null : Seconds - ich.StartedAt)
        {
            BleedGcs = ich is null ? null : BrainBleedGcs,
            BleedType = choice?.Type,
            BleedSide = choice?.Side,
        };
    }

    /// <summary>Ends the order once the provider is done; a failed or timed-out provider counts as "no images yet".</summary>
    private void FinishImages(ImagingOrder o)
    {
        if (o.Making is not { IsCompleted: true } making) return;
        var result = making.IsCompletedSuccessfully ? making.Result : null;
        o.ImagesReference = result?.SeriesReference;
        // No provider makes ultrasound yet, so a FAST reports the haemoperitoneum itself (D207).
        o.Findings = result?.Findings ?? (o.Study.Key == "fast" ? FastFinding() : null);
        o.Status = result is null ? ImagingOrderStatus.NoImagesYet : ImagingOrderStatus.ImagesReady;
        Log(result is null ? "Scanned (no simulated images yet): " + o.Study.Name : "Images ready: " + o.Study.Name,
            SimEventKind.Note, SimEventLane.E);
        if (result?.Findings is null && o.Findings is { } fast) Log(fast, SimEventKind.Note, SimEventLane.E);
        if (result is not null && _imaging is ISimImagingConsole console && console.NoteFor(result) is { } note)
            Log(note, SimEventKind.Assessed, SimEventLane.E);
    }

    private void RunScheduled()
    {
        while (_scheduled.Count > 0)
        {
            var due = _scheduled.Where(s => s.At <= Seconds).OrderBy(s => s.At).FirstOrDefault();
            if (due is null) return;
            _scheduled.Remove(due);
            due.Run(this);
        }
    }

    private void ScenarioTick()
    {
        if (Scenario is not { } run) return;
        var t = run.Phase.Triggers.Where(t => t.Kind == PhaseTriggerKind.AfterSeconds && Seconds - run.PhaseStartedAt >= run.TriggerSeconds(t))
            .OrderBy(t => t.Seconds).FirstOrDefault();
        if (t is not null) EnterPhase(t.GoTo);
    }
}
