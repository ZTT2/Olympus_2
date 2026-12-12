using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The Site Workspace ideas: a site's access and rules card (SWS.02), pinned unit notes (SWS.03), Copy Summary (SWS.04), site test
/// rules (SWS.07), the forecast month rule (SWS.08), unit trends (SWS.10) and who receives which notice (SWS.14).
/// </summary>
public class SiteWorkspaceIdeasTests
{
    private static readonly DateTime Today = new(2026, 12, 11);

    [Fact]
    public void Access_card_saves_replaces_reads_room_windows_and_goes_with_the_site()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = TestUsers.AddAccount("sws-admin", AccessLevels.Administrator);
        var (site, _) = db.AddSiteAndUnit();
        var id = site.SiteID!.Value;
        Assert.True(SiteAccess.For(id).IsEmpty);

        SiteAccess.Save(new SiteAccessInfo(id, "Lot B", null, "Lead apron", null, null, "4821", "CT 2: after 17:00\nEvery day 07:00-09:00"));
        var read = SiteAccess.For(id);
        Assert.Equal("Lot B", read.Parking);
        Assert.Equal(4, read.Lines().Count);
        var windows = read.RoomWindows();
        Assert.Equal("after 17:00", SiteAccess.WindowFor(windows, "CT 2"));
        Assert.Equal("Every day 07:00-09:00", SiteAccess.WindowFor(windows, "MRI"));

        SiteAccess.Save(new SiteAccessInfo(id, "Lot C", null, null, null, null, null, null));
        Assert.Equal("Lot C", SiteAccess.For(id).Parking);
        Assert.Null(SiteAccess.For(id).DoorCodes);
        Assert.NotNull(SiteAccess.Problem(new SiteAccessInfo(id, new string('x', SiteAccess.MaxLength + 1), null, null, null, null, null, null)));
    }

    [Fact]
    public void Pinned_notes_belong_to_their_unit_and_only_the_author_or_an_administrator_unpins()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = TestUsers.AddAccount("sws-admin", AccessLevels.Administrator);
        var dana = TestUsers.AddAccount("sws-dana", AccessLevels.Physicist);
        var lee = TestUsers.AddAccount("sws-lee", AccessLevels.Physicist);
        GlobalConfig.currentUser = dana;
        var (_, unit) = db.AddSiteAndUnit();
        var id = unit.id!.Value;

        Assert.NotNull(UnitNotes.Problem(" "));
        Assert.NotNull(UnitNotes.Problem(new string('x', UnitNotes.MaxLength + 1)));
        var note = UnitNotes.Pin(id, "  Table drifts: use the second phantom ", dana);
        var notes = UnitNotes.Pinned(new[] { id, id + 99 });
        Assert.Equal("Table drifts: use the second phantom", Assert.Single(notes).Body);
        Assert.Single(UnitNotes.Of(notes, id));
        Assert.Empty(UnitNotes.Of(notes, id + 99));

        Assert.Throws<UnauthorizedAccessException>(() => UnitNotes.Unpin(note.Id, lee));
        UnitNotes.Unpin(note.Id, admin);
        Assert.Empty(UnitNotes.Pinned(new[] { id }));
    }

    [Fact]
    public void Copy_summary_lists_the_set_facts_only()
    {
        var unit = new Units { Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio", SerialNumber = "SN-9", Room = "3" };
        var text = UnitSummaryText.Build(unit, "Test Hospital", null);
        Assert.Contains("Serial number: SN-9", text);
        Assert.Contains("Site: Test Hospital", text);
        Assert.Contains("Last tested: Never", text);
        Assert.DoesNotContain("Local ID", text);
        Assert.DoesNotContain("Next due", text);
    }

    [Fact]
    public void A_site_rule_sets_the_interval_of_its_units_and_a_unit_override_still_wins()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = TestUsers.AddAccount("sws-admin", AccessLevels.Administrator);
        var (site, unit) = db.AddSiteAndUnit();
        var id = site.SiteID!.Value;
        var standard = TestSchedule.Evaluate(unit, TestSchedule.GetIntervals(), Today);
        Assert.Null(standard.SiteRule);

        var rules = new[] { new SiteTestRule(0, id, Modalities.XRayRoom, 6, "Acceptance test on new units", "State rule") };
        Assert.Null(SiteTestRules.Problem(rules));
        SiteTestRules.Save(id, rules);
        var ruled = TestSchedule.Evaluate(unit, TestSchedule.GetIntervals(), Today);
        Assert.Equal(6, ruled.IntervalMonths);
        Assert.Contains("site rule", ruled.IntervalText);
        Assert.Contains("State rule", ruled.DueReason);

        Assert.NotNull(SiteTestRules.Problem(new[] { rules[0], rules[0] with { Reason = "twice" } }));
        Assert.NotNull(SiteTestRules.Problem(new[] { new SiteTestRule(0, id, null, null, null, "nothing") }));

        SiteTestRules.Save(id, Array.Empty<SiteTestRule>());
        Assert.Empty(SiteTestRules.ForSite(id));
        Assert.Equal(standard.IntervalMonths, TestSchedule.Evaluate(unit, TestSchedule.GetIntervals(), Today).IntervalMonths);
    }

    [Fact]
    public void Saves_update_the_access_card_and_rules_in_place_so_their_sync_rows_keep_one_per_key()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = TestUsers.AddAccount("sws-admin", AccessLevels.Administrator);
        var (site, unit) = db.AddSiteAndUnit();
        var id = site.SiteID!.Value;

        // Access card: one row per site, updated in place (same ID, so the same sync Uid); an older second row is removed.
        SiteAccess.Save(new SiteAccessInfo(id, "Lot B", null, null, null, null, "4821", null));
        var cardId = Ids("SiteAccess", id).Single();
        SiteAccess.Save(new SiteAccessInfo(id, "Lot B", null, null, null, null, "9999", null));
        Assert.Equal(cardId, Ids("SiteAccess", id).Single());
        Assert.Equal("9999", SiteAccess.For(id).DoorCodes);
        using (var connection = Db.Open())
            Db.Execute(connection, "INSERT INTO SiteAccess (SiteID, Parking, ModifiedDate) VALUES ($s, 'Old', '2000-01-01')", ("$s", id));
        SiteAccess.Save(new SiteAccessInfo(id, "Lot C", null, null, null, null, "9999", null));
        Assert.Equal(cardId, Ids("SiteAccess", id).Single());

        // Rules: a kept modality keeps its row, a new one is added, a removed one deleted.
        SiteTestRules.Save(id, new[] { new SiteTestRule(0, id, null, 12, null, null), new SiteTestRule(0, id, Modalities.XRayRoom, 6, null, null) });
        var every = SiteTestRules.ForSite(id).Single(r => r.Modality is null).Id;
        var xray = SiteTestRules.ForSite(id).Single(r => r.Modality is not null).Id;
        SiteTestRules.Save(id, new[] { new SiteTestRule(0, id, Modalities.XRayRoom, 9, null, "State rule"), new SiteTestRule(0, id, Modalities.CT, 12, null, null) });
        var after = SiteTestRules.ForSite(id);
        Assert.Equal(2, after.Count);
        Assert.DoesNotContain(after, r => r.Id == every);
        Assert.Equal(9, after.Single(r => r.Id == xray).IntervalMonths);

        // Two rows for one modality (two computers saved offline): the newest counts on every run, and the next save keeps one.
        using (var connection = Db.Open())
            Db.Execute(connection, "INSERT INTO SiteTestRules (SiteID, Modality, IntervalMonths, ModifiedDate) VALUES ($s, $m, 3, '2999-01-01')",
                ("$s", id), ("$m", Modalities.XRayRoom));
        Assert.Equal(3, TestSchedule.Evaluate(unit, TestSchedule.GetIntervals(), Today).IntervalMonths);
        SiteTestRules.Save(id, SiteTestRules.ForSite(id).Where(r => r.IntervalMonths != 9).ToList());
        Assert.Single(SiteTestRules.ForSite(id), r => r.Modality == Modalities.XRayRoom);
        Assert.Equal(3, TestSchedule.Evaluate(unit, TestSchedule.GetIntervals(), Today).IntervalMonths);
    }

    private static List<long> Ids(string table, int siteId)
    {
        using var connection = Db.Open();
        return Db.Query(connection, $"SELECT ID FROM {table} WHERE SiteID = $s", r => r.GetInt64(0), ("$s", siteId));
    }

    [Fact]
    public void Deleting_a_site_removes_its_access_card_and_rules()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = TestUsers.AddAccount("sws-admin", AccessLevels.Administrator);
        EquipmentManager.AddSite(new Sites { Name = "Empty Site", FacilityName = "Empty Health", AddressLine1 = "2 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501", Shortcode = "ES" });
        var id = EquipmentManager.GetSites().Single(s => s.Name == "Empty Site").SiteID!.Value;
        SiteAccess.Save(new SiteAccessInfo(id, "Lot A", null, null, null, null, null, null));
        SiteTestRules.Save(id, new[] { new SiteTestRule(0, id, null, 12, null, null) });

        EquipmentManager.DeleteSite(id);
        Assert.True(SiteAccess.For(id).IsEmpty);
        Assert.Empty(SiteTestRules.ForSite(id));
    }

    [Fact]
    public void Unit_trends_take_the_newest_judged_tests_and_flag_a_falling_pass_rate()
    {
        var tests = Enumerable.Range(0, 10).Select(i => (UnitId: 1, TestDate: Today.AddMonths(i - 10),
                (SessionResultCount?)new SessionResultCount(i < 7 ? 10 : 10 - (i - 6) * 2, 10, Array.Empty<string>())))
            .Append((2, Today, new SessionResultCount(0, 0, Array.Empty<string>())))
            .ToList();
        var trends = UnitTrends.Build(tests);
        var trend = trends[1];
        Assert.Equal(UnitTrends.Points, trend.PassRates.Count);
        Assert.True(trend.IsFalling);
        Assert.Contains("falling", trend.Tip);
        Assert.False(trends.ContainsKey(2));
        Assert.False(UnitTrends.IsFalling(new[] { 1.0, 1.0, 1.0, 1.0 }));
    }

    [Fact]
    public void Contacts_receive_their_notices_and_the_primary_is_the_fallback()
    {
        var rso = new SiteContact { Name = "Rae", Email = "rae@example.test", Receives = ContactNotices.Join(true, true, false) };
        var billing = new SiteContact { Name = "Bo", Email = "bo@example.test", Receives = ContactNotices.Join(false, false, true) };
        var primary = new SiteContact { Name = "Pat", Email = "pat@example.test", IsPrimary = true };
        var contacts = new[] { rso, billing, primary };

        Assert.Equal("Reports; Follow-ups", rso.Receives);
        Assert.Equal(new[] { rso }, ContactNotices.RecipientsFor(contacts, ContactNotices.Reports));
        Assert.Equal(new[] { billing }, ContactNotices.RecipientsFor(contacts, ContactNotices.Billing));
        Assert.Equal(new[] { primary }, ContactNotices.RecipientsFor(new[] { billing, primary }, ContactNotices.FollowUps));
        Assert.Null(ContactNotices.Normalize("nonsense"));
    }

    [Fact]
    public void A_unit_falls_due_in_each_month_its_interval_comes_round()
    {
        var unit = new Units { Modality = Modalities.XRayRoom, LastTested = Today.AddMonths(-10) };
        var due = TestSchedule.Evaluate(unit, new Dictionary<string, int> { [Modalities.XRayRoom] = 12 }, Today);
        var month = new DateTime(Today.Year, Today.Month, 1);
        Assert.True(Olympus_2.ViewModels.SiteWorkspaceViewModel.DueInMonth(due, month.AddMonths(2), month.AddMonths(3), Today));
        Assert.False(Olympus_2.ViewModels.SiteWorkspaceViewModel.DueInMonth(due, month.AddMonths(3), month.AddMonths(4), Today));
    }

    [Fact]
    public void A_visit_letter_lists_each_unit_and_its_failed_tests_with_the_finding()
    {
        var body = VisitLetter.Body("North Clinic", "Ms Alvarez", Today, new[]
        {
            new VisitLetterUnit("CT 2", 15, 16, new[] { ("CTDIvol accuracy", (string?)"Recalibrate the dose display.") }),
            new VisitLetterUnit("Mammo 1", 12, 12, Array.Empty<(string, string?)>())
        }, "Dana Lee");
        Assert.StartsWith("Dear Ms Alvarez,", body);
        Assert.Contains("We tested 2 units at North Clinic on 2026-12-11", body);
        Assert.Contains("CT 2: 15 of 16 results passed", body);
        Assert.Contains("Failed: CTDIvol accuracy. Recalibrate the dose display.", body);
        Assert.Contains("Mammo 1: all 12 results passed", body);
        Assert.Contains("Please arrange the corrections", body);
        Assert.EndsWith("Dana Lee", body);
    }

    [Fact]
    public void Compare_visits_puts_each_unit_and_test_in_a_row_with_a_column_per_visit()
    {
        var a = new Olympus_2.ViewModels.VisitCompareSide(Today, new[] { (10, "CT 2") });
        var b = new Olympus_2.ViewModels.VisitCompareSide(Today.AddYears(-1), new[] { (5, "CT 2") });
        var results = new[]
        {
            new ResultPoint(1, 10, Today, "ctdi", "CTDIvol", null, null, 9.4, "%", 1, TestStatus.Fail, null, 5),
            new ResultPoint(1, 5, Today.AddYears(-1), "ctdi", "CTDIvol", null, null, 4.0, "%", 1, TestStatus.Pass, null, 5),
            new ResultPoint(1, 5, Today.AddYears(-1), "kvp", "kVp accuracy", null, null, 1.8, "%", 1, TestStatus.Pass, null, 5)
        };
        var (items, fields) = Olympus_2.ViewModels.VisitCompareViewModel.Build(new[] { a, b }, results);
        Assert.Equal(2, items.Count);
        Assert.Equal(2, fields.Count);
        Assert.Equal("9.4 % (fail)", items[0].Values["1:ctdi"]);
        Assert.Equal("4.0 %", items[1].Values["1:ctdi"]);
        Assert.False(items[0].Values.ContainsKey("1:kvp"));
        Assert.All(fields, f => Assert.Equal("CT 2", f.Group));
    }

    [Fact]
    public void The_change_feed_reads_a_unit_s_changes_in_the_period_only()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = TestUsers.AddAccount("sws-admin", AccessLevels.Administrator);
        var (_, unit) = db.AddSiteAndUnit();
        var before = DateTime.UtcNow.AddMinutes(-1);
        unit.Room = "4";
        EquipmentManager.EditUnit(unit);
        var records = new[] { new Olympus_2.Models.Audit.ChangeFeedRecord("Unit", unit.id!.Value.ToString(), "X-ray room") };

        var lines = Olympus_2.Models.Audit.ChangeFeed.Read(records, before);
        Assert.Contains(lines, l => l.What == "Room: 3 → 4" && l.Record == "X-ray room");
        Assert.Empty(Olympus_2.Models.Audit.ChangeFeed.Read(records, before, before.AddSeconds(1)));
        Assert.Empty(Olympus_2.Models.Audit.ChangeFeed.Read(Array.Empty<Olympus_2.Models.Audit.ChangeFeedRecord>(), before));
    }

    [Fact]
    public void Expiry_reminders_are_added_once_for_documents_that_need_renewing()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = TestUsers.AddAccount("sws-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (site, _) = db.AddSiteAndUnit();
        var today = DateTime.Today;
        var documents = new[]
        {
            new SiteDocument { Id = 1, SiteId = site.SiteID!.Value, Title = "Registration", ExpiryDate = today.AddDays(45) },
            new SiteDocument { Id = 2, SiteId = site.SiteID!.Value, Title = "Accreditation", ExpiryDate = today.AddYears(2) },
            new SiteDocument { Id = 3, SiteId = site.SiteID!.Value, Title = "Old licence", ExpiryDate = today.AddDays(-3) }
        };
        Assert.Equal(new[] { "Old licence", "Registration" }, SiteDocumentReminders.Due(documents, today).Select(d => d.Title));
        Assert.Equal(today.AddDays(15), SiteDocumentReminders.ReminderDay(today.AddDays(45), today));
        Assert.Equal(today, SiteDocumentReminders.ReminderDay(today.AddDays(-3), today));

        Assert.Equal(2, SiteDocumentReminders.Add(documents, "Test Hospital", today, admin));
        Assert.Equal(0, SiteDocumentReminders.Add(documents, "Test Hospital", today, admin));
    }

    [Fact]
    public void The_lifecycle_strip_places_milestones_from_the_first_event_to_today()
    {
        var strip = LifecycleStrip.Build(new[]
        {
            (Today.AddYears(-4), TimelineStep.Installed, "Installed"),
            (Today.AddYears(-2), TimelineStep.Tested, "Tested"),
            (Today.AddYears(-1), TimelineStep.ServiceOpened, "Service call"),
            (Today.AddDays(-1), TimelineStep.ReportSent, "Report sent"),
            (Today.AddDays(5), TimelineStep.Tested, "Future")
        }, Today);
        Assert.Equal(3, strip.Markers.Count);
        Assert.Equal(0, strip.Markers[0].Position);
        Assert.Equal("Ok", strip.Markers[0].Tone);
        Assert.False(strip.Markers[1].IsMilestone);
        Assert.Equal("Warn", strip.Markers[2].Tone);
        Assert.Contains("4 years", strip.EndText);
        Assert.False(LifecycleStrip.Build(Array.Empty<(DateTime, TimelineStep, string)>(), Today).HasMarkers);
    }

    [Fact]
    public void The_briefing_picks_overdue_and_soon_due_units_and_says_what_the_last_test_found()
    {
        var intervals = new Dictionary<string, int> { [Modalities.XRayRoom] = 12 };
        var overdue = TestSchedule.Evaluate(new Units { id = 1, Modality = Modalities.XRayRoom, LastTested = Today.AddMonths(-13) }, intervals, Today);
        var soon = TestSchedule.Evaluate(new Units { id = 2, Modality = Modalities.XRayRoom, LastTested = Today.AddMonths(-11) }, intervals, Today);
        var later = TestSchedule.Evaluate(new Units { id = 3, Modality = Modalities.XRayRoom, LastTested = Today.AddMonths(-2) }, intervals, Today);
        Assert.Equal(new int?[] { 1, 2 }, VisitBriefing.DueUnits(new[] { later, soon, overdue }, Today).Select(d => d.Unit.id));

        Assert.Equal("No completed test yet", VisitBriefing.LastTimeText(null, null));
        Assert.Equal("2026-12-11: 15 of 16 passed · failed: CTDIvol",
            VisitBriefing.LastTimeText(Today, new SessionResultCount(15, 16, new[] { "CTDIvol" })));
        var pdf = VisitBriefing.Pdf(new VisitBriefingData("North Clinic", "1 Main St", Today,
            new[] { new BriefingUnit("CT 2", "2", "Overdue", true, "No completed test yet") }, new[] { "CT 2 · CTDIvol (Major)" },
            new[] { "Rae · RSO" }, new[] { ("Door codes", "4821") }, new[] { "CT 2: Table drifts" }, Array.Empty<Olympus_2.Models.Planning.PackingLine>()),
            new Olympus_2.Services.ReportLetterhead("Practice", Array.Empty<string>(), null));
        Assert.True(pdf.Length > 1000);
    }

    [Fact]
    public void The_follow_up_closures_list_has_a_row_per_follow_up_with_its_dates()
    {
        var csv = RegulatoryPack.FollowUpsCsv(new[]
        {
            new PackFollowUpRow("CT 2", "CTDIvol, head", "Major", Today.AddDays(-40), Today.AddDays(-10), "Retest passed"),
            new PackFollowUpRow("Mammo 1", "AGD", "Minor", Today.AddDays(-5), null, null)
        });
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Unit,Test,Severity,Opened,Closed,Resolution", lines[0]);
        Assert.Equal("CT 2,\"CTDIvol, head\",Major,2026-11-01,2026-12-01,Retest passed", lines[1]);
        Assert.Equal("Mammo 1,AGD,Minor,2026-12-06,Open,", lines[2]);
    }

    [Fact]
    public void The_visit_planner_skips_weekends_fills_days_by_hours_and_follows_a_moved_unit()
    {
        var friday = new DateTime(2026, 12, 11);
        Assert.Equal(new[] { friday, friday.AddDays(3), friday.AddDays(4) }, Olympus_2.Models.Planning.VisitDayPlan.Days(friday, 3));

        var units = new[]
        {
            new Olympus_2.Models.Planning.PlanUnit(1, "CT 1", "CT", "CT 1", "after 17:00", 4, "Overdue", true),
            new Olympus_2.Models.Planning.PlanUnit(2, "CT 2", "CT", "CT 2", null, 4, "Due soon", false),
            new Olympus_2.Models.Planning.PlanUnit(3, "Mammo", "MG", "Room 4", null, 3, "Due soon", false),
            new Olympus_2.Models.Planning.PlanUnit(4, "DR", "DX", null, null, 9, "Due soon", false)
        };
        Assert.Equal(new[] { 0, 1, 1, 1 }, Olympus_2.Models.Planning.VisitDayPlan.Assign(units, 2, 7.5));   // the last day takes the rest

        var vm = new Olympus_2.ViewModels.VisitPlannerViewModel(null, "Test Hospital", units, friday, (m, d) => $"{m.Count} kits {d:dd}")
        {
            DayCount = 2
        };
        Assert.Equal(new[] { "1 units · 4 h", "3 units · 16 h" }, vm.Days.Select(d => d.Summary));
        Assert.True(vm.Days[1].IsOver);
        Assert.Equal("1 kits 11", vm.Days[0].Packing);
        Assert.Equal("CT 1 · after 17:00 · 4 h", vm.Rows[0].Details);

        vm.Rows[3].Day = vm.Rows[3].DayChoices[0];
        Assert.Equal(new[] { "2 units · 13 h", "2 units · 7 h" }, vm.Days.Select(d => d.Summary));
        var text = vm.PlanText();
        Assert.Contains("Visit plan: Test Hospital", text);
        Assert.Contains("  CT 1 · CT 1 (after 17:00) · Overdue", text);
    }

    private sealed class FakeProvider(string key, int order, bool fail) : Olympus_2.Services.OfflinePack.IOfflinePackProvider
    {
        public string Key => key;
        public string Title => "Fake " + key;
        public int Order => order;

        public Task<Olympus_2.Services.OfflinePack.OfflinePackPart> PrepareAsync(Olympus_2.Services.OfflinePack.OfflinePackScope scope,
            IProgress<string>? progress, CancellationToken cancel) =>
            fail ? throw new InvalidOperationException("boom")
                : Task.FromResult(new Olympus_2.Services.OfflinePack.OfflinePackPart(Key, Title, scope.UnitIds.Count, 0, Array.Empty<string>()));
    }

    [Fact]
    public async Task The_offline_pack_runs_every_provider_in_order_keeps_a_failing_one_as_a_problem_and_remembers_the_result()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = TestUsers.AddAccount("sws-admin", AccessLevels.Administrator);
        var (site, unit) = db.AddSiteAndUnit();
        var id = site.SiteID!.Value;
        using (var connection = Db.Open())   // the test database has no AppSettings table (SyncStore adds its Uid)
        {
            Db.Execute(connection, AppSettings.TableSql);
            Db.Execute(connection, "ALTER TABLE AppSettings ADD COLUMN Uid TEXT");
        }
        Olympus_2.Services.OfflinePack.OfflinePacks.Register(new FakeProvider("test.ok", 5, false));
        Olympus_2.Services.OfflinePack.OfflinePacks.Register(new FakeProvider("test.fail", 6, true));
        try
        {
            var keys = Olympus_2.Services.OfflinePack.OfflinePacks.Providers.Select(p => p.Key).ToList();
            Assert.Equal(new[] { "sync.run", "test.ok", "test.fail", "site.files", "site.images", "resources.fieldpack", "cbt.kept" }, keys);
            Assert.Null(Olympus_2.Services.OfflinePack.OfflinePacks.Last(id));

            var result = await Olympus_2.Services.OfflinePack.OfflinePacks.PrepareAsync(
                new Olympus_2.Services.OfflinePack.OfflinePackScope(id, "Test Hospital", new[] { unit.id!.Value }, new[] { unit.Modality! }, Today), null, TestContext.Current.CancellationToken);
            Assert.False(result.IsReady);
            Assert.Equal(1, result.Parts.Single(p => p.Key == "test.ok").Ready);
            Assert.Contains("could not be prepared", Assert.Single(result.Parts.Single(p => p.Key == "test.fail").Problems));
            Assert.True(result.Parts.Single(p => p.Key == "sync.run").IsReady);   // a computer that does not sync has the data already

            var last = Olympus_2.Services.OfflinePack.OfflinePacks.Last(id);
            Assert.NotNull(last);
            Assert.False(last.Value.IsReady);
            Assert.Contains("Fake test.ok: 1 ready", last.Value.Summary);
        }
        finally
        {
            Olympus_2.Services.OfflinePack.OfflinePacks.Unregister("test.ok");
            Olympus_2.Services.OfflinePack.OfflinePacks.Unregister("test.fail");
        }
    }
}
