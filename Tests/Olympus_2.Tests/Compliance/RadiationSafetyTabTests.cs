using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dashboard;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Models.RadiationSafety;
using Olympus_2.Tests.FloorMaps;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Compliance;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.Compliance;

/// <summary>
/// The Radiation Safety tab of the Compliance page (B3 G4) through its view models: each part adds a line, opens it with its results, keeps the rules of
/// its record (an incident closes only when done, waste goes only at background), refuses a client and a trainee, and the floor map's MR layer.
/// </summary>
public class RadiationSafetyTabTests
{
    private static void Set(ComplianceTabViewModel tab, string label, string? text) => tab.Fields.Single(f => f.Label == label).Text = text;

    private static void SetDate(ComplianceTabViewModel tab, string label, DateTime? date) => tab.Fields.Single(f => f.Label == label).Date = date;

    private static T Part<T>(ComplianceViewModel page) where T : ComplianceTabViewModel =>
        page.Tabs.OfType<RadiationSafetyTabViewModel>().Single().Parts.OfType<T>().Single();

    private static void Press(CompliancePanel panel, string label) =>
        (panel.Lines.Select(l => l.Action).OfType<ComplianceAction>().Concat(panel.Buttons).First(a => a.Label == label)).Command.Execute(null);

    private static int AddUnit(int siteId, string modality, string serial, int? model = null)
    {
        EquipmentManager.AddUnit(new Units { SiteID = siteId, Modality = modality, Make = "Acme", Model = serial, SerialNumber = serial, Room = "2", ReferenceModelID = model });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial).id!.Value;
    }

    [AvaloniaFact]
    public void An_incident_is_logged_with_its_clock_steps_and_letter_and_the_RSO_closes_it_only_when_done()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = Admin;
        var now = DateTime.Today.AddHours(9);
        var page = new ComplianceViewModel();
        var tab = page.Tabs.OfType<RadiationSafetyTabViewModel>().Single();
        Assert.Equal(6, tab.Parts.Count);
        page.Show("Incidents");
        Assert.Equal(page.Tabs.IndexOf(tab), page.SelectedTabIndex);
        Assert.Equal(0, tab.SelectedPartIndex);

        var incidents = new IncidentsTabViewModel(() => now);
        incidents.Reload();
        Assert.True(incidents.HasNoRows);
        Set(incidents, "Site", "Test Hospital");
        Set(incidents, "Kind of event", "High skin dose");
        Set(incidents, "What happened", "Long embolisation case");
        SetDate(incidents, "Day of the event", DateTime.Today);
        SetDate(incidents, "Day discovered", DateTime.Today);
        Set(incidents, "Time discovered", "08:00");
        Set(incidents, "Reporting rule", "The Joint Commission sentinel event");
        Set(incidents, "Unit", incidents.Fields.Single(f => f.Label == "Unit").Choices.Single(c => c != IncidentsTabViewModel.NoUnit));
        incidents.SaveCommand.Execute(null);
        Assert.Null(incidents.ErrorMessage);
        var row = Assert.Single(incidents.Rows);
        Assert.Matches($@"^INC-{DateTime.Today.Year}-001-[0-9A-Z]{{4}}: ", row.Title);   // the installation's suffix keeps offline numbers apart
        Assert.Equal(row.Id, incidents.Editing?.Id);                                   // it stays open with its panel
        var panel = incidents.Panel!;
        Assert.Contains(panel.Lines, l => l.Title.StartsWith("Analysis and action plan", StringComparison.Ordinal));
        var incident = RadiationIncidents.Get(row.Id)!;
        Assert.Equal(unit.id, incident.UnitId);
        Assert.Contains(RegulatoryClock.Read([], new Dictionary<int, string>(), DateTime.Today), d => d.Source == RegulatorySource.Incident);

        Press(panel, "Close as RSO");
        Assert.Contains("Finish the step", incidents.ErrorMessage);                   // steps first
        foreach (var step in RadiationIncidents.Steps.Where(s => s.Key != "rso")) RadiationIncidents.SetStep(row.Id, step.Key, true);
        incidents.EditCommand.Execute(incidents.Rows.Single());
        Press(incidents.Panel!, "Close as RSO");
        Assert.Contains("Record the analysis", incidents.ErrorMessage);              // then the deadline
        Press(incidents.Panel!, "Report Sent Today");
        Set(incidents, "RSO who closes it", "Rita Soto");
        Press(incidents.Panel!, "Close as RSO");
        Assert.Null(incidents.ErrorMessage);
        Assert.Equal("Closed", incidents.Rows.Single().Status);
        Assert.Empty(RadiationIncidents.ClockDeadlines(DateTime.Today));
        Assert.Throws<InvalidOperationException>(() => RadiationIncidents.SetStep(row.Id, "facts", false));   // a closed incident stays as it is
        Assert.Throws<InvalidOperationException>(() => RadiationIncidents.MarkNotified(row.Id, DateTime.Today));
        Assert.Throws<InvalidOperationException>(() => RadiationIncidents.MarkReportSent(row.Id, null));
        var closed = RadiationIncidents.Get(row.Id)!;
        Assert.Throws<InvalidOperationException>(() => RadiationIncidents.Save(row.Id, closed.SiteId, null, closed.Kind, closed.EventDate, closed.DiscoveredAt, "Changed",
            null, null, null, null, closed.RuleKey, null, null, null, null, null));
        Assert.Throws<InvalidOperationException>(() => RadiationIncidents.Delete(row.Id));   // kept, even by an administrator
        Assert.Equal(now.AddHours(-1), closed.DiscoveredAt);                           // 08:00 read back as the same local moment

        var letter = IncidentsTabViewModel.Letter(RadiationIncidents.Get(row.Id)!, "Test Hospital", "Alaska Radiological Health");
        Assert.Equal("Alaska Radiological Health", letter.To);
        Assert.Contains("TJC Sentinel Event Policy", letter.Body);
        Assert.Contains("No patient is named", letter.Body);
        Assert.Contains(AuditTrail.For(RadiationIncidents.Entity, row.Id.ToString()), e => e.Action == AuditTrail.Created);

        GlobalConfig.currentUser = Account("pat", "Pat", "Physicist");
        Assert.Throws<UnauthorizedAccessException>(() => RadiationIncidents.Delete(row.Id));   // evidence: an administrator only
        Assert.Throws<UnauthorizedAccessException>(() => RadiationIncidents.Reopen(row.Id));   // so is a reopen
        incidents.Reload();
        Assert.Empty(incidents.Rows.Single().Buttons);                                  // no Reopen offered to a physicist
        foreach (var other in new[] { Account("tina", "Tina", "Trainee", AccessLevels.Trainee), Account("cleo", "Cleo", "Client", AccessLevels.Client) })
        {
            GlobalConfig.currentUser = other;
            Assert.Throws<UnauthorizedAccessException>(() => RadiationIncidents.ForSites(null));
            Assert.Empty(RadiationIncidents.ClockDeadlines(DateTime.Today));
        }

        GlobalConfig.currentUser = Admin;
        RadiationIncidents.Reopen(row.Id);
        Assert.False(RadiationIncidents.Get(row.Id)!.IsClosed);
        Assert.Contains("radiation safety record", EquipmentManager.SiteDeleteRefusal(site.SiteID!.Value));
        Assert.Contains("radiation safety record", EquipmentManager.UnitDeleteRefusal(unit.id!.Value));
    }

    [AvaloniaFact]
    public void Deleting_a_dose_report_unlinks_an_open_incident_and_is_refused_for_a_closed_one()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        GlobalConfig.currentUser = Admin;
        var first = DoseReports.Save(new DoseReport { SiteId = siteId, PatientMrn = "MRN-1" });
        var second = DoseReports.Save(new DoseReport { SiteId = siteId, PatientMrn = "MRN-2" });
        int Log(int report) => RadiationIncidents.Save(0, siteId, null, "High skin dose", DateTime.Today, DateTime.Today, "Long case", null, null, "2 Gy", report,
            RadiationIncidents.NoRuleKey, null, null, null, null, null);
        var open = Log(first);
        var done = Log(second);
        foreach (var step in RadiationIncidents.Steps) RadiationIncidents.SetStep(done, step.Key, true);
        RadiationIncidents.Close(done, DateTime.Today, "Rita Soto");

        DoseReports.Delete(first);
        Assert.Null(RadiationIncidents.Get(open)!.DoseReportId);                       // unlinked in the same transaction
        Assert.Throws<InvalidOperationException>(() => DoseReports.Delete(second));    // the closed incident relies on it
        Assert.Equal(second, RadiationIncidents.Get(done)!.DoseReportId);
        Assert.NotNull(DoseReports.Get(second));
    }

    [AvaloniaFact]
    public void A_wipe_test_takes_the_suggested_level_and_waste_is_disposed_of_only_after_a_survey_at_background()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit();
        GlobalConfig.currentUser = Admin;
        var surveys = new NmSurveysTabViewModel();
        surveys.Reload();
        Set(surveys, "Site", "Test Hospital");
        Set(surveys, "Kind", NmSurveysTabViewModel.WipeText);
        SetDate(surveys, "Survey date", DateTime.Today);
        Set(surveys, "Nuclide", "Tc-99m");
        Set(surveys, "Area type", NmSurveysTabViewModel.Unrestricted);
        Set(surveys, "Background", "40");
        Set(surveys, "Counter efficiency", "0.5");
        Set(surveys, "Points", "Waiting room chair: 1100\nDesk: 60");
        surveys.SaveCommand.Execute(null);
        Assert.Null(surveys.ErrorMessage);
        var saved = NmSurveys.ForSites(null).Single();
        Assert.Equal(2_000, saved.ActionLevel);                                         // Tc-99m unrestricted: 20,000 ÷ 10
        Assert.Equal("1 over", surveys.Rows.Single().Status);                          // (1100 − 40) ÷ 0.5 = 2120
        Assert.Contains(surveys.Panel!.Lines, l => l.Status == "Over");
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(Olympus_2.Services.SafetySheet.GeneratePdf(NmSurveysTabViewModel.Sheet(saved, "Test Hospital"),
            PracticeBrandManager.LoadLetterhead()), 0, 4));

        var decay = new DecayTabViewModel(() => DateTime.Today);
        decay.Reload();
        Set(decay, "Site", "Test Hospital");
        Set(decay, "Container", "Bag 7");
        Set(decay, "Nuclide", "I-131");
        SetDate(decay, "Sealed", DateTime.Today.AddDays(-100));
        decay.SaveCommand.Execute(null);
        Assert.Null(decay.ErrorMessage);
        Assert.Equal("Survey due", decay.Rows.Single().Status);                        // 10 × 8.02 days have passed
        SetDate(decay, "Release survey date", DateTime.Today);
        Set(decay, "Survey meter", "Ludlum 14C #123");
        Set(decay, "Background reading", "0.10");
        Set(decay, "Surface reading", "0.30");
        decay.SaveCommand.Execute(null);
        Assert.Equal("Above background", decay.Rows.Single().Status);
        Assert.Empty(decay.Rows.Single().Buttons);                                     // no Dispose above background
        var id = decay.Rows.Single().Id;
        Assert.Throws<InvalidOperationException>(() => DecayInStorage.Dispose(id, DateTime.Today, true));
        Set(decay, "Surface reading", "0.10");
        decay.SaveCommand.Execute(null);
        Assert.Equal("At background", decay.Rows.Single().Status);
        Assert.Throws<InvalidOperationException>(() => DecayInStorage.Dispose(id, DateTime.Today, false));   // labels first
        decay.Rows.Single().Buttons.Single().Command.Execute(null);
        Assert.StartsWith("Disposed", decay.Rows.Single().Status);
        Assert.True(DecayInStorage.Get(id)!.LabelsRemoved);

        Assert.Contains("120 days", DecayInStorage.Problem("Source", "Co-57", DateTime.Today, 10));   // 271.8 days: not for decay-in-storage
        Assert.Throws<InvalidOperationException>(() => DecayInStorage.Save(id, DecayInStorage.Get(id)!.SiteId, "Bag 7b", "I-131", DateTime.Today.AddDays(-100), 10, null));
        Assert.Throws<InvalidOperationException>(() => DecayInStorage.Delete(id));     // the 35.2092 disposal record is kept
        var early = DecayInStorage.Save(0, DecayInStorage.Get(id)!.SiteId, "Bag 8", "Tc-99m", DateTime.Today.AddDays(-5), 10, null);
        Assert.Throws<ArgumentException>(() => DecayInStorage.Survey(early, DateTime.Today.AddDays(-6), "Ludlum", 0.1, 0.1, null, null));   // before it was sealed
        DecayInStorage.Survey(early, DateTime.Today.AddDays(-1), "Ludlum", 0.1, 0.1, null, null);
        Assert.Throws<ArgumentException>(() => DecayInStorage.Dispose(early, DateTime.Today.AddDays(-2), true));   // before the survey
        Assert.Throws<ArgumentException>(() => DecayInStorage.Save(early, DecayInStorage.Get(id)!.SiteId, "Bag 8", "Tc-99m", DateTime.Today, 10, null));   // sealed after the survey
        Assert.DoesNotContain("Co-57", decay.Fields.Single(f => f.Label == "Nuclide").Choices);
    }

    [AvaloniaFact]
    public void An_implant_is_compared_with_the_sites_magnets_from_their_reference_models()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = Admin;
        var model = ReferenceDataManager.AddReferenceModel(new ReferenceModel
        {
            Modality = ModalityGroup.MRI, Make = "Siemens", Model = "Aera",
            Values = new(StringComparer.OrdinalIgnoreCase) { ["fieldStrength"] = "1.5", ["maxSfg"] = "20", ["geometry"] = "Cylindrical" }
        });
        AddUnit(site.SiteID!.Value, Modalities.MRI, "MR-1", model);
        var tab = new MrImplantsTabViewModel();
        tab.Reload();
        Set(tab, "Site", "Test Hospital");
        Set(tab, "Implant", "Cochlear implant");
        Set(tab, "Static field strengths", "1.5");
        Set(tab, "Maximum spatial field gradient", "30");
        tab.SaveCommand.Execute(null);
        Assert.Null(tab.ErrorMessage);
        Assert.Equal("1 of 1 within", tab.Rows.Single().Status);
        Assert.Contains(tab.Panel!.Lines, l => l.Title.Contains("Static field", StringComparison.Ordinal) && l.Status == "Ok");
        Set(tab, "Maximum spatial field gradient", "10");
        tab.SaveCommand.Execute(null);
        Assert.Equal("Check", tab.Rows.Single().Status);                              // the magnet reaches 20 T/m somewhere
        var check = MrImplantChecks.ForSites(null).Single();
        var pdf = Olympus_2.Services.SafetySheet.GeneratePdf(MrImplantsTabViewModel.Sheet(check, MrImplantChecks.MagnetsAt(site.SiteID.Value)
            .Select(m => MrImplantChecks.Compare(check, m)).ToList(), "Test Hospital"), PracticeBrandManager.LoadLetterhead());
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [AvaloniaFact]
    public void A_technique_chart_fills_its_sizes_and_a_scatter_map_shows_the_staff_values_and_its_picture()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = Admin;
        var charts = new TechniqueChartsTabViewModel();
        charts.Reload();
        Set(charts, "Unit", charts.Fields.Single(f => f.Label == "Unit").Choices.Single());
        Set(charts, "Title", "Room 3 table");
        Set(charts, "Measured output", "80: 0.058; 100: 0.09");
        Set(charts, "Rows", "Abdomen AP | Medium | 22 | 80 | 20 | 100 | grid | 80 | 40");
        charts.SaveCommand.Execute(null);
        Assert.Null(charts.ErrorMessage);
        var line = charts.Panel!.Lines.Single(l => l.Title.StartsWith("Abdomen AP", StringComparison.Ordinal));
        Assert.Contains("Posted chart gives +100 %", line.Status);
        charts.Rows.Single().Buttons.Single(b => b.Label == "Fill Sizes").Command.Execute(null);
        Assert.Equal(3, TechniqueCharts.ForSites(null).Single().Chart.Rows.Count);
        Assert.Contains("3 rows", charts.Rows.Single().Detail);
        charts.Rows.Single().Buttons.Single(b => b.Label == "Fill Sizes").Command.Execute(null);
        Assert.Contains("Nothing to fill", charts.ErrorMessage);

        var fluoro = AddUnit(site.SiteID!.Value, Modalities.FluoroCathLab, "CATH-1");
        var maps = new ScatterMapsTabViewModel();
        maps.Reload();
        Assert.Equal(2, maps.Fields.Single(f => f.Label == "Unit").Choices.Count);   // the room and the cath lab; no MR or CT
        Set(maps, "Unit", maps.Fields.Single(f => f.Label == "Unit").Choices.Single(c => c.Contains("CATH-1", StringComparison.Ordinal)));
        Set(maps, "Title", "Cath lab 1");
        Set(maps, "Source", ScatterMapsTabViewModel.ModelText);
        Set(maps, "Room width (m)", "6");
        Set(maps, "Room length (m)", "7");
        Set(maps, "Patient position (m)", "3, 3.5");
        Set(maps, "Workload distribution", "Cardiac Angiography");
        Set(maps, "Patients per week", "20");
        Set(maps, "Staff positions", "Operator: 3, 2.5\nNurse: 5, 3.5");
        maps.SaveCommand.Execute(null);
        Assert.Null(maps.ErrorMessage);
        var panel = maps.Panel!;
        Assert.True(panel.HasPicture);
        var at1m = ScatterMaps.ModelAt1M("Cardiac Angiography")!.Value;
        var op = panel.Lines.Single(l => l.Title == "Operator");
        Assert.Contains($"{at1m * 20 / 1000:0.##} mGy per week", op.Detail);          // 1 m from the patient
        var map = ScatterMaps.ForSites(null).Single().Map;
        Assert.Equal(fluoro, map.UnitId);
        var poster = Olympus_2.Services.SafetySheet.GeneratePdf(ScatterMapsTabViewModel.Sheet(map, "Cath lab", Olympus_2.Services.ScatterMapPicture.Png(map)),
            PracticeBrandManager.LoadLetterhead());
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(poster, 0, 4));
    }

    [AvaloniaFact]
    public void The_floor_maps_MR_layer_draws_the_5_gauss_line_turns_the_bore_and_paints_zones()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        GlobalConfig.currentUser = Admin;
        var model = ReferenceDataManager.AddReferenceModel(new ReferenceModel
        {
            Modality = ModalityGroup.MRI, Make = "Siemens", Model = "Aera",
            Values = new(StringComparer.OrdinalIgnoreCase) { ["fringeField"] = "2.5", ["fringeAxial"] = "4", ["fringeContour"] = "0.5 mT (5 G)" }
        });
        var magnet = AddUnit(siteId, Modalities.MRI, "MR-1", model);
        var bare = AddUnit(siteId, Modalities.MRI, "MR-2");
        var floor = FloorMapManagerTests.AddFloor(siteId);
        FloorMapManager.SaveScale(floor, 0.1);                                        // 200 × 120 px is 20 m × 12 m
        FloorMapManager.PlaceMarker(magnet, floor, new MapPoint(0.5, 0.5));
        FloorMapManager.PlaceMarker(bare, floor, new MapPoint(0.1, 0.9));
        MapUnit Unit(int id) => new(id, $"Unit {id}", Modalities.MRI, "2", null, $"SN-{id}", PinTone.Success, "Ok", "Next due", 0, false);
        var vm = new FloorMapsViewModel(siteId, "Test Hospital", [Unit(magnet), Unit(bare)], canEdit: true, _ => { }, (_, _, _) => { });

        Assert.False(vm.ShowsMrSafety);                                               // off until asked for
        Assert.Empty(vm.MrOverlays(vm.Floor!));
        vm.ShowsMrSafety = true;
        var line = Assert.Single(vm.MrOverlays(vm.Floor!));
        Assert.Equal("5 G line (0.5 mT)", line.Label);
        Assert.Equal(0.5 + 4 / 0.1 / 200, line.Points[0].X, 9);                       // the axial 4 m along the bore
        Assert.Contains(vm.MrNotes, n => n.Contains("reference model", StringComparison.Ordinal));   // MR-2 has none: said, not guessed

        vm.MarkerClicked(magnet);
        Assert.True(vm.CanTurnBore);
        vm.TurnBoreCommand.Execute("90");
        Assert.Equal(90, FloorMapManager.ForSite(siteId).MarkerOf(magnet)!.BoreAngle);
        Assert.Equal(0.5 + 4 / 0.1 / 120, vm.MrOverlays(vm.Floor!)[0].Points[0].Y, 9);
        vm.TurnBoreCommand.Execute("90");
        Assert.Equal(0, FloorMapManager.ForSite(siteId).MarkerOf(magnet)!.BoreAngle);   // 180° is the same axis

        vm.PaintZoneCommand.Execute("4");
        Assert.Equal(FloorMapTool.MrZone, vm.Tool);
        Assert.Equal(MrZone.Highest, vm.ZoneLevel);
        var zone = MrSafetyLayer.ZoneFrom(new MapPoint(0.1, 0.1), new MapPoint(0.3, 0.3), 3)!;
        FloorMapManager.SaveTrace(floor, vm.Floor!.Trace with { MrZones = [zone] });
        vm.Reload();
        Assert.True(vm.HasZones);
        Assert.Contains(vm.MrNotes, n => n.Contains("outside", StringComparison.OrdinalIgnoreCase));   // the line leaves Zone III/IV
        Assert.Equal(2, vm.MrOverlays(vm.Floor!).Count);
        FloorMapManager.SaveTrace(floor, vm.Floor!.Trace with { Walls = [new MapLine(0, 0, 1, 0), new MapLine(0, 0, 0, 1)] });
        vm.Reload();
        vm.UndoWallCommand.Execute(null);                                             // wall edits keep the zones in the shared drawing data
        Assert.Equal(new[] { zone }, FloorMapManager.ForSite(siteId).Map(floor)!.Trace.MrZones);
        vm.ClearTraceCommand.Execute(null);
        Assert.Empty(FloorMapManager.ForSite(siteId).Map(floor)!.Trace.Walls);
        Assert.Equal(new[] { zone }, FloorMapManager.ForSite(siteId).Map(floor)!.Trace.MrZones);
        vm.Reload();
        vm.UndoZoneCommand.Execute(null);
        Assert.False(vm.HasZones);
        Assert.Equal(new[] { zone }, FloorMapTrace.Parse(new FloorMapTrace { MrZones = [zone] }.ToJson()).MrZones);   // the zones survive JSON
        vm.ShowsMrSafety = false;
        Assert.NotEqual(FloorMapTool.MrZone, vm.Tool);
    }
}
