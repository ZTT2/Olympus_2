using Olympus_2.Models.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>The Sim Med order bar: what each kind of order says it will do, and what it does.</summary>
public class SimOrderParserTests
{
    private sealed class Target : ISimOrderTarget
    {
        public PatientPhysiology Physiology { get; } = new(SimPatient.Default with { WeightKg = 92 });
        public double DefaultTransitionSeconds => 30;
        public List<(VitalsPatch Patch, double Seconds)> Vitals { get; } = [];
        public int Cuffs;
        public void SetVitals(VitalsPatch patch, double seconds) => Vitals.Add((patch, seconds));
        public void CycleNibp() => Cuffs++;
    }

    private static SimOrder Run(Target t, string text)
    {
        var order = SimOrderParser.Parse(text, t)!;
        Assert.True(order.IsUnderstood, order.Label);
        order.Run!(t);
        return order;
    }

    [Fact]
    public void A_weight_based_bolus_shows_the_total_and_warns_when_far_above_the_reference()
    {
        var t = new Target();
        var usual = SimOrderParser.Parse("Ketamine 0.35 mg/kg", t)!;
        Assert.Equal("Ketamine 0.35 mg/kg = 32.2 mg for 92 kg, IV bolus", usual.Label);
        Assert.Null(usual.Warning);
        var high = Run(t, "ketamine 3.5 mg/kg");
        Assert.Equal("That is 3.5× the reference dose.", high.Warning);
        Assert.Contains(t.Physiology.Boluses, d => d.Drug.Key == "ketamine" && Math.Abs(d.Plasma - 3.5) < 1e-9);
    }

    [Fact]
    public void A_total_dose_is_converted_for_a_per_kg_drug_and_a_wrong_unit_is_refused()
    {
        var t = new Target();
        Run(t, "ketamine 92 mg");
        Assert.Equal(1, t.Physiology.Boluses.Single().Plasma, 9);
        Assert.False(SimOrderParser.Parse("ketamine 2 mcg/kg", t)!.IsUnderstood);
    }

    [Fact]
    public void A_rate_starts_the_next_free_pump_and_an_infusion_only_drug_needs_no_unit()
    {
        var t = new Target();
        var order = Run(t, "norepinephrine 0.1 mcg/kg/min");
        Assert.Equal("Pump A: Norepinephrine 0.1 mcg/kg/min (34.5 mL/h)", order.Label);
        Run(t, "norepinephrine 0.05");
        Assert.True(t.Physiology.Pumps[1].IsRunning);
        Assert.False(SimOrderParser.Parse("norepinephrine 8 mcg", t)!.IsUnderstood);
    }

    [Theory]
    [InlineData("push 5 mg ketamine", "ketamine", 5.0 / 92)]
    [InlineData("Push 5 mgs Ketamine.", "ketamine", 5.0 / 92)]
    [InlineData("please give 50 mg of ketamine iv push", "ketamine", 50.0 / 92)]
    [InlineData("ketamin 92 mg", "ketamine", 1)]
    [InlineData("keta mean 92 mg", "ketamine", 1)]
    [InlineData("rock your onium 1.2 mg/kg", "rocuronium", 1.2)]
    [InlineData("give 1 mg of adrenaline", "epinephrine", 1000)]
    [InlineData("versed 4.6 mg", "midazolam", 0.05)]
    [InlineData("txa 1 g", "txa", 1000)]
    [InlineData("6 mg adenosine stat", "adenosine", 6)]
    [InlineData("Zero point five milligrams atropine.", "atropine", 0.5)]
    [InlineData("Rocuronium 1.2 em gee per kay gee", "rocuronium", 1.2)]
    [InlineData("Push 100 mikes fentanyl", "fentanyl", 100.0 / 92)]
    public void A_bolus_is_understood_the_way_people_say_it(string said, string key, double dose)
    {
        var t = new Target();
        var order = Run(t, VoiceOrderText.Clean(said));
        var drug = SimDrugs.Find(key)!;
        Assert.Contains(drug.Name, order.Label);
        Assert.Equal(dose / drug.ReferenceBolus, t.Physiology.Boluses.Single(d => d.Drug.Key == key).Plasma, 6);
    }

    [Theory]
    [InlineData("pizza 5 mg")]
    [InlineData("5 mg")]
    [InlineData("push 5 mg")]
    [InlineData("ketamine 2 mcg/kg")]
    public void A_dose_without_a_drug_it_could_mean_is_not_run(string said) =>
        Assert.False(SimOrderParser.Parse(said, new Target())!.IsUnderstood);

    [Fact]
    public void Order_words_around_other_orders_are_dropped_too()
    {
        var t = new Target();
        Assert.Equal("CPR", Run(t, "start cpr").Label);
        Run(t, "a fib");
        Assert.Equal(CardiacRhythm.AtrialFibrillation, t.Physiology.Rhythm);
        Assert.StartsWith("Send to imaging", Run(t, "get a ct head").Label);
    }

    [Theory]
    [InlineData("vt", CardiacRhythm.VentricularTachycardia)]
    [InlineData("AF", CardiacRhythm.AtrialFibrillation)]
    [InlineData("complete heart block", CardiacRhythm.ThirdDegreeBlock)]
    [InlineData("asystole", CardiacRhythm.Asystole)]
    public void Rhythms_by_name_or_short_form(string text, CardiacRhythm rhythm)
    {
        var t = new Target();
        Run(t, text);
        Assert.Equal(rhythm, t.Physiology.Rhythm);
    }

    [Fact]
    public void Vitals_take_the_default_transition_or_their_own()
    {
        var t = new Target();
        Assert.Equal("Blood pressure to 80/45 over 2 min", Run(t, "bp 80/45 over 2 min").Label);
        Run(t, "hr 140");
        Run(t, "temp 39.2 over 90 s");
        Assert.Equal((new VitalsPatch(Systolic: 80, Diastolic: 45), 120.0), t.Vitals[0]);
        Assert.Equal((new VitalsPatch(HeartRate: 140), 30.0), t.Vitals[1]);
        Assert.Equal((new VitalsPatch(Temperature: 39.2), 90.0), t.Vitals[2]);
    }

    [Fact]
    public void Interventions_bleeds_tourniquets_imaging_complications_and_the_cuff()
    {
        var t = new Target();
        Assert.Equal("No limb bleed to put a tourniquet on.", SimOrderParser.Parse("tourniquet", t)!.Label);
        Run(t, "bleed thigh 200");
        Run(t, "tourniquet");
        Assert.Equal(BleedControl.Tourniquet, t.Physiology.Bleeds.Single().Control);
        Run(t, "intubate");
        Assert.Contains(InterventionKind.Ventilator, t.Physiology.RunningInterventions.Keys);
        Assert.Equal("Stop: Oxygen, non-rebreather", (Run(t, "o2"), SimOrderParser.Parse("o2", t)!.Label).Item2);
        Run(t, "ct head");
        Assert.Single(t.Physiology.ImagingOrders);
        Run(t, "anaphylaxis");
        Assert.Contains(t.Physiology.ComplicationsUnderWay, c => c.Kind == ComplicationKind.Anaphylaxis);
        Run(t, "cycle nibp");
        Assert.Equal(1, t.Cuffs);
    }

    [Fact]
    public void Assessed_findings_and_team_decisions_are_logged()
    {
        var t = new Target();
        Assert.Equal("Log: the team assessed pupils (Equal, reactive)", Run(t, "assess pupils").Label);
        Run(t, "decide activate massive transfusion");
        Assert.Equal(SimEventKind.Assessed, t.Physiology.Events[^2].Kind);
        Assert.Equal("Decision: activate massive transfusion", t.Physiology.Events[^1].Text);
    }

    [Fact]
    public void In_schedules_any_order_for_later()
    {
        var t = new Target();
        var order = Run(t, "in 2 min vt");
        Assert.Equal("In 2 min: Rhythm: VT with a pulse", order.Label);
        Assert.Equal(CardiacRhythm.Sinus, t.Physiology.Rhythm);
        for (var i = 0; i < 121; i++) t.Physiology.Step(PatientPresets.NormalAdult.Vitals, 1);
        Assert.Equal(CardiacRhythm.VentricularTachycardia, t.Physiology.Rhythm);
    }

    [Fact]
    public void Blank_is_nothing_and_nonsense_says_how_to_order()
    {
        var t = new Target();
        Assert.Null(SimOrderParser.Parse("   ", t));
        Assert.Equal(SimOrderParser.NotUnderstood, SimOrderParser.Parse("make it better", t)!.Label);
        Assert.False(SimOrderParser.Parse("in 2 min make it better", t)!.IsUnderstood);
    }
}
