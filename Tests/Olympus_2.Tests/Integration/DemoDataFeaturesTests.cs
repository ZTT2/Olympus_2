using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>Demonstration Data for the features added after the first version, and their removal.</summary>
public class DemoDataFeaturesTests : IClassFixture<DemoDataFeaturesTests.AddedDemoData>
{
    /// <summary>
    /// A database with the demonstration data added once, for the two tests that only read it. The test that removes
    /// the data keeps its own database.
    /// </summary>
    public sealed class AddedDemoData : IDisposable
    {
        private readonly TestDatabase _db;
        private readonly DemoDataResult _result;

        public AddedDemoData()
        {
            TestEnvironment.UseInvariantNumbers();
            _db = TestDatabase.Create(includeSuites: true);
            _result = AddSignedIn(_db);
            GlobalConfig.currentUser = null;
        }

        /// <summary>Points the current database back at the shared one (another class may have switched it) and signs in as Admin.</summary>
        public DemoDataResult Use()
        {
            GlobalConfig.dbLocation_test = _db.Path;
            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
            return _result;
        }

        public void Dispose() => _db.Dispose();
    }

    private readonly AddedDemoData _demo;

    public DemoDataFeaturesTests(AddedDemoData demo)
    {
        _demo = demo;
        TestEnvironment.UseInvariantNumbers();
    }

    private static readonly DateTime Today = new(2026, 11, 6);

    private static DemoDataResult AddSignedIn(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestingTestData.AddSite(DemoDataService.MainSite);
        TestingTestData.AddSite(DemoDataService.SecondSite);
        return DemoDataService.Add(Today, includeImages: false);
    }

    private static Units Unit(string serial) => EquipmentManager.GetUnits().First(u => u.SerialNumber == serial);

    private static int Count(string sql) => Db.Query(sql, r => r.Int(0) ?? 0).Single();

    [Fact]
    public void Demo_add_fills_equipment_signatures_follow_ups_due_dates_qc_dosimetry_contacts_and_calendar()
    {
        try
        {
            var result = _demo.Use();
            var extras = Assert.IsType<DemoDataExtras>(result.Extras);
            Assert.Contains("Also added", result.Message);

            // Test equipment: an expired, a due-soon and a retired instrument; every demo test recorded what it used, in calibration.
            Assert.Equal(13, extras.Instruments);
            var instruments = InstrumentManager.GetInstruments(includeRetired: true);
            Assert.Contains(instruments, i => !i.IsRetired && i.StateOn(Today) == CalibrationState.Expired);
            Assert.Contains(instruments, i => !i.IsRetired && i.StateOn(Today) == CalibrationState.DueSoon);
            Assert.Contains(instruments, i => i.IsRetired);
            Assert.Contains(instruments, i => i.IsCheckSource && i.Nuclide == "Cs-137");

            var demoUnits = EquipmentManager.GetUnits().Where(u => u.SerialNumber!.StartsWith(DemoDataService.SerialPrefix)).ToList();
            var sessions = demoUnits.SelectMany(u => TestManager.GetSessions(u.id!.Value)).Select(s => TestManager.GetSession(s.Id!.Value)!).ToList();
            Assert.All(sessions, s => Assert.NotEmpty(s.Instruments));
            Assert.All(sessions, s => Assert.Null(InstrumentManager.CalibrationProblem(s.Instruments, s.TestDate)));

            // Signatures: most tests signed, some latest tests left to sign.
            Assert.True(extras.SignedTests > sessions.Count / 2, result.Message);
            Assert.Contains(sessions, s => !s.IsSigned);
            Assert.Equal(extras.SignedTests, sessions.Count(s => s.IsSigned));

            // Follow-ups and retests.
            Assert.True(extras.ResolvedFollowUps > 0, result.Message);
            Assert.InRange(extras.Retests, 1, 2);
            var retest = Assert.Single(sessions.Where(s => s.RetestOfSessionId is not null).Take(1));
            Assert.Equal(TestSession.Complete, retest.Status);
            Assert.Contains(TestIssues.Get(retest.UnitId, includeResolved: true), i => i.RetestSessionId == retest.Id && !i.IsOpen);
            Assert.Contains(demoUnits.SelectMany(u => TestIssues.Get(u.id!.Value)), i => i.IsOpen && i.Responsible is not null);

            // Due dates.
            var intervals = TestSchedule.GetIntervals();
            Assert.Equal(DueState.Overdue, TestSchedule.Evaluate(Unit("DEMO-XR-103"), intervals, Today).State);
            Assert.Equal(DueState.Overdue, TestSchedule.Evaluate(Unit("DEMO-PX-903"), intervals, Today).State);
            Assert.Equal(DueState.DueSoon, TestSchedule.Evaluate(Unit("DEMO-US-601"), intervals, Today).State);
            var nm = TestSchedule.Evaluate(Unit("DEMO-NM-801"), intervals, Today);
            Assert.True(nm.IsOverride);
            Assert.Equal(6, nm.IntervalMonths);

            // Daily and weekly QC, with some missed and out-of-limit records.
            Assert.True(extras.QcChecks >= 15, result.Message);
            Assert.True(extras.QcRecords > 200, result.Message);
            var (_, missed, outOfLimit) = QualityControl.Summary(Today);
            Assert.True(missed > 0);
            Assert.True(outOfLimit + Count("SELECT COUNT(*) FROM QcRecords WHERE Status = 'Fail'") > 0);

            // Dosimetry: six reports, each worked out.
            Assert.Equal(6, extras.DoseReports);
            var reports = DoseReports.ForSites(null);
            Assert.Equal(6, reports.Count);
            Assert.All(reports, r => Assert.Contains(DoseReports.Get(r.Id!.Value)!.Results.Values, v => v is > 0));
            Assert.Equal(DoseReport.ExamTypes.OrderBy(x => x), reports.Select(r => r.ExamType).Distinct().OrderBy(x => x));

            // Contacts and calendar.
            Assert.Equal(4, extras.Contacts);   // two at each of the original units' two sites (the whole fleet: ten)
            Assert.Equal(7, extras.CalendarTasks);
            // The tasks are cards on the default board: in every column, two with no date, two linked to a unit, one awaiting approval.
            var board = Olympus_2.Models.Boards.TaskBoardManager.GetDefaultBoard()!;
            var cards = CalendarTaskRepository.GetBoardTasks(board.Id, DateTime.Now);
            Assert.Equal(7, cards.Count);
            Assert.All(board.Columns, column => Assert.Contains(cards, c => c.ColumnId == column.Id));
            Assert.Equal(2, cards.Count(c => !c.IsScheduled));
            Assert.Equal(2, cards.Count(c => c.UnitId is not null));
            Assert.Single(cards, c => c.IsAwaitingApproval);

            // Added only once.
            var again = DemoDataService.Add(Today, includeImages: false);
            Assert.Equal(0, again.Units);
            Assert.Equal(DemoDataExtras.None, again.Extras);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Demo_add_creates_calculated_shielding_designs_and_verifications()
    {
        try
        {
            var result = _demo.Use();
            Assert.Equal(3, result.Extras!.ShieldingDesigns);
            Assert.Equal(2, result.Extras.Verifications);

            foreach (var serial in new[] { DemoDataService.RadRoomUnit, DemoDataService.CtRoomUnit, DemoDataService.NmRoomUnit })
            {
                var summary = Assert.Single(ShieldingManager.GetDesignsForUnit(Unit(serial).id));
                var design = ShieldingManager.GetDesign(summary.DesignID)!;
                Assert.False(FloorplanModel.FromJson(design.FloorplanData).IsEmpty);
                Assert.NotEmpty(design.Barriers);
                Assert.All(design.Barriers, b => Assert.True(b.RequiredThickness is not null, $"{serial} {b.Name}: {b.Notes}"));
                Assert.All(design.Barriers, b => Assert.NotNull(b.WallId));
            }

            // Room 101: signed, the west wall fails and opened a follow-up; the other barriers pass.
            var radUnit = Unit(DemoDataService.RadRoomUnit).id!.Value;
            var signed = ShieldingVerificationManager.Get(Assert.Single(ShieldingVerificationManager.GetForUnit(radUnit)).Id!.Value)!;
            Assert.True(signed.IsSigned);
            Assert.Equal(VerificationResults.Fail, signed.Result);
            Assert.Equal(VerificationResults.Fail, signed.Barriers.Single(b => b.BarrierName == DemoDataService.FailingWallName).Result);
            Assert.All(signed.Barriers.Where(b => b.BarrierName != DemoDataService.FailingWallName),
                b => Assert.Equal(VerificationResults.Pass, b.Result));
            Assert.NotEmpty(signed.InspectionItems);
            Assert.Contains(TestIssues.Get(radUnit), i => i.TestName.Contains(DemoDataService.FailingWallName));

            // CT room: a draft in progress.
            var draft = Assert.Single(ShieldingVerificationManager.GetForUnit(Unit(DemoDataService.CtRoomUnit).id!.Value));
            Assert.Equal(VerificationStatuses.Draft, draft.Status);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    // It adds the demonstration data, removes it and adds it again, so it needs a database of its own.
    public void Demo_remove_deletes_every_record_of_the_newer_features()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        try
        {
            AddSignedIn(db);
            var removed = DemoDataService.Remove();
            Assert.Contains("test instruments", removed.Message);

            Assert.Empty(InstrumentManager.GetInstruments(includeRetired: true));
            foreach (var table in new[]
                     {
                         "TestSessions", "TestSessionInstruments", "TestIssues", "QcChecks", "QcRecords", "DoseReports", "DoseReportUnits",
                         "SiteContacts", "CalendarTasks", "ShieldingDesigns", "ShieldingBarriers", "ShieldingVerifications",
                         "ShieldingVerificationPoints"
                     })
                Assert.True(Count($"SELECT COUNT(*) FROM {table}") == 0, table);

            // And it can be added again.
            Assert.True(DemoDataService.Add(Today, includeImages: false).Units >= 15);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Demo_remove_is_refused_while_a_demo_unit_has_a_test_signed_by_someone_else()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        AddSignedIn(db);
        var demoUnits =EquipmentManager.GetUnits().Where(u => u.SerialNumber!.StartsWith(DemoDataService.SerialPrefix)).ToList();
        var unsigned = demoUnits.SelectMany(u => TestManager.GetSessions(u.id!.Value))
            .Select(s => TestManager.GetSession(s.Id!.Value)!).First(s => s.IsComplete && !s.IsSigned);
        TestManager.Sign(unsigned.Id!.Value, "Other Physicist", "MS");

        var error = Assert.Throws<InvalidOperationException>(() => DemoDataService.Remove());

        Assert.Contains("not created as demonstration data", error.Message);
        Assert.True(DemoDataService.IsInstalled());
        Assert.Equal("Other Physicist", TestManager.GetSession(unsigned.Id!.Value)!.SignedBy);
        Assert.Equal(demoUnits.Count, EquipmentManager.GetUnits().Count(u => u.SerialNumber!.StartsWith(DemoDataService.SerialPrefix)));
    }

    /// <summary>Every column of every row, so that nothing of a real record can change unseen.</summary>
    private static List<string> Rows(string table) => Db.Query($"SELECT * FROM {table} ORDER BY ID", r => string.Join("|", Enumerable.Range(0, r.FieldCount).Select(i => r.GetName(i) + "=" + r.GetValue(i))));

    [Fact]
    public void Demonstration_groups_come_with_the_data_and_removing_them_leaves_the_real_sites_and_groups_as_they_were()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            TestingTestData.AddSite("Real Clinic");
            TestingTestData.AddSite("Real Hospital");
            var real = EquipmentManager.GetSites().ToDictionary(s => s.Name!, s => s.SiteID!.Value);
            var network = HealthSystems.Save(null, "Real Network", "notes", [real["Real Clinic"]], null, "Network");
            HealthSystems.Save(null, "Real Region", null, [], network, "Region");
            var (sites, groups) = (Rows("Sites"), Rows("HealthSystems"));

            var added = DemoDataService.Add(Today, includeImages: false);
            Assert.Contains("site groups", added.Message);
            var tree = HealthSystemTree.Read();
            var demo = tree.Nodes.Where(n => n.System.IsDemonstration).ToList();
            var top = Assert.Single(demo, n => n.Parent is null);
            Assert.Equal(("Health system", 2), (top.System.Kind, top.Children.Count));
            Assert.Equal(demo.Count, Rows("SiteGroupImages").Count);
            Assert.All(demo, n => Assert.Null(Olympus.Sync.Contracts.SiteGroupImageRules.Problem(SiteGroupImages.Of(n.System.Id) ?? [])));
            Assert.All(top.Children, c => Assert.NotEmpty(tree.OwnSites(c.System.Id)));
            Assert.Equal(tree.SitesBelow(top.System.Id).Order(), EquipmentManager.GetSites().Where(s => DemoDataService.Facilities.Any(f => f.Name == s.Name)).Select(s => s.SiteID!.Value).Order());
            // Added again, the tree stays one tree.
            DemoDataService.Add(Today, includeImages: false);
            Assert.Equal(demo.Count, HealthSystemTree.Read().Nodes.Count(n => n.System.IsDemonstration));

            DemoDataService.Remove();
            Assert.Equal(sites, Rows("Sites"));
            Assert.Equal(groups, Rows("HealthSystems"));
            Assert.Empty(Rows("SiteGroupImages"));

            // A real site and a real group that somebody put in a demonstration group go up, and stay.
            DemoDataService.Add(Today, includeImages: false);
            var region = HealthSystemTree.Read().Nodes.First(n => n.System.IsDemonstration && n.Parent is not null).System;
            HealthSystems.Save(region.Id, "A name of my own", null, null, region.ParentId, region.Kind);
            HealthSystems.Assign([real["Real Hospital"]], region.Id);
            HealthSystems.Move(network, region.Id);
            DemoDataService.Remove();
            Assert.Equal(sites, Rows("Sites"));
            Assert.Equal(groups, Rows("HealthSystems"));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
