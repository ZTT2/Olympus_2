using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services.Dicom;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Services;

/// <summary>Item 48: dose monitoring from RDSR imports (import plan, storage, statistics, the Dosimetry page's view).</summary>
public class DoseMonitoringTests
{
    public DoseMonitoringTests() => TestEnvironment.UseInvariantNumbers();

    private static RdsrStudy Report(string uid, string? serial = "CT-12345", string? station = null, double ctdi = 10, double dlp = 480,
        string protocol = "Abd Pelvis Routine") =>
        RdsrReader.Read(SyntheticRdsr.Ct(uid, new[] { new SyntheticRdsr.Acquisition(protocol, "Abdomen and Pelvis", ctdi, dlp) },
            deviceSerial: serial, stationName: station))!;

    private static Units Unit(int id, string serial, string? room = null) => new() { id = id, SerialNumber = serial, Room = room, Make = "Siemens", Model = "Force" };

    [Fact]
    public void The_plan_matches_units_by_serial_falls_back_to_the_chosen_unit_and_skips_duplicates()
    {
        var units = new[] { Unit(1, "CT-12345"), Unit(2, "99887", room: "CT2") };
        var existing = new HashSet<string> { DoseMonitoringStudies.Hash("1.1")! };
        var reports = new[]
        {
            Report("1.1"),                                  // already stored
            Report("1.2"),                                  // unit 1 by serial
            Report("1.3", serial: null, station: "CT2"),    // unit 2 by station = room
            Report("1.3", serial: "99887"),                 // the same study twice in one import
            Report("1.4", serial: "OTHER-1"),               // no match: the chosen unit
            Report("", serial: "CT-12345"),                 // no Study Instance UID
        };

        var plan = DoseMonitoringStudies.Plan(reports, units, units[1], existing, new DateTime(2026, 12, 1), "A Physicist");

        Assert.Equal(new[] { 1, 2, 2 }, plan.ToAdd.Select(s => s.UnitId));
        Assert.Equal(2, plan.Duplicates);
        Assert.Equal(1, plan.NoStudyUid);
        Assert.Empty(plan.NoUnit);
        var stored = plan.ToAdd[0];
        Assert.Equal(DoseMonitoringStudies.Hash("1.2"), stored.StudyUidHash);
        Assert.Equal(64, stored.StudyUidHash.Length);
        Assert.Equal(DoseMonitoringStudies.Hash("ACC-1"), stored.AccessionHash);
        Assert.Equal(("Abd Pelvis Routine", "Abdomen and Pelvis", 10.0, 480.0), (stored.Protocol, stored.TargetRegion, stored.CtdivolMgy, stored.DlpMgyCm));

        var noDefault = DoseMonitoringStudies.Plan(reports, units, null, existing, DateTime.Today, null);
        Assert.Equal(new[] { "serial OTHER-1" }, noDefault.NoUnit);
        Assert.Contains("1 from a device that matches no unit here (serial OTHER-1)", noDefault.Summary(2));
        Assert.Contains("2 files not a dose report.", noDefault.Summary(2));
    }

    [Fact]
    public void An_import_stores_no_patient_values_and_a_second_import_adds_nothing()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit(serial: "CT-12345");
        var reports = new[] { Report("2.1"), Report("2.2", ctdi: 12, dlp: 500) };

        var first = DoseMonitoringStudies.Import(reports, new[] { unit }, null, "Admin");
        var second = DoseMonitoringStudies.Import(reports, new[] { unit }, null, "Admin");

        Assert.Equal(2, first.ToAdd.Count);
        Assert.Empty(second.ToAdd);
        Assert.Equal(2, second.Duplicates);
        var stored = DoseMonitoringStudies.ForUnits(new[] { unit.id!.Value });
        Assert.Equal(2, stored.Count);
        Assert.All(stored, s => Assert.Equal(new DateTime(2026, 11, 2), s.StudyDate));

        // Nothing in the table holds the patient's name, ID, the accession number or the Study Instance UID in clear.
        using var connection = db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM DoseMonitoringStudies";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            for (var i = 0; i < reader.FieldCount; i++)
            {
                var text = reader.IsDBNull(i) ? string.Empty : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture)!;
                Assert.DoesNotContain("DOE", text);
                Assert.DoesNotContain("MRN-777", text);
                Assert.DoesNotContain("ACC-1", text);
                Assert.NotEqual("2.1", text);
            }

        EquipmentManager.DeleteUnit(unit.id);
        Assert.Empty(DoseMonitoringStudies.ForUnits(new[] { unit.id!.Value }));
    }

    [Theory]
    [InlineData(50.0, 2.5)]
    [InlineData(75.0, 3.25)]
    [InlineData(0.0, 1.0)]
    [InlineData(100.0, 4.0)]
    public void Percentiles_interpolate_between_ranks(double percent, double expected) =>
        Assert.Equal(expected, DoseMonitoringStats.Percentile(new[] { 4.0, 1, 3, 2 }, percent)!.Value, 9);

    [Theory]
    [InlineData("Routine Head", null, "Head")]
    [InlineData("Brain w/o", null, "Head")]
    [InlineData("Thorax HRCT", null, "Chest")]
    [InlineData("Routine", "Abdomen and Pelvis", "Abdomen-pelvis")]
    [InlineData("Chest Abdomen Pelvis", null, null)]
    [InlineData("Cardiac", null, null)]
    public void A_protocol_finds_its_DRL_by_name_and_region(string protocol, string? region, string? exam) =>
        Assert.Equal(exam, DoseReferenceLevels.For(protocol, region)?.Exam);

    [Fact]
    public void Statistics_by_protocol_flag_medians_above_the_DRL_and_count_studies_at_a_notification_level()
    {
        DoseMonitoringStudy S(string protocol, double ctdi, double dlp, string? region = "Chest") =>
            new() { Protocol = protocol, TargetRegion = region, CtdivolMgy = ctdi, DlpMgyCm = dlp, Kind = DoseMonitoringStats.KindCt };
        var studies = new[]
        {
            S("Chest Routine", 8, 300), S("chest  routine", 10, 350), S("Chest Routine", 14, 500),
            S("Head Routine", 60, 1100, "Head"), S("Head Routine", 62, 1200, "Head"),
            S("Cardiac CTA", 30, 600, null),
        };

        var rows = DoseMonitoringStats.ByProtocol(studies, new[] { 1000.0, 2000 });

        Assert.Equal(new[] { "Chest Routine", "Head Routine", "Cardiac CTA" }, rows.Select(r => r.Protocol));
        var chest = rows[0];
        Assert.Equal((3, 10.0, 12.0, 350.0, 425.0), (chest.Count, chest.CtdivolMedian!.Value, chest.CtdivolP75!.Value, chest.DlpMedian!.Value, chest.DlpP75!.Value));
        Assert.Equal(DrlState.Within, chest.State);
        Assert.Equal("Pass", chest.StateClass);
        var head = rows[1];
        Assert.Equal(DrlState.Above, head.State);
        Assert.Equal("Above DRL (CTDIvol, DLP)", head.StateText);
        Assert.Equal(2, head.AboveNotificationLevel);
        Assert.Equal(DrlState.NoDrl, rows[2].State);

        var csv = DosimetryViewModel.MonitoringCsv(rows);
        Assert.StartsWith("Protocol,Region,Studies,", csv);
        Assert.Contains("Head Routine,Head,2,61,61.5,1150,1175,,Head,57,1011,\"Above DRL (CTDIvol, DLP)\",2", csv);
        Assert.Contains("Kanal", csv);
    }

    [AvaloniaFact]
    public async Task The_page_imports_a_folder_and_shows_the_protocols_of_the_chosen_unit()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (site, unit) = db.AddSiteAndUnit(serial: "CT-12345");
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "GE", Model = "Revolution", SerialNumber = "GE-777" });
        using var t = new TempFolder();
        SyntheticRdsr.Save(SyntheticRdsr.AbdomenPelvis("3.1", ctdivol: 20, dlp: 900), t.File("one.dcm"));
        SyntheticRdsr.Save(SyntheticRdsr.AbdomenPelvis("3.2", ctdivol: 18, dlp: 850), t.File("two.dcm"));
        SyntheticRdsr.Save(SyntheticRdsr.AbdomenPelvis("3.3", deviceSerial: "GE-777", protocol: "Head Routine"), t.File("three.dcm"));

        var page = new DosimetryViewModel();
        Assert.True(page.IsListView);   // List is the default view (DOS-07)
        page.IsMonitoring = true;
        Assert.False(page.IsLevelsView);
        Assert.False(page.IsTimelineView);
        Assert.True(page.ShowMonitoring);
        Assert.False(page.ShowReports);
        Assert.True(page.HasNoMonitoringStudies);

        await page.ImportDoseReportsAsync(t.Path);

        Assert.Equal("3 studies imported.", page.ImportResult);
        Assert.Equal(new[] { "Abd Pelvis Routine", "Head Routine" }, page.MonitoringRows.Select(r => r.Protocol));
        var abdomen = page.MonitoringRows[0];
        Assert.Equal(DrlState.Above, abdomen.State);   // median CTDIvol 19 > 16 mGy, DLP 877.5 > 781
        Assert.Contains("1 median above a DRL", page.MonitoringSummary);

        page.MonitoringUnit = page.MonitoringUnits.Single(o => o.Unit?.SerialNumber == "GE-777");
        Assert.Equal("Head Routine", page.MonitoringRows.Single().Protocol);

        await page.ImportDoseReportsAsync(t.Path);
        Assert.StartsWith("0 studies imported. 3 already imported.", page.ImportResult);

        page.IsTimelineView = true;
        Assert.False(page.IsMonitoring);
        Assert.True(page.IsTimeline);
        Assert.True(page.ShowReports);
    }
}
