using Avalonia.Headless.XUnit;
using Avalonia.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>Test intervals and due dates.</summary>
public class TestScheduleTests
{
    private static readonly DateTime Tested = new(2025, 1, 10);

    [Theory]
    [InlineData("2025-06-01", DueState.UpToDate)]
    [InlineData("2024-12-20", DueState.UpToDate)]
    [InlineData("2025-12-20", DueState.DueSoon)]
    [InlineData("2026-01-10", DueState.DueSoon)]                  // due today
    [InlineData("2026-01-11", DueState.Overdue)]
    public void A_unit_is_due_its_interval_after_its_last_test(string today, DueState expected)
    {
        Assert.Equal(expected, TestSchedule.StateOf(Tested, 12, DateTime.Parse(today, System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(new DateTime(2026, 1, 10), TestSchedule.NextDue(Tested, 12));
    }

    [Fact]
    public void Never_tested_and_unscheduled_units_are_recognised()
    {
        Assert.Equal(DueState.NeverTested, TestSchedule.StateOf(null, 12, DateTime.Today));
        Assert.Equal(DueState.NotScheduled, TestSchedule.StateOf(Tested, 0, DateTime.Today));
        Assert.Equal(DueState.NotScheduled, TestSchedule.StateOf(null, null, DateTime.Today));
        Assert.Null(TestSchedule.NextDue(null, 12));
        Assert.Equal("Every 6 months", TestSchedule.IntervalText(6));
        Assert.Equal("Not scheduled", TestSchedule.IntervalText(0));
    }

    [Fact]
    public void Each_modality_has_a_standard_interval_that_units_can_override()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();                           // X-ray room
        Assert.Equal(TestSchedule.DefaultIntervalMonths, TestSchedule.GetIntervals()[Modalities.CT]);

        TestSchedule.SetInterval(Modalities.XRayRoom, 6);
        TestSchedule.SetInterval(Modalities.XRayRoom, 24);             // replaces, doesn't add
        Assert.Equal(24, TestSchedule.GetIntervals()[Modalities.XRayRoom]);

        var intervals = TestSchedule.GetIntervals();
        Assert.Equal((24, false), TestSchedule.IntervalFor(unit, intervals));

        unit.TestIntervalMonths = 3;
        EquipmentManager.EditUnit(unit);
        var stored = EquipmentManager.GetUnit(unit.id!.Value)!;
        Assert.Equal(3, stored.TestIntervalMonths);
        Assert.Equal((3, true), TestSchedule.IntervalFor(stored, intervals));

        stored.TestIntervalMonths = 0;                                  // not scheduled for this unit
        Assert.Equal(DueState.NotScheduled, TestSchedule.Evaluate(stored, intervals, DateTime.Today).State);
        stored.TestIntervalMonths = null;
        Assert.Equal((24, false), TestSchedule.IntervalFor(stored, intervals));
        Assert.Throws<ArgumentOutOfRangeException>(() => TestSchedule.SetInterval(Modalities.CT, -1));
    }

    [Fact]
    public void The_schedule_lists_the_most_urgent_units_first_and_follows_completed_tests()
    {
        using var db = TestDatabase.Create();
        var siteId = TestingTestData.AddSite("Schedule Site");
        var sites = EquipmentManager.GetSites();
        var overdue = TestingTestData.AddUnit(siteId, Modalities.XRayRoom, "Siemens", "Ysio", "SN-OVERDUE", null);
        var soon = TestingTestData.AddUnit(siteId, Modalities.XRayRoom, "Siemens", "Ysio", "SN-SOON", null);
        var fine = TestingTestData.AddUnit(siteId, Modalities.XRayRoom, "Siemens", "Ysio", "SN-FINE", null);
        TestingTestData.AddUnit(siteId, Modalities.XRayRoom, "Siemens", "Ysio", "SN-NEVER", null);

        var today = DateTime.Today;
        TestingTestData.CompleteSession(overdue, today.AddMonths(-13));
        TestingTestData.CompleteSession(soon, today.AddMonths(-12).AddDays(10));
        TestingTestData.CompleteSession(fine, today.AddMonths(-2));
        TestingTestData.CompleteSession(fine, today.AddMonths(-14), status: TestSession.Draft);   // drafts don't count

        var schedule = TestSchedule.GetSchedule(EquipmentManager.GetUnits(), sites, today);
        Assert.Equal(new[] { "SN-NEVER", "SN-OVERDUE", "SN-SOON", "SN-FINE" }, schedule.Select(i => i.Unit.SerialNumber));
        Assert.Equal(new[] { DueState.NeverTested, DueState.Overdue, DueState.DueSoon, DueState.UpToDate }, schedule.Select(i => i.State));
        Assert.Equal("Schedule Site", schedule[0].SiteName);
        Assert.Contains("overdue", schedule[1].StateText);
        Assert.Equal("Due in 10 days", schedule[2].StateText);
        Assert.True(schedule[0].IsOverdue && schedule[0].NeedsAttention);
        Assert.False(schedule[3].NeedsAttention);

        // Testing the overdue unit today makes it up to date.
        TestingTestData.CompleteSession(overdue, today);
        var after = TestSchedule.GetSchedule(EquipmentManager.GetUnits(), sites, today);
        Assert.Equal(DueState.UpToDate, after.Single(i => i.Unit.SerialNumber == "SN-OVERDUE").State);
    }

    [AvaloniaFact]
    public void The_unit_editor_offers_the_standard_interval_or_one_for_the_unit()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();                        // not linked to a reference model: kept as is
        TestSchedule.SetInterval(Modalities.XRayRoom, 24);

        var editor = new UnitEditorViewModel(new DialogManager(), site, unit);
        Assert.Null(editor.SelectedInterval?.Months);                   // standard
        Assert.Contains("every 24 months", editor.IntervalOptions[0].Label);

        editor.SelectedInterval = editor.IntervalOptions.Single(o => o.Months == 6);
        editor.SaveCommand.Execute(null);
        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
        Assert.Equal(6, EquipmentManager.GetUnit(unit.id!.Value)!.TestIntervalMonths);

        var reopened = new UnitEditorViewModel(new DialogManager(), site, EquipmentManager.GetUnit(unit.id!.Value));
        Assert.Equal(6, reopened.SelectedInterval?.Months);
        reopened.Modality = Modalities.CT;                               // the choice survives a modality change
        Assert.Equal(6, reopened.SelectedInterval?.Months);
        Assert.Contains("every 12 months", reopened.IntervalOptions[0].Label);
    }

    [Theory]
    [InlineData("14", true, 14)]
    [InlineData(" 1 ", true, 1)]
    [InlineData("120", true, 120)]
    [InlineData("0", false, 0)]
    [InlineData("121", false, 0)]
    [InlineData("-3", false, 0)]
    [InlineData("1.5", false, 0)]
    [InlineData("soon", false, 0)]
    [InlineData("", false, 0)]
    [InlineData(null, false, 0)]
    public void A_custom_interval_is_a_whole_number_of_months_from_1_to_120(string? typed, bool ok, int months)
    {
        Assert.Equal(ok, TestSchedule.TryParseCustom(typed, out var parsed));
        if (ok) Assert.Equal(months, parsed);
    }

    [Fact]
    public void Interval_choices_end_with_custom_and_list_a_stored_custom_interval()
    {
        var standard = TestSchedule.ModalityChoices(12);
        Assert.True(standard[^1].IsCustom);
        Assert.Equal(TestSchedule.CustomLabel, standard[^1].Label);
        Assert.Single(standard, c => c.IsCustom);
        Assert.DoesNotContain(standard, c => c.Months == 14);

        var modality = TestSchedule.ModalityChoices(14);
        Assert.Equal("Every 14 months", modality.Single(c => c.Months == 14).Label);
        Assert.Equal(new int?[] { 1, 3, 6, 12, 14, 24, 36, 0, TestSchedule.CustomChoice }, modality.Select(c => c.Months));

        var unit = TestSchedule.UnitChoices(12, 14);
        Assert.Null(unit[0].Months);
        Assert.Equal("Every 14 months (this unit)", unit.Single(c => c.Months == 14).Label);
        Assert.True(unit[^1].IsCustom);

        // The marker itself is never listed as an interval.
        Assert.Single(TestSchedule.ModalityChoices(TestSchedule.CustomChoice), c => c.Months < 0);
        Assert.Single(TestSchedule.UnitChoices(12, TestSchedule.CustomChoice), c => c.Months < 0);
    }

    [Fact]
    public void A_14_month_interval_puts_the_due_date_14_months_after_the_last_test()
    {
        using var db = TestDatabase.Create();
        TestSchedule.SetInterval(Modalities.MammoRoom, 14);
        Assert.Equal(new DateTime(2026, 3, 10), TestSchedule.NextDue(Tested, 14));
        Assert.Equal(DueState.UpToDate, TestSchedule.StateOf(Tested, 14, new DateTime(2026, 1, 11)));   // overdue at 12 months
        Assert.Equal(DueState.Overdue, TestSchedule.StateOf(Tested, 14, new DateTime(2026, 3, 11)));
    }

    [Fact]
    public void The_admin_row_saves_a_custom_interval_only_when_it_is_entered_and_valid()
    {
        var saved = new List<int>();
        var row = new ModalityIntervalRow(Modalities.MammoRoom, 12, 0, (_, _, months) =>
        {
            saved.Add(months);
            return true;
        });
        Assert.False(row.IsCustom);

        row.Choice = row.Options.Single(o => o.IsCustom);
        Assert.True(row.IsCustom);
        Assert.Empty(saved);                                            // choosing Customâ€¦ saves nothing yet

        row.CustomMonths = "0";
        row.ApplyCustomCommand.Execute(null);
        Assert.Equal(TestSchedule.CustomProblem, row.CustomProblem);
        Assert.True(row.HasCustomProblem);
        Assert.Empty(saved);

        row.CustomMonths = "14";
        row.ApplyCustomCommand.Execute(null);
        Assert.Equal(new[] { 14 }, saved);                              // saved once
        Assert.False(row.HasCustomProblem);
        Assert.False(row.IsCustom);
        Assert.Equal(14, row.Choice?.Months);
        Assert.Equal("Every 14 months", row.Choice?.Label);
        Assert.Null(row.CustomMonths);

        row.Choice = row.Options.Single(o => o.Months == 24);           // a standard choice still saves at once
        Assert.Equal(new[] { 14, 24 }, saved);
    }

    [AvaloniaFact]
    public void The_unit_editor_saves_a_custom_interval_and_refuses_an_invalid_one()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();

        var editor = new UnitEditorViewModel(new DialogManager(), site, unit);
        Assert.False(editor.IsCustomInterval);
        editor.SelectedInterval = editor.IntervalOptions.Single(o => o.IsCustom);
        Assert.True(editor.IsCustomInterval);

        editor.CustomIntervalMonths = "200";
        editor.SaveCommand.Execute(null);
        Assert.Contains(TestSchedule.CustomProblem, editor.ValidationMessage);
        Assert.Null(EquipmentManager.GetUnit(unit.id!.Value)!.TestIntervalMonths);

        editor.Modality = Modalities.CT;                                // Customâ€¦ survives a modality change
        Assert.True(editor.IsCustomInterval);
        editor.Modality = Modalities.XRayRoom;

        editor.CustomIntervalMonths = "14";
        editor.SaveCommand.Execute(null);
        Assert.Equal(14, EquipmentManager.GetUnit(unit.id!.Value)!.TestIntervalMonths);

        var reopened = new UnitEditorViewModel(new DialogManager(), site, EquipmentManager.GetUnit(unit.id!.Value));
        Assert.Equal(14, reopened.SelectedInterval?.Months);
        Assert.Equal("Every 14 months (this unit)", reopened.SelectedInterval?.Label);
        Assert.False(reopened.IsCustomInterval);
    }

    [AvaloniaFact]
    public void The_dashboard_counts_due_units_and_adds_a_test_to_the_schedule()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (_, unit) = db.AddSiteAndUnit();
        TestingTestData.CompleteSession(unit, DateTime.Today.AddMonths(-12).AddDays(5));
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var dashboard = new DashboardViewModel();
            Assert.Equal(0, dashboard.OverdueCount);
            Assert.Equal(1, dashboard.DueSoonCount);
            var item = Assert.Single(dashboard.DueUnits);

            var (window, host) = Olympus_2.Tests.ViewModels.ScheduleDialogs.Show(dashboard);
            dashboard.ScheduleDueTestCommand.Execute(item);                 // opens the New task dialog; Add task saves
            Olympus_2.Tests.ViewModels.ScheduleDialogs.Editor(host)!.SaveCommand.Execute(null);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.True(TestSchedule.HasOpenTask(item.TaskName));
            Assert.Equal(item.NextDue!.Value, dashboard.SelectedDate);
            Assert.Contains(dashboard.TasksForSelectedDate, t => t.Name == item.TaskName);

            dashboard.ScheduleDueTestCommand.Execute(item);                 // not added twice (no dialog either)
            Assert.Single(dashboard.TasksForSelectedDate, t => t.Name == item.TaskName);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}

/// <summary>Test equipment and its calibration.</summary>
public class TestEquipmentTests
{
    private static TestInstrument AddInstrument(string name, DateTime? due, string serial = "X-1")
    {
        var instrument = new TestInstrument
        {
            Name = name, Category = TestInstrument.Categories[0], Make = "RaySafe", Model = "X2", SerialNumber = serial,
            CalibrationDate = due?.AddYears(-1), CalibrationDue = due
        };
        InstrumentManager.Save(instrument);
        return instrument;
    }

    [Fact]
    public void Instruments_are_saved_retired_and_only_deleted_when_unused()
    {
        using var db = TestDatabase.Create();
        var meter = AddInstrument("R/F sensor", DateTime.Today.AddMonths(6));
        var phantom = AddInstrument("Mammo phantom", null, "P-9");
        Assert.Equal(2, InstrumentManager.GetInstruments().Count);
        Assert.Equal("RaySafe X2", InstrumentManager.GetInstrument(meter.Id!.Value)!.MakeModel);

        meter.IsRetired = true;
        InstrumentManager.Save(meter);
        Assert.Single(InstrumentManager.GetInstruments());
        Assert.Equal(2, InstrumentManager.GetInstruments(includeRetired: true).Count);

        InstrumentManager.Delete(phantom.Id!.Value);
        Assert.Null(InstrumentManager.GetInstrument(phantom.Id!.Value));

        Assert.Throws<ArgumentException>(() => InstrumentManager.Save(new TestInstrument { Name = " " }));
        Assert.Throws<ArgumentException>(() => InstrumentManager.Save(new TestInstrument
        {
            Name = "Backwards", CalibrationDate = new DateTime(2026, 5, 1), CalibrationDue = new DateTime(2026, 4, 1)
        }));
    }

    [Fact]
    public void Calibration_states_and_the_dashboard_list()
    {
        using var db = TestDatabase.Create();
        var today = DateTime.Today;
        Assert.Equal(CalibrationState.Expired, TestInstrument.StateOf(today.AddDays(-1), today));
        Assert.Equal(CalibrationState.DueSoon, TestInstrument.StateOf(today, today));
        Assert.Equal(CalibrationState.DueSoon, TestInstrument.StateOf(today.AddDays(30), today));
        Assert.Equal(CalibrationState.Current, TestInstrument.StateOf(today.AddDays(31), today));
        Assert.Equal(CalibrationState.NotRecorded, TestInstrument.StateOf(null, today));
        Assert.Equal("Calibration due in 5 days", TestInstrument.StateText(CalibrationState.DueSoon, today.AddDays(5), today));

        AddInstrument("Current", today.AddYears(1), "A");
        AddInstrument("Soon", today.AddDays(10), "B");
        AddInstrument("Expired", today.AddDays(-3), "C");
        var due = InstrumentManager.GetCalibrationsDue(today);
        Assert.Equal(new[] { "Expired", "Soon" }, due.Select(d => d.Instrument.Name));
        Assert.True(due[0].IsExpired);
    }

    [Fact]
    public void A_session_records_its_instruments_and_cannot_be_completed_with_an_expired_one()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var good = AddInstrument("Good meter", new DateTime(2026, 12, 31), "G-1");
        var stale = AddInstrument("Stale chamber", new DateTime(2026, 1, 31), "S-1");

        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "X-Ray", TestDate = new DateTime(2026, 6, 1), Status = TestSession.Complete,
            Instruments = { good.ToSessionInstrument() }
        };
        TestManager.SaveSession(session);
        var stored = TestManager.GetSession(session.Id!.Value)!;
        var recorded = Assert.Single(stored.Instruments);
        Assert.Equal("G-1", recorded.SerialNumber);
        Assert.Equal(new DateTime(2026, 12, 31), recorded.CalibrationDue);

        // Recalibrating the meter later doesn't change what the session recorded.
        good.CalibrationDue = new DateTime(2027, 12, 31);
        InstrumentManager.Save(good);
        Assert.Equal(new DateTime(2026, 12, 31), TestManager.GetSession(session.Id!.Value)!.Instruments[0].CalibrationDue);
        Assert.Throws<InvalidOperationException>(() => InstrumentManager.Delete(good.Id!.Value));   // used: retire instead

        // An expired calibration blocks completing, but not saving a draft.
        var withStale = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "X-Ray", TestDate = new DateTime(2026, 6, 1), Status = TestSession.Complete,
            Instruments = { stale.ToSessionInstrument() }
        };
        var error = Assert.Throws<InvalidOperationException>(() => TestManager.SaveSession(withStale));
        Assert.Contains("Stale chamber", error.Message);
        withStale.Status = TestSession.Draft;
        TestManager.SaveSession(withStale);
        Assert.Equal(TestSession.Draft, TestManager.GetSession(withStale.Id!.Value)!.Status);

        // A test before the calibration ran out is fine.
        withStale.TestDate = new DateTime(2026, 1, 15);
        withStale.Status = TestSession.Complete;
        TestManager.SaveSession(withStale);

        // Deleting the session and the unit removes the records of what they used.
        TestManager.DeleteSession(withStale.Id!.Value);
        EquipmentManager.DeleteUnit(unit.id);
        Assert.Equal(0, InstrumentManager.UsageCount(good.Id!.Value));
        Assert.Equal(0, InstrumentManager.UsageCount(stale.Id!.Value));
    }

    [AvaloniaFact]
    public async Task The_testing_dialog_offers_instruments_and_prints_them_on_the_report()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var protocol = TestProtocolService.For(unit.Modality)!;
        var good = AddInstrument("Good meter", DateTime.Today.AddMonths(6), "G-1");
        AddInstrument("Stale chamber", DateTime.Today.AddDays(-1), "S-1");

        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, protocol);
        Assert.Equal(2, editor.SessionEquipment.Instruments.Count);
        var meter = editor.SessionEquipment.Instruments.Single(i => i.Name == "Good meter");
        var chamber = editor.SessionEquipment.Instruments.Single(i => i.Name == "Stale chamber");
        Assert.True(meter.CanSelect);
        Assert.False(chamber.CanSelect);                                   // expired by the test date
        Assert.True(chamber.IsExpired);

        editor.TestDate = DateTime.Today.AddDays(-7);
        Assert.True(chamber.CanSelect);                                    // still calibrated a week ago

        meter.IsSelected = true;
        Assert.Equal("1 instrument used", editor.SessionEquipment.InstrumentsSummary);
        editor.CompleteCommand.Execute(null);
        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);

        var saved = TestManager.GetSession(editor.Result!.Id!.Value)!;
        Assert.Equal(good.Id, Assert.Single(saved.Instruments).InstrumentId);

        // Reopened read-only (as a client sees it), only the instrument used is listed.
        var viewer = new TestSessionEditorViewModel(new DialogManager(), site, unit, protocol, saved, readOnly: true);
        Assert.Equal("Good meter", Assert.Single(viewer.SessionEquipment.Instruments).Name);
        Assert.True(Assert.Single(viewer.SessionEquipment.Instruments).IsSelected);

        var pdf = await TestReportService.GeneratePdfAsync(site, unit, saved, new Olympus_2.Services.Reporting.RenderOptions(), CancellationToken.None);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [AvaloniaFact]
    public void The_test_equipment_page_adds_and_retires_instruments()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var page = new TestEquipmentViewModel();
            Assert.True(page.CanEdit);
            Assert.Empty(page.Items);

            var editor = new InstrumentEditorViewModel(new DialogManager(), null)
            {
                Name = "Light meter", Category = "Light meter / photometer", CalibrationDate = new DateTime(2026, 3, 1)
            };
            Assert.Equal(new DateTime(2027, 3, 1), editor.CalibrationDue);   // one year on, filled in
            editor.CalibrationDate = new DateTime(2026, 4, 1);                // a due date already there is kept
            Assert.Equal(new DateTime(2027, 3, 1), editor.CalibrationDue);
            editor.SaveCommand.Execute(null);
            Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
            Assert.Equal(new DateTime(2026, 4, 1), editor.Result!.CalibrationDate);
            Assert.Equal(new DateTime(2027, 3, 1), editor.Result.CalibrationDue);

            page.Refresh();
            page.Selected = Assert.Single(page.Items);
            var group = Assert.Single(page.Groups);
            Assert.Equal("Light meter / photometer", group.Header);
            Assert.Same(page.Items[0], Assert.Single(group.Children).Item);
            page.Selected = null;
            GroupedRows.Select(page.Source, page.Groups, i => ReferenceEquals(i, page.Items[0]));
            Assert.Same(page.Items[0], page.Selected);

            page.ToggleRetiredCommand.Execute(null);
            Assert.Empty(page.Groups);   // retired instruments are read, and hidden until the Retired chip is on
            page.Filters.Chip(TestEquipmentViewModel.RetiredKey)!.IsActive = true;
            Assert.True(Assert.Single(page.Items).IsRetired);
            Assert.True(Assert.Single(page.Groups).Children.Single().Item!.IsRetired);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_unit_editor_shows_the_duplicate_serial_message_when_an_edit_takes_another_units_serial()
    {
        using var db = TestDatabase.Create();
        var (site, first) = db.AddSiteAndUnit("Editor Serial Site", "SN-ONE");
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "GE", Model = "XR", SerialNumber = "SN-TWO" });
        var second = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-TWO");

        var editor = new UnitEditorViewModel(new DialogManager(), site, EquipmentManager.GetUnit(second.id!.Value)) { SerialNumber = first.SerialNumber };
        editor.SaveCommand.Execute(null);

        Assert.Equal("A unit with serial number SN-ONE already exists.", editor.ValidationMessage);
        Assert.Equal(editor.ValidationMessage, editor.SerialNumberError);
        Assert.Equal("SN-TWO", EquipmentManager.GetUnit(second.id.Value)!.SerialNumber);
    }

    [AvaloniaFact]
    public void The_site_editor_shows_a_message_when_a_save_takes_another_sites_name()
    {
        using var db = TestDatabase.Create();
        var (first, _) = db.AddSiteAndUnit("Editor Site One", "SN-1");
        var (second, _) = db.AddSiteAndUnit("Editor Site Two", "SN-2");

        var edit = new SiteEditorViewModel(new DialogManager(), EquipmentManager.GetSite(second.SiteID!.Value)) { Name = first.Name };
        edit.SaveCommand.Execute(null);
        Assert.Equal("A site named Editor Site One already exists.", edit.ValidationMessage);
        Assert.Equal(edit.ValidationMessage, edit.NameError);
        Assert.Equal("Editor Site Two", EquipmentManager.GetSite(second.SiteID.Value)!.Name);

        var add = new SiteEditorViewModel(new DialogManager(), null)
        {
            FacilityName = "F", Name = "Editor Site One", Al1 = "1 Main St", City = "Anchorage", State = "Alaska", Zip = "99501", Shortcode = "ES"
        };
        add.SaveCommand.Execute(null);
        Assert.Equal("A site named Editor Site One already exists.", add.ValidationMessage);
        Assert.Single(EquipmentManager.GetSites(), s => s.Name == "Editor Site One");
    }
}
