using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Models.RadiationSafety;

namespace Olympus_2.Tests.Compliance;

/// <summary>
/// The pure physics and rules of the radiation and MR safety records (B3 G4): the 5 G contour, MR zones, wipe-test arithmetic, decay-in-storage holds,
/// the incident clocks, the technique chart doses and the scatter map. Each number is worked by hand in the comment beside it.
/// </summary>
public class RadiationSafetyPhysicsTests
{
    private static ReferenceModel Magnet(string? radial = "2.6", string? axial = "4.1", string? contour = "0.5 mT (5 G)") => new()
    {
        Make = "Siemens", Model = "Aera", Modality = ModalityGroup.MRI,
        Values = new(StringComparer.OrdinalIgnoreCase) { ["fringeField"] = radial, ["fringeAxial"] = axial, ["fringeContour"] = contour, ["fieldStrength"] = "1.5", ["maxSfg"] = "20" }
    };

    [Fact]
    public void The_5_gauss_line_comes_only_from_the_model_and_its_ellipse_has_the_vendor_extents()
    {
        Assert.NotNull(MrSafetyLayer.Fringe(1, null).Missing);                     // no model: nothing drawn, and it says why
        var none = MrSafetyLayer.Fringe(1, Magnet(radial: null));
        Assert.False(none.CanDraw);                                                 // never a guessed extent
        Assert.Contains("vendor", none.Missing);
        var fringe = MrSafetyLayer.Fringe(1, Magnet());
        var line = Assert.Single(fringe.Lines);
        Assert.Equal("5 G line (0.5 mT)", line.Label);
        Assert.True(line.IsControlledAreaLine);
        Assert.Equal("9 G line (0.9 mT)", MrSafetyLayer.MainLineLabel("0.9 mT (9 G)"));

        // A 1000 × 500 px drawing at 0.02 m/px is 20 m × 10 m. The axial semi-axis 4.1 m is 205 px = 0.205 of the width along the bore (bore horizontal).
        var contour = MrSafetyLayer.Contour(new MapPoint(0.5, 0.5), line, 0, 0.02, 1000, 500)!;
        Assert.Equal(MrSafetyLayer.ContourSteps, contour.Count);
        Assert.Equal(0.5 + 0.205, contour[0].X, 9);
        Assert.Equal(0.5, contour[0].Y, 9);
        Assert.Equal(0.5 + 2.6 / 0.02 / 500, contour[MrSafetyLayer.ContourSteps / 4].Y, 9);   // 90°: the radial 2.6 m across = 130 px = 0.26 of the height
        var turned = MrSafetyLayer.Contour(new MapPoint(0.5, 0.5), line, 90, 0.02, 1000, 500)!;
        Assert.Equal(0.5 + 4.1 / 0.02 / 500, turned[0].Y, 9);                     // bore turned 90°: the axial extent runs down the drawing
        Assert.Null(MrSafetyLayer.Contour(new MapPoint(0.5, 0.5), line, 0, null, 1000, 500));   // no scale: no line
    }

    [Fact]
    public void A_controlled_line_outside_zone_III_or_IV_is_counted_and_the_zone_on_top_decides()
    {
        var square = new[] { new MapPoint(0.4, 0.4), new MapPoint(0.6, 0.4), new MapPoint(0.6, 0.6), new MapPoint(0.4, 0.6), new MapPoint(1.2, 0.5) };
        Assert.Equal(0, MrSafetyLayer.OutsideControlledZones(square, []));          // no zones painted: nothing to check
        var zones = new List<MrZone> { MrSafetyLayer.ZoneFrom(new MapPoint(0.3, 0.3), new MapPoint(0.7, 0.7), 4)! };
        Assert.Equal(0, MrSafetyLayer.OutsideControlledZones(square, zones));       // the point off the drawing is not counted
        zones.Add(MrSafetyLayer.ZoneFrom(new MapPoint(0.55, 0.35), new MapPoint(0.65, 0.65), 2)!);
        Assert.Equal(2, MrSafetyLayer.OutsideControlledZones(square, zones));       // a Zone II painted over two corners
        Assert.Equal("Zone IV", zones[0].Name);
        Assert.Null(MrSafetyLayer.ZoneFrom(new MapPoint(0.1, 0.1), new MapPoint(0.101, 0.3), 3));   // a click, not a drag
        Assert.Throws<ArgumentOutOfRangeException>(() => MrSafetyLayer.ZoneFrom(new MapPoint(0, 0), new MapPoint(1, 1), 5));
    }

    [Fact]
    public void A_wipe_is_net_dpm_and_the_suggested_levels_follow_the_nureg_model_procedure()
    {
        var survey = new NmSurvey(1, 1, NmSurveys.Wipe, DateTime.Today, "Hot lab", "Tc-99m", "Well", 50, 0.5, NmSurveys.CpmUnit, 2000,
            [new SurveyPoint("Sink", 1050), new SurveyPoint("Bench", 30), new SurveyPoint("Floor", 250, 100)], null, null);
        var results = survey.Results;
        Assert.Equal(2000, results[0].Value, 9);        // (1050 − 50) ÷ 0.5 = 2000 dpm: at the level, not over
        Assert.False(results[0].Over);
        Assert.Equal(0, results[1].Value);              // below background reads zero, never negative
        Assert.Equal(400, results[2].Value, 9);         // (250 − 50) ÷ 0.5, over its own level of 100
        Assert.True(results[2].Over);
        Assert.Equal(1, survey.OverCount);
        var shipped = NmActionLevels.Defaults;                                      // suggested starts, editable per practice
        Assert.Equal(20_000, NmActionLevels.For(shipped, "Tc-99m", true));
        Assert.Equal(2_000, NmActionLevels.For(shipped, "tc-99m", false));
        Assert.Equal(2_000, NmActionLevels.For(shipped, "I-131", true));
        Assert.Equal(200, NmActionLevels.For(shipped, "I-131", false));
        Assert.Null(NmActionLevels.For(shipped, "F-18", true));                    // none shipped: the licence must say
        Assert.Null(NmActionLevels.For(shipped, "Xe-133", true));                  // no unverified group membership is claimed
        Assert.Contains("check your licence conditions", NmActionLevels.Note);
        var own = NmActionLevels.Parse("""[{"Nuclide":"Lu-177","Restricted":2000,"Unrestricted":200}]""");
        Assert.Equal(200, NmActionLevels.For(own, "Lu-177", false));
        Assert.Equal(shipped, NmActionLevels.Parse("""[{"Nuclide":"","Restricted":-1,"Unrestricted":0}]"""));   // not sound: the defaults

        var points = NmSurveys.ParsePoints("Sink: 1650\n\n Bench : 30 : 500 ", out var problem);
        Assert.Null(problem);
        Assert.Equal(new SurveyPoint("Bench", 30, 500), points[1]);
        Assert.Empty(NmSurveys.ParsePoints("Sink 1650", out problem));
        Assert.Contains("place: reading", problem);
        Assert.Equal("Sink: 1650" + Environment.NewLine + "Bench: 30: 500", NmSurveys.PointsText(points));
        Assert.NotNull(NmSurveys.Problem(NmSurveys.Wipe, DateTime.Today, 1.5, points));   // efficiency over 1
    }

    [Fact]
    public void Decay_in_storage_plans_ten_half_lives_and_releases_only_at_background()
    {
        // Tc-99m 6.0067 h × 10 = 60.07 h: 2.5 days, rounded up to the third day.
        Assert.Equal(new DateTime(2026, 3, 4), DecayInStorage.HoldUntil(new DateTime(2026, 3, 1), 6.0067, 10));
        Assert.Equal(1.0 / 1024, DecayInStorage.FractionLeft(10), 12);
        Assert.True(DecayInStorage.AtBackground(0.05, 0.05));
        Assert.False(DecayInStorage.AtBackground(0.05, 0.06));
        var item = new DecayItem(1, 1, "Bag 7", "I-131", new DateTime(2026, 1, 1), 10, null, null, null, null, "µSv/h", null, null, false, null);
        const double i131 = 8.0252 * 24;
        Assert.Equal(DecayState.Holding, DecayInStorage.State(item, i131, new DateTime(2026, 3, 1)));        // 80.3 days, rounded up to 81: until 23 March
        Assert.Equal(DecayState.ReadyToSurvey, DecayInStorage.State(item, i131, new DateTime(2026, 3, 23)));
        Assert.Equal(DecayState.AboveBackground, DecayInStorage.State(item with { SurveyDate = DateTime.Today, Background = 0.1, Surface = 0.3 }, i131, DateTime.Today));
        Assert.Equal(DecayState.Releasable, DecayInStorage.State(item with { SurveyDate = DateTime.Today, Background = 0.1, Surface = 0.1 }, null, DateTime.Today));
        Assert.Equal(DecayState.Disposed, DecayInStorage.State(item with { DisposedDate = DateTime.Today }, i131, DateTime.Today));
        Assert.Equal(120, DecayInStorage.MaxHalfLifeDays);                                                  // 10 CFR 35.92(a)
        Assert.Contains("120-day", DecayInStorage.Problem("Bag 8", "Xx-999", new DateTime(2026, 1, 1), 10));   // an unknown half-life can't pass the rule
        Assert.Null(DecayInStorage.Problem("Bag 8", "I-131", new DateTime(2026, 1, 1), 10));
    }

    private static RadiationIncident Incident(string rule, DateTime discovered, DateTime? notified = null, DateTime? sent = null) =>
        new(1, 1, null, "INC-2026-001", "High skin dose", discovered.Date, discovered, "Long case", null, null, null, null, rule, null, null, null,
            notified, sent, new HashSet<string>(), null, null, null, null, null);

    [Fact]
    public void The_incident_clock_counts_from_discovery_by_the_rule()
    {
        var found = new DateTime(2026, 12, 17, 15, 30, 0);   // a Thursday afternoon
        var medical = RadiationIncidents.Deadlines(Incident("nrc-35.3045", found));
        Assert.Equal(new DateTime(2026, 12, 18, 23, 59, 0), medical[0].Due);   // the next calendar day (10 CFR 35.3045)
        Assert.Equal(new DateTime(2026, 12, 17).AddDays(15), medical[1].Due);  // written report within 15 days
        var over = RadiationIncidents.Deadlines(Incident("nrc-20.2202-b", found));
        Assert.Equal(found.AddHours(24), over[0].Due);                         // 20.2202(b): 24 hours
        Assert.Equal(found.Date.AddDays(30), over[1].Due);                     // 20.2203(a): 30 days after learning of it
        Assert.Equal(found, RadiationIncidents.Deadlines(Incident("nrc-20.2202-a", found))[0].Due);   // 20.2202(a): immediately
        var lost = RadiationIncidents.Deadlines(Incident("nrc-20.2201-a1i", found, notified: new DateTime(2026, 12, 18)));
        Assert.Equal(found, lost[0].Due);                                      // 20.2201(a)(1)(i): immediately
        Assert.Equal(new DateTime(2027, 1, 17), lost[1].Due);                  // 20.2201(b): 30 days after the telephone report of 18 December
        var missing = RadiationIncidents.Deadlines(Incident("nrc-20.2201-a1ii", found));
        Assert.Equal(found.AddDays(30), missing[0].Due);                       // 20.2201(a)(1)(ii): within 30 days
        Assert.Equal(found.Date.AddDays(60), missing[1].Due);                  // not yet told: 30 days after the notice is due
        var event4 = RadiationIncidents.Deadlines(Incident("nrc-30.50-a", found));
        Assert.Equal(found.AddHours(4), event4[0].Due);                        // 30.50(a): 4 hours
        Assert.Equal(found.Date.AddDays(30), event4[1].Due);                   // 30.50(c)(2): 30 days from the initial report (due the same day)
        Assert.Equal(found.AddHours(24), RadiationIncidents.Deadlines(Incident("nrc-30.50-b", found))[0].Due);   // 30.50(b): 24 hours
        var sentinel = Assert.Single(RadiationIncidents.Deadlines(Incident("tjc-sentinel", found)));
        Assert.Equal(new DateTime(2027, 2, 18), sentinel.Due);                // 45 working days, weekends skipped
        Assert.Empty(RadiationIncidents.Deadlines(Incident(RadiationIncidents.NoRuleKey, found)));
        var custom = Incident(RadiationIncidents.CustomKey, found) with { CustomCitation = "State 18 AAC 85", CustomNoticeHours = 48, CustomReportDays = 30 };
        Assert.Equal(found.AddHours(48), RadiationIncidents.Deadlines(custom)[0].Due);
        Assert.Contains("18 AAC 85", RadiationIncidents.Deadlines(custom)[0].What);
        var notified = Incident("nrc-35.3045", found, notified: found.Date);
        Assert.Equal(medical[1].Due, RadiationIncidents.NextDue(notified)!.Due);  // the notice is done: the report is next
        Assert.Equal("1 d 2 h", RadiationIncidents.Countdown(found.AddHours(26), found));
        Assert.Equal("3 h late", RadiationIncidents.Countdown(found, found.AddHours(3)));
        Assert.Equal(new DateTime(2026, 12, 21), RadiationIncidents.AddBusinessDays(new DateTime(2026, 12, 18), 1));   // Friday + 1 = Monday
        Assert.NotNull(RadiationIncidents.Problem("x", "High skin dose", found.Date, found.Date.AddDays(-1), "none", null, null));   // found before it happened
        Assert.NotNull(RadiationIncidents.Problem("x", "High skin dose", found.Date, found, RadiationIncidents.CustomKey, null, null));   // a state rule needs its clock
    }

    [Fact]
    public void Technique_chart_doses_use_the_inverse_square_law_and_fill_sizes_doubles_mas_per_4_cm()
    {
        OutputPoint[] outputs = [new(70, 0.040), new(90, 0.070)];
        // Log–log between the points: exponent ln(1.75)/ln(90/70) = 2.2268; at 80 kV 0.040 × (80/70)^2.2268 = 0.053851 mGy/mAs.
        Assert.Equal(0.053851, TechniqueCharts.OutputAt(outputs, 80)!.Value, 6);
        Assert.Equal(0.040 * Math.Pow(80.0 / 70, 2), TechniqueCharts.OutputAt([new(70, 0.040)], 80)!.Value, 9);   // one point: ∝ kV²
        // 0.070 mGy/mAs at 100 cm, 10 mAs, SID 120 cm, 20 cm thick: skin at 100 cm, ESAK = 0.70 mGy.
        Assert.Equal(0.70, TechniqueCharts.Esak(outputs, 100, 90, 10, 120, 20)!.Value, 9);
        Assert.Null(TechniqueCharts.Esak([], 100, 90, 10, 120, 20));

        var chart = new TechniqueChart(1, 1, "Room 2", null, outputs, 100, 1.35,
            [new TechniqueRow("Chest PA", "Medium", 23, 90, 2, 180, true, 90, 4)], null, null);
        var result = TechniqueCharts.Evaluate(chart).Single();
        Assert.Equal(0.070 * 2 * Math.Pow(100.0 / 157, 2) * 1.35, result.EsdMgy!.Value, 9);
        Assert.Equal(0.4, result.GuidanceMgy);                                      // IAEA SS 115 chest PA
        Assert.Contains(result.Flags, f => f.StartsWith("Posted chart gives +100 %", StringComparison.Ordinal));   // posted 4 mAs is twice the chart
        var masOnly = TechniqueCharts.Evaluate(chart with { Rows = [chart.Rows[0] with { PostedKv = null }] }).Single();
        Assert.Contains(masOnly.Flags, f => f.StartsWith("Posted chart gives +100 %", StringComparison.Ordinal));  // only mAs posted: the row's kV with it

        var filled = TechniqueCharts.FillSizes(chart.Rows);
        Assert.Equal(["Small", "Medium", "Large"], filled.Select(r => r.Size));
        Assert.Equal(1, filled[0].Mas);                                             // 4 cm less: half the mAs
        Assert.Equal(4, filled[2].Mas);
        Assert.Equal(27, filled[2].ThicknessCm);
        Assert.Equal(3, TechniqueCharts.FillSizes(filled).Count);                   // filled once only

        var rows = TechniqueCharts.ParseRows("Chest PA | Medium | 23 | 90 | 2 | 180 | grid | 90 | 4\nHand PA | small |  | 55 | 1.6 | 100 | no grid", out var problem);
        Assert.Null(problem);
        Assert.Equal(chart.Rows[0], rows[0]);
        Assert.Equal(new TechniqueRow("Hand PA", "Small", null, 55, 1.6, 100, false), rows[1]);
        Assert.Equal(rows, TechniqueCharts.ParseRows(TechniqueCharts.RowsText(rows), out _));
        Assert.Empty(TechniqueCharts.ParseRows("Chest | Huge | 23 | 90 | 2 | 180", out problem));
        Assert.NotNull(problem);
        Assert.Equal([new OutputPoint(70, 0.04), new OutputPoint(90, 0.07)], TechniqueCharts.ParseOutputs("90 kV: 0.07 mGy/mAs; 70: 0.04", out _));
    }

    private static ScatterMap Map(string source, IReadOnlyList<ScatterPoint> points, string? distribution = null, double? perWeek = null) =>
        new(1, 1, "Cath lab", source, 6, 6, 3, 3, distribution, perWeek, "µGy/h", points, [new StaffPosition("Operator", 3, 2)], null, null);

    [Fact]
    public void Scatter_falls_with_distance_squared_from_the_patient_and_keeps_the_readings_direction()
    {
        var model = Map(ScatterMaps.Model, [], "Cardiac Angiography");
        var atOne = ScatterMaps.ModelAt1M("Cardiac Angiography")!.Value;
        Assert.True(atOne > 0);
        Assert.Equal(atOne, ScatterMaps.ValueAt(model, 4, 3)!.Value, 9);
        Assert.Equal(atOne / 4, ScatterMaps.ValueAt(model, 5, 3)!.Value, 9);       // 2 m: a quarter
        Assert.Equal(atOne / (0.3 * 0.3), ScatterMaps.ValueAt(model, 3, 3)!.Value, 9);   // never nearer than 0.3 m
        Assert.Null(ScatterMaps.ValueAt(Map(ScatterMaps.Model, []), 4, 3));

        // One reading: 100 at 1 m gives 25 at 2 m in any direction.
        var one = Map(ScatterMaps.Measured, [new ScatterPoint("A", 4, 3, 100)]);
        Assert.Equal(25, ScatterMaps.ValueAt(one, 3, 5)!.Value, 9);
        // Two readings at 1 m, 400 east and 100 west: the geometric mean is 200, and each direction keeps its own reading.
        var two = Map(ScatterMaps.Measured, [new ScatterPoint("E", 4, 3, 400), new ScatterPoint("W", 2, 3, 100)]);
        Assert.Equal(400, ScatterMaps.ValueAt(two, 4, 3)!.Value, 0);
        Assert.Equal(100, ScatterMaps.ValueAt(two, 2, 3)!.Value, 0);
        Assert.Equal(100, ScatterMaps.ValueAt(two, 5, 3)!.Value, 0);               // east at 2 m: 400 ÷ 4
        var north = ScatterMaps.ValueAt(two, 3, 2)!.Value;
        Assert.InRange(north, 150, 250);                                           // half way round: near the mean

        var levels = ScatterMaps.Levels(model);
        Assert.InRange(levels.Count, 1, 5);
        Assert.True(levels.SequenceEqual(levels.OrderByDescending(l => l)));
        Assert.Equal(0, ScatterMaps.Band(levels, levels[0] * 2));
        Assert.Equal(levels.Count, ScatterMaps.Band(levels, levels[^1] / 2));
        var closet = model with { RoomWidth = 0.6, RoomLength = 0.6, CentreX = 0.3, CentreY = 0.3 };   // every corner nearer than 0.5 m
        Assert.NotEmpty(ScatterMaps.Levels(closet));
        // NCRP 147 Table 4.7: leakage + forward/backscatter over leakage + side-scatter is above 1 (about 1.4 for radiographic rooms).
        Assert.InRange(ScatterMaps.ForwardBackscatterRatio("Rad Room (all barriers)") ?? ScatterMaps.ForwardBackscatterRatio("Cardiac Angiography")!.Value, 1.1, 2.0);
        Assert.Null(ScatterMaps.ForwardBackscatterRatio("Nothing"));
        var staff = Assert.Single(ScatterMaps.StaffValues(model));
        Assert.Equal(1, staff.Distance, 9);
        Assert.NotNull(Olympus_2.Services.ScatterMapPicture.Png(model));
        Assert.Null(Olympus_2.Services.ScatterMapPicture.Png(Map(ScatterMaps.Measured, [])));

        Assert.Equal([new ScatterPoint("Head", 1.5, 2, 30)], ScatterMaps.ParsePoints("Head: 1.5, 2: 30", out var problem));
        Assert.Null(problem);
        Assert.Empty(ScatterMaps.ParseStaff("Operator 2, 3", out problem));
        Assert.NotNull(problem);
        Assert.NotNull(ScatterMaps.Problem("Lab", ScatterMaps.Measured, 6, 6, 7, 3, null, [], []));   // the patient outside the room
    }

    [Fact]
    public void An_implant_is_compared_with_each_magnet_and_never_cleared_without_the_models_data()
    {
        var check = new MrImplantCheck(1, 1, "Pacing system", "Acme", "X1", "1.5; 3", 10, 2, null, 2.8, MrImplantChecks.NormalMode, MrImplantChecks.ClosedBore,
            null, null, DateTime.Today, null, null);
        Assert.Equal([1.5, 3], check.Teslas);
        Assert.Equal([1.5, 3], MrImplantChecks.ParseFields("1.5 T or 3 tesla"));
        var ok = MrImplantChecks.Compare(check, new MagnetFacts(1, "MR 1", "Aera", 1.5, 8, "Cylindrical"));
        Assert.Equal(ConditionResult.Ok, ok.Overall);
        var steep = MrImplantChecks.Compare(check, new MagnetFacts(2, "MR 2", "Skyra", 3, 20, "Cylindrical"));
        Assert.Equal(ConditionResult.Check, steep.Overall);                       // the magnet's maximum is above the limit: check the map
        var wrong = MrImplantChecks.Compare(check, new MagnetFacts(3, "MR 3", "Open", 0.35, null, "Open"));
        Assert.Equal(ConditionResult.No, wrong.Overall);
        var unknown = MrImplantChecks.Compare(check, new MagnetFacts(4, "MR 4", null, null, null, null));
        Assert.Equal(ConditionResult.Check, unknown.Overall);                     // missing data is never Ok
        var noGradient = MrImplantChecks.Compare(check with { MaxSfgTPerM = null }, new MagnetFacts(1, "MR 1", "Aera", 1.5, 8, "Cylindrical"));
        Assert.Equal(ConditionResult.Check, noGradient.Overall);                  // the label's gradient not typed: not compared, so never Ok
        var anyBore = MrImplantChecks.Compare(check with { BoreType = MrImplantChecks.AnyBore }, new MagnetFacts(3, "MR 3", "Open", 1.5, 8, "Open"));
        Assert.Equal(ConditionResult.Check, anyBore.Overall);                     // magnet type not stated on the label vs an open magnet: check
        Assert.Equal(7.2, MrImplantChecks.ToTeslaPerMetre(720, MrImplantChecks.GaussPerCm)!.Value, 9);   // 1 T/m = 100 G/cm
        Assert.Equal(20, MrImplantChecks.ToTeslaPerMetre(20, MrImplantChecks.TeslaPerMetre));
        Assert.Contains("G/cm", MrImplantChecks.Problem("Pacing system", "1.5", 720, null, null, null));   // 720 "T/m" is a G/cm value
        Assert.Equal([1.5, 3], MrImplantChecks.ParseFields("1,5 T; 3 T"));      // a decimal comma
        Assert.Equal("10 T/m (1000 G/cm)", MrImplantChecks.Sfg(10));
        var settings = MrImplantChecks.ScanSettings(check);
        Assert.Contains(settings, s => s.Contains("Normal Operating Mode", StringComparison.Ordinal));
        Assert.Contains(settings, s => s.Contains("B1+rms", StringComparison.Ordinal));
    }
}
