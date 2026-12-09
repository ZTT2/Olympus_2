using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>QC-04: Record due checks lists a unit's checks due today; Enter records a row, Record all records every typed row.</summary>
public class QcRecordDueSheetTests
{
    private static void SignIn(int level) =>
        GlobalConfig.currentUser = new User { UserId = 97, Username = "phys.due", FirstName = "Pat", AccessLevel = level };

    private static (QualityControlViewModel Page, int UnitId) OpenSite(TestDatabase db, int checks)
    {
        var (site, unit) = db.AddSiteAndUnit();
        for (var i = 1; i <= checks; i++)
            QualityControl.AddCheck(new QcCheck
            {
                UnitId = unit.id!.Value, Name = $"Check {i}", Frequency = QcCheck.Daily, CreatedDate = DateTime.Today /* added today: no earlier day is missed (missed wins over due) */,
                LowLimit = 0, HighLimit = 10, WorkingDays = QcWorkingDays.EveryDay
            });
        var page = new QualityControlViewModel();
        page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
        return (page, unit.id!.Value);
    }

    [AvaloniaFact]
    public void The_sheet_lists_the_checks_due_today_and_Record_all_records_the_typed_rows_once()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (page, unitId) = OpenSite(db, 3);
            Assert.True(page.CanRecordDue);
            page.OpenRecordDueCommand.Execute(null);
            var sheet = page.DueSheet.Editor!;
            Assert.Equal(3, sheet.Rows.Count);
            Assert.False(sheet.IsDirty);

            sheet.Rows[0].Value = "5";
            sheet.Rows[1].Value = "12";
            Assert.True(sheet.IsDirty);
            Assert.Equal("Fail", sheet.Rows[1].LiveResult);
            sheet.RecordAllCommand.Execute(null);

            Assert.False(page.DueSheet.IsOpen);
            var records = QualityControl.StandingFor(new[] { unitId }, DateTime.Today, DateTime.Today).Records;
            Assert.Equal(2, records.Count(r => r.Performed.Date == DateTime.Today));
            Assert.True(page.Checks[0].IsDone);
            Assert.True(page.Checks[1].IsDoneOutOfLimit);
            Assert.True(page.Checks[2].IsDue);
            Assert.Equal(1, page.SiteDue);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Record_all_with_nothing_typed_or_a_word_writes_nothing_and_says_why()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (page, unitId) = OpenSite(db, 2);
            page.OpenRecordDueCommand.Execute(null);
            var sheet = page.DueSheet.Editor!;

            sheet.RecordAllCommand.Execute(null);
            Assert.True(page.DueSheet.IsOpen);
            Assert.NotNull(sheet.Message);

            sheet.Rows[0].Value = "4";
            sheet.Rows[1].Value = "abc";
            sheet.RecordAllCommand.Execute(null);
            Assert.True(page.DueSheet.IsOpen);
            Assert.Contains("not a number", sheet.Message);
            Assert.Empty(QualityControl.StandingFor(new[] { unitId }, DateTime.Today, DateTime.Today).Records);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task A_row_recorded_with_Enter_stays_in_the_sheet_as_done()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (page, _) = OpenSite(db, 2);
            page.OpenRecordDueCommand.Execute(null);
            var sheet = page.DueSheet.Editor!;
            var first = sheet.Rows[0];

            first.Value = "3";
            Assert.True(await page.RecordCheckAsync(first));

            Assert.True(page.DueSheet.IsOpen);
            Assert.Same(first, sheet.Rows[0]);
            Assert.True(first.IsDone);
            Assert.Equal("1 of 2 recorded", sheet.Progress);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_unit_with_nothing_due_offers_no_sheet()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (page, _) = OpenSite(db, 1);
            page.Checks[0].Value = "1";
            page.Checks[0].RecordCommand.Execute(null);

            Assert.False(page.CanRecordDue);
            page.OpenRecordDueCommand.Execute(null);
            Assert.False(page.DueSheet.IsOpen);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
