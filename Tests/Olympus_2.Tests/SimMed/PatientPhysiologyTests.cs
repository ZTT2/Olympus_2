using Olympus_2.Models.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>The Sim Med engine: drugs, comorbidities, bleeding and valves, interventions, complications, rhythm, findings.</summary>
public class PatientPhysiologyTests
{
    private static readonly PatientVitals Normal = PatientPresets.NormalAdult.Vitals;

    private static SimDrug Drug(string key) => SimDrugs.Find(key)!;

    private static PatientPhysiology Engine(params Comorbidity[] comorbidities) =>
        new(SimPatient.Default with { WeightKg = 92, Comorbidities = new HashSet<Comorbidity>(comorbidities) });

    /// <summary>Runs <paramref name="seconds"/> in 0.1 s steps from <paramref name="manual"/>; returns the last vitals.</summary>
    private static PatientVitals Run(PatientPhysiology p, double seconds, PatientVitals? manual = null)
    {
        var v = p.Current;
        for (var t = 0.0; t < seconds - 1e-9; t += 0.1) v = p.Step(manual ?? Normal, 0.1);
        return v;
    }

    /// <summary>The highest heart rate over <paramref name="seconds"/>.</summary>
    private static int PeakHeartRate(PatientPhysiology p, double seconds)
    {
        var peak = 0;
        for (var t = 0.0; t < seconds; t += 0.5) peak = Math.Max(peak, Run(p, 0.5).HeartRate);
        return peak;
    }

    [Fact]
    public void With_nothing_given_the_patient_shows_the_instructors_vitals_unchanged()
    {
        var p = new PatientPhysiology();
        foreach (var preset in PatientPresets.All)
            Assert.Equal(preset.Vitals, Run(p, 2, preset.Vitals));
        Assert.Equal(EcgMorphology.Normal, p.Morphology);
    }

    [Fact]
    public void Weight_based_doses_and_pump_rates()
    {
        var ketamine = Drug("ketamine");
        Assert.Equal(322, DoseMath.Total(3.5, DoseUnit.MgPerKg, 92), 6);
        Assert.Equal(32.2, DoseMath.Millilitres(ketamine, 3.5, DoseUnit.MgPerKg, 92)!.Value, 6);
        Assert.Equal(3.5, DoseMath.OfReference(ketamine, 3.5, DoseUnit.MgPerKg, 92), 6);
        // 0.1 mcg/kg/min × 92 kg × 60 = 552 mcg/h at 16 mcg/mL = 34.5 mL/h
        Assert.Equal(34.5, DoseMath.PumpMlPerHour(Drug("norepinephrine"), 0.1, DoseUnit.McgPerKgPerMinute, 92)!.Value, 6);
        Assert.Null(DoseMath.Millilitres(ketamine, 1, DoseUnit.Mcg, 92));
    }

    [Fact]
    public void Effects_build_after_a_bolus_peak_and_fade()
    {
        var p = Engine();
        p.GiveBolus(Drug("ketamine"), 1);
        var first = p.Step(Normal, 0.1).HeartRate;
        var peak = PeakHeartRate(p, 60);
        var later = Run(p, 3600).HeartRate;
        Assert.True(first < peak, $"no build-up: {first} then {peak}");
        Assert.True(peak >= Normal.HeartRate + 12, $"peak {peak}");
        Assert.True(later <= Normal.HeartRate + 2, $"still {later} after an hour");
    }

    [Fact]
    public void A_tenfold_ketamine_dose_gives_sinus_tachycardia_where_the_usual_dose_barely_moves_the_rate()
    {
        var low = Engine();
        low.GiveBolus(Drug("ketamine"), 0.35);
        var high = Engine();
        high.GiveBolus(Drug("ketamine"), 3.5);
        var lowPeak = PeakHeartRate(low, 90);
        var highPeak = PeakHeartRate(high, 90);
        Assert.True(lowPeak < 90, $"0.35 mg/kg peaked at {lowPeak}");
        Assert.True(highPeak > 120, $"3.5 mg/kg peaked at {highPeak}");
        Assert.Equal(SimEventKind.Warning, high.Events.Single(e => e.Lane == SimEventLane.Drugs).Kind);
        Assert.Contains("(322 mg)", high.Events.Single(e => e.Lane == SimEventLane.Drugs).Text);
    }

    [Fact]
    public void A_beta_blocker_blunts_the_rise_and_coronary_disease_adds_ST_depression()
    {
        var plain = Engine();
        var blocked = Engine(Comorbidity.BetaBlocked);
        var cad = Engine(Comorbidity.CoronaryArteryDisease);
        foreach (var p in new[] { plain, blocked, cad }) p.GiveBolus(Drug("ketamine"), 3.5);
        Assert.True(PeakHeartRate(blocked, 90) < PeakHeartRate(plain, 90) - 20);
        Run(cad, 120);
        Run(plain, 30);
        Assert.True(cad.Morphology.StShiftMv < -0.08, $"ST {cad.Morphology.StShiftMv}");
        Assert.True(plain.Morphology.StShiftMv > -0.05, $"no CAD but ST {plain.Morphology.StShiftMv}");
        Assert.Contains(cad.Events, e => e.Text.StartsWith("ECG: ST depression", StringComparison.Ordinal));
    }

    [Fact]
    public void Latent_Brugada_is_unmasked_by_high_dose_ketamine_but_not_by_the_usual_dose()
    {
        var usual = Engine(Comorbidity.LatentBrugada);
        usual.GiveBolus(Drug("ketamine"), 1);
        var high = Engine(Comorbidity.LatentBrugada);
        high.GiveBolus(Drug("ketamine"), 3.5);
        Run(usual, 120);
        Run(high, 120);
        Assert.True(usual.Morphology.Brugada < 0.1);
        Assert.True(high.Morphology.Brugada > 0.5, $"Brugada {high.Morphology.Brugada}");
        Assert.Contains("Coved ST elevation in V1 (Brugada type 1)", high.Morphology.Findings());
    }

    [Fact]
    public void Hepatic_impairment_makes_a_drug_last_longer()
    {
        var normal = Engine();
        var hepatic = Engine(Comorbidity.HepaticImpairment);
        normal.GiveBolus(Drug("midazolam"), 0.1);
        hepatic.GiveBolus(Drug("midazolam"), 0.1);
        Run(normal, 1200);
        Run(hepatic, 1200);
        Assert.True(hepatic.Boluses[0].EffectSite > normal.Boluses[0].EffectSite * 1.3);
    }

    [Fact]
    public void Naloxone_reverses_fentanyl_and_only_infused_drugs_refuse_a_bolus()
    {
        var p = Engine();
        p.GiveBolus(Drug("fentanyl"), 3);
        Run(p, 60);
        var before = p.Boluses.Single(d => d.Drug.Key == "fentanyl").EffectSite;
        p.GiveBolus(Drug("naloxone"), 0.4);
        Assert.True(p.Boluses.Single(d => d.Drug.Key == "fentanyl").EffectSite < before * 0.5);
        Assert.False(p.GiveBolus(Drug("norepinephrine"), 8));
        Assert.False(p.GiveBolus(Drug("ketamine"), 0));
    }

    [Fact]
    public void A_pump_sends_its_rate_in_mL_per_hour_to_the_IV_rig_and_raises_the_pressure()
    {
        var device = new SimulatedInfusionDevice();
        var p = new PatientPhysiology(SimPatient.Default with { WeightKg = 92 }, device);
        Assert.True(p.SetInfusion('A', Drug("norepinephrine"), 0.1));
        Assert.Equal(34.5, device.Rate('A'), 6);
        Assert.True(Run(p, 600).ArtSystolic > Normal.ArtSystolic + 15);
        p.StopInfusion('A');
        Assert.Equal(0, device.Rate('A'));
        Assert.False(p.SetInfusion('Z', Drug("norepinephrine"), 0.1));
        Assert.False(p.SetInfusion('B', Drug("adenosine"), 1));
    }

    [Fact]
    public void A_bleed_opens_its_valve_drains_the_patient_and_a_tourniquet_closes_it()
    {
        var valves = new SimulatedBloodValves();
        var p = new PatientPhysiology(SimPatient.Default with { WeightKg = 80 }, valves: valves);
        var bleed = p.StartBleed(BleedSite.LeftThigh, 200);
        Assert.Equal(1, bleed.Valve);
        var v = Run(p, 600);
        Assert.Equal(0.8, valves.Opening(1), 6);
        Assert.InRange(p.BloodLossMl, 1990, 2010);
        Assert.Equal(3, BloodLoss.Class(p.BloodLossFraction));
        Assert.True(v.HeartRate > Normal.HeartRate + 40 && v.ArtSystolic < Normal.ArtSystolic - 20, $"{v.HeartRate} {v.ArtSystolic}");

        Assert.True(p.ControlBleed(bleed.Id, BleedControl.Tourniquet));
        Run(p, 1);
        Assert.Equal(0, valves.Opening(1));
        Assert.Contains(p.Events, e => e.ActionKey == "tourniquet" && e.Text.Contains("valve V1 closed"));
        Assert.Equal(p.Seconds - 1, p.FirstDone("tourniquet")!.Value, 6);
    }

    [Fact]
    public void Controls_fit_their_sites_and_pressure_throttles()
    {
        var p = Engine();
        var scalp = p.StartBleed(BleedSite.Scalp, 100);
        var pelvis = p.StartBleed(BleedSite.Pelvis, 100);
        Assert.Null(pelvis.Valve);
        Assert.False(p.ControlBleed(scalp.Id, BleedControl.Tourniquet));
        Assert.False(p.ControlBleed(pelvis.Id, BleedControl.DirectPressure));
        Assert.True(p.ControlBleed(scalp.Id, BleedControl.DirectPressure));
        Assert.Equal(35, p.EffectiveRate(scalp), 6);
        p.Perform(InterventionKind.PelvicBinder);
        Assert.Equal(BleedControl.PelvicBinder, pelvis.Control);
    }

    [Fact]
    public void Anticoagulants_and_lytics_make_bleeding_worse_and_tranexamic_acid_slows_it()
    {
        var warfarin = Engine(Comorbidity.Warfarin);
        var b = warfarin.StartBleed(BleedSite.RightForearm, 100);
        Assert.Equal(200, warfarin.EffectiveRate(b), 6);

        var lytic = Engine();
        var c = lytic.StartBleed(BleedSite.RightForearm, 100);
        lytic.GiveBolus(Drug("alteplase"), 0.9);
        Run(lytic, 30);
        Assert.True(lytic.EffectiveRate(c) > 200);
        Assert.Contains(lytic.Bleeds, x => x.Site == BleedSite.IvSite);

        var txa = Engine();
        var d = txa.StartBleed(BleedSite.RightForearm, 100);
        txa.GiveBolus(Drug("txa"), 1000);
        Run(txa, 30);
        Assert.Equal(70, txa.EffectiveRate(d), 6);
    }

    [Fact]
    public void Lytics_in_a_patient_at_risk_cause_a_brain_bleed_later()
    {
        var risky = new PatientPhysiology(SimPatient.Default with
            { AgeYears = 78, Comorbidities = new HashSet<Comorbidity> { Comorbidity.DirectOralAnticoagulant } });
        risky.GiveBolus(Drug("alteplase"), 0.9);
        Run(risky, 60);
        Assert.DoesNotContain(risky.ComplicationsUnderWay, c => c.Kind == ComplicationKind.IntracranialHaemorrhage);
        Run(risky, 40);
        Assert.Contains(risky.ComplicationsUnderWay, c => c.Kind == ComplicationKind.IntracranialHaemorrhage);
        Assert.Equal("Left blown", risky.Findings["pupils"]);

        var young = Engine();
        young.GiveBolus(Drug("alteplase"), 0.9);
        Run(young, 120);
        Assert.Empty(young.ComplicationsUnderWay);
    }

    [Fact]
    public void Succinylcholine_triggers_malignant_hyperthermia_in_a_susceptible_patient_and_dantrolene_treats_it()
    {
        var p = Engine(Comorbidity.MalignantHyperthermiaSusceptible);
        p.GiveBolus(Drug("succinylcholine"), 1.5);
        var hot = Run(p, 240);
        Assert.True(hot.Temperature > Normal.Temperature + 2, $"{hot.Temperature}");
        Assert.True(hot.EtCo2 > Normal.EtCo2 + 20, $"EtCO2 {hot.EtCo2}");
        p.GiveBolus(Drug("dantrolene"), 2.5);
        Assert.False(p.ComplicationsUnderWay.Single().IsActive);
        Assert.True(Run(p, 120).EtCo2 < hot.EtCo2 - 20);
    }

    [Fact]
    public void A_tension_pneumothorax_develops_and_needle_decompression_relieves_it()
    {
        var p = Engine();
        p.StartComplication(ComplicationKind.TensionPneumothorax);
        Assert.Equal("Absent right", p.Findings["breath"]);
        var sick = Run(p, 90);
        Assert.True(sick.SpO2 < Normal.SpO2 - 10 && sick.ArtSystolic < Normal.ArtSystolic - 35);
        p.Perform(InterventionKind.NeedleDecompression);
        Assert.Equal(Normal.SpO2, Run(p, 100).SpO2);
        Assert.Contains(p.Events, e => e.Text == "Tension pneumothorax (right): treated with Needle decompression");
    }

    [Fact]
    public void Without_a_pulse_there_is_no_pressure_CPR_perfuses_and_a_shock_converts_VF()
    {
        var p = Engine();
        p.SetRhythm(CardiacRhythm.VentricularFibrillation);
        var arrest = Run(p, 10);
        Assert.Equal(0, arrest.ArtSystolic);
        Assert.Equal(0, arrest.HeartRate);
        Assert.Equal("Absent", p.Findings["pulses"]);
        Assert.Equal(SimEventKind.Danger, p.Events.Last(e => e.Text.StartsWith("Rhythm", StringComparison.Ordinal)).Kind);
        p.Perform(InterventionKind.Cpr);
        Assert.Equal(55, Run(p, 1).ArtSystolic);
        p.Perform(InterventionKind.Defibrillation);
        Assert.Equal(CardiacRhythm.Sinus, p.Rhythm);
        p.Perform(InterventionKind.Cpr);
        Assert.Empty(p.RunningInterventions);
        p.Perform(InterventionKind.Defibrillation);
        Assert.Contains(p.Events, e => e.Text == "Shock delivered: no change in rhythm");
    }

    [Fact]
    public void Apnoea_desaturates_faster_with_obesity_and_bagging_rescues()
    {
        var apnoea = Normal with { RespiratoryRate = 0 };
        var lean = Engine();
        var obese = Engine(Comorbidity.Obesity);
        var leanV = Run(lean, 30, apnoea);
        var obeseV = Run(obese, 30, apnoea);
        Assert.True(obeseV.SpO2 < leanV.SpO2 - 5, $"{obeseV.SpO2} vs {leanV.SpO2}");
        obese.Perform(InterventionKind.BagValveMask);
        var bagged = Run(obese, 60, apnoea);
        Assert.True(bagged.SpO2 >= 93 && bagged.RespiratoryRate == 14);
    }

    [Fact]
    public void Warming_and_cooling_move_the_temperature_slowly()
    {
        var p = Engine();
        p.Perform(InterventionKind.IcePacks);
        p.Perform(InterventionKind.EvaporativeCooling);
        var cooled = Run(p, 600);
        Assert.InRange(cooled.Temperature, Normal.Temperature - 2.4, Normal.Temperature - 2.2);
        p.Perform(InterventionKind.IcePacks);
        Assert.False(p.RunningInterventions.ContainsKey(InterventionKind.IcePacks));
    }

    [Fact]
    public void Assessed_findings_and_decisions_are_logged_with_the_vitals_of_the_moment()
    {
        var p = Engine();
        p.StartBleed(BleedSite.LeftThigh, 300);
        Run(p, 300);
        p.RecordAssessed("wounds");
        p.RecordDecision("Activate massive transfusion");
        var assessed = p.Events.Single(e => e.Kind == SimEventKind.Assessed);
        Assert.Equal("Assessed wounds: Left thigh laceration", assessed.Text);
        Assert.Equal(SimEventLane.E, assessed.Lane);
        Assert.Equal(p.Current.HeartRate, assessed.Vitals.HeartRate);
        Assert.Equal("assessed:wounds", assessed.ActionKey);
        Assert.Equal(SimEventLane.Decisions, p.Events.Last().Lane);
        Assert.Throws<ArgumentException>(() => p.RecordAssessed("nonsense"));
    }

    [Fact]
    public void Capillary_refill_and_pulses_follow_the_physiology_until_the_instructor_sets_them()
    {
        var p = Engine();
        Run(p, 1, Normal with { ArtSystolic = 70, ArtDiastolic = 40 });
        Assert.Equal("Over 4 s", p.Findings["cap"]);
        Assert.Equal("Weak, thready", p.Findings["pulses"]);
        p.SetFinding("cap", "Under 2 s");
        Run(p, 1, Normal with { ArtSystolic = 70, ArtDiastolic = 40 });
        Assert.Equal("Under 2 s", p.Findings["cap"]);
        Assert.False(p.Findings.IsAutomatic("cap"));
    }

    [Fact]
    public void Scheduled_steps_run_at_their_time()
    {
        var p = Engine();
        var step = p.Schedule(120, "VT", x => x.SetRhythm(CardiacRhythm.VentricularTachycardia));
        Assert.Contains(p.Events, e => e.Text == "Scheduled in 2 min: VT");
        Run(p, 119);
        Assert.Equal(CardiacRhythm.Sinus, p.Rhythm);
        Run(p, 2);
        Assert.Equal(CardiacRhythm.VentricularTachycardia, p.Rhythm);
        Assert.Equal(170, p.Current.HeartRate);
        Assert.Empty(p.Scheduled);
        p.CancelScheduled(step);
    }

    [Fact]
    public void Imaging_orders_go_to_the_table_then_wait_for_Sim_Rad()
    {
        var p = Engine();
        var order = p.OrderImaging(ImagingStudies.Find("ct-head")!);
        Run(p, 61);
        Assert.Equal(ImagingOrderStatus.OnTable, order.Status);
        Run(p, 120);
        Assert.Equal(ImagingOrderStatus.NoImagesYet, order.Status);
        Assert.Equal(0, p.FirstDone("ct-head"));
    }

    [Fact]
    public void The_libraries_are_complete_and_their_names_unique()
    {
        Assert.Equal(Enum.GetValues<Comorbidity>().Length, Comorbidities.All.Count);
        Assert.True(Comorbidities.All.Count >= 45);
        Assert.Equal(Comorbidities.All.Count, Comorbidities.All.Select(c => c.Name).Distinct().Count());
        Assert.Equal(Enum.GetValues<InterventionKind>().Length, Interventions.All.Select(i => i.Key).Distinct().Count());
        Assert.Equal(Enum.GetValues<ComplicationKind>().Length, Complications.All.Count);
        Assert.Equal(Enum.GetValues<CardiacRhythm>().Length, CardiacRhythms.All.Count);
        Assert.Equal(SimDrugs.All.Count, SimDrugs.All.Select(d => d.Key).Distinct().Count());
        foreach (var c in Complications.All)
        foreach (var key in c.TreatedBy)
            Assert.True(SimDrugs.Find(key) is not null || Interventions.FindByKey(key) is not null, $"{c.Name}: {key}");
        foreach (var c in Complications.All)
        foreach (var key in c.Findings.Keys)
            Assert.NotNull(AbcdeFindings.Find(key));
        var keys = SimActions.All().Select(a => a.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    [Fact]
    public void Transitions_run_from_instant_to_ten_minutes_and_take_a_custom_length()
    {
        Assert.Equal([0, 10, 30, 60, 120, 300, 600], VitalsTransition.All.Select(t => t.Seconds));
        Assert.Same(VitalsTransition.TwoMinutes, VitalsTransition.Custom(120));
        Assert.Equal("Over 45 s", VitalsTransition.Custom(45).Name);
        Assert.Equal("Over 1.5 min", VitalsTransition.Custom(90).Name);
        Assert.Equal("Over 1 h 30 min", VitalsTransition.Custom(5400).Name);
        Assert.Equal(VitalsTransition.MaxSeconds, VitalsTransition.Custom(1e9).Seconds);
        Assert.Same(VitalsTransition.Instant, VitalsTransition.Custom(-5));
    }
}
