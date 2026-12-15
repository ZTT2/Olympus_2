using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Planning;
using ShadUI;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.VisitPlanning;

/// <summary>The wrap-up card at the end of a visit day (Q63).</summary>
public class VisitWrapUpTests
{
    private static readonly DateTime Day = new(2026, 12, 16);

    internal static (User Dana, Sites Site, Units Unit, TestSession Session) VisitDay(TestDatabase db, DateTime day)
    {
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = Admin;
        var (site, unit) = db.AddSiteAndUnit();
        var dana = Account("dreyes", "Dana", "Reyes");
        GlobalConfig.currentUser = dana;
        Task(dana, day.AddHours(9), day.AddHours(14), siteId: site.SiteID);
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "X-Ray", TestDate = day, TestType = TestSession.TestTypes[0], Physicist = "Dana Reyes", Status = TestSession.Complete,
            Results = { new Models.Testing.TestResult { TestId = "a", TestName = "HVL", Status = TestStatus.Fail, SortOrder = 1 } }
        };
        TestManager.SaveSession(session);
        if (TestIssues.Get().Count == 0) TestIssues.OpenForFailures(session, day);
        Db.Execute("""
            INSERT INTO ImageSeries (Uid, UnitID, Kind, ScanSetting, Modality, AcquisitionDate, TechniqueJson, ImageCount, SizeBytes, Folder, Anonymised, SourceUidHash, TestSessionID,
                                     CreatedBy, CreatedAt, ModifiedAt)
            VALUES ('11111111111111111111111111111111', $unit, 'Test', $set, 'OT', $day, '{}', 1, 1, 'x', 1, 'h', $session, 'Dana', $day, $day)
            """, ("$unit", unit.id), ("$set", PhonePhoto.ScanSetting), ("$day", day), ("$session", session.Id));
        var meter = new TestInstrument { Name = "Survey meter", SerialNumber = "M-1" };
        InstrumentManager.Save(meter);
        InstrumentBookings.CheckOut(meter.Id!.Value, day, dana.UserId, "Dana Reyes");
        return (dana, site, unit, session);
    }

    [Fact]
    public void The_card_waits_for_the_end_of_the_visit_and_lists_what_is_left()
    {
        using var db = TestDatabase.Create();
        var (dana, site, unit, session) = VisitDay(db, Day);
        Assert.Null(VisitWrapUp.Read(dana, Day.AddHours(13)));
        var card = VisitWrapUp.Read(dana, Day.AddHours(14))!;
        Assert.Equal(new[] { WrapUpKind.UnsignedTest, WrapUpKind.UnfiledPhoto, WrapUpKind.FollowUpNotTold, WrapUpKind.InstrumentOut, WrapUpKind.MileageMissing },
            card.Lines.Select(l => l.Kind).Distinct());
        Assert.Equal(5, card.Lines.Count);
        Assert.Equal((session.Id, false), (card.Lines[0].RecordId, card.Lines[0].IsDraft));
        Assert.All(card.Lines.Where(l => l.Kind != WrapUpKind.InstrumentOut), l => Assert.Equal(site.SiteID, l.SiteId));
        Assert.Null(VisitWrapUp.Read(Account("lcho", "Lee", "Cho"), Day.AddHours(14)));   // only your own day

        Db.Execute("UPDATE TestSessions SET SignedDate = $d, SignedBy = 'Dana Reyes' WHERE ID = $id", ("$d", Day), ("$id", session.Id));
        Db.Execute("INSERT INTO ImageSeriesTests (Uid, ImageSeriesID, TestSessionID, TestID) SELECT 'u1', ID, TestSessionID, 'a' FROM ImageSeries");
        Db.Execute("UPDATE TestIssues SET NotifiedDate = $d", ("$d", Day));
        InstrumentBookings.Return(card.Lines.Single(l => l.Kind == WrapUpKind.InstrumentOut).RecordId!.Value, Day);
        Assert.Equal(WrapUpKind.MileageMissing, Assert.Single(VisitWrapUp.Read(dana, Day.AddDays(2))!.Lines).Kind);   // still there two days later
        Assert.Null(VisitWrapUp.Read(dana, Day.AddDays(VisitWrapUp.DaysBack + 1)));
        VisitTravel.Save(site.SiteID!.Value, Day, new VisitTravelInput(null, null, 0, null, null));
        Assert.Null(VisitWrapUp.Read(dana, Day.AddDays(1)));
        Assert.NotNull(unit.id);
    }

    [Fact]
    public void An_all_day_visit_ends_in_the_afternoon()
    {
        var visit = new CalendarTask { StartAt = Day, EndAt = Day.AddDays(1) };
        Assert.False(VisitWrapUp.HasEnded([visit], Day, Day.AddHours(14)));
        Assert.True(VisitWrapUp.HasEnded([visit], Day, Day.AddHours(15)));
        Assert.False(VisitWrapUp.HasEnded([], Day, Day.AddHours(10)));
        visit.IsCompleted = true;
        Assert.True(VisitWrapUp.HasEnded([visit], Day, Day.AddHours(10)));
        Assert.True(VisitWrapUp.HasEnded([new CalendarTask { StartAt = Day, EndAt = Day.AddDays(1) }], Day, Day.AddDays(1)));
    }

    [AvaloniaFact]
    public void Each_line_opens_its_place()
    {
        using var db = TestDatabase.Create();
        var (_, site, unit, _) = VisitDay(db, DateTime.Today.AddDays(-1));
        var page = new DashboardViewModel();
        Assert.StartsWith("Yesterday", page.WrapUpTitle);
        var before = SiteWorkspaceNavigator.OpenHandler;
        SiteWorkspaceRequest? opened = null;
        DashboardDestination? destination = null;
        SiteWorkspaceNavigator.OpenHandler = r => opened = r;
        page.OpenRequested += d => destination = d;
        try
        {
            WrapUpLine Line(WrapUpKind kind) => page.WrapUp!.Lines.Single(l => l.Kind == kind);
            page.OpenWrapUpLineCommand.Execute(Line(WrapUpKind.UnsignedTest));
            Assert.True(opened is { SignsTest: true });
            page.OpenWrapUpLineCommand.Execute(Line(WrapUpKind.UnfiledPhoto));
            Assert.True(opened is { SignsTest: false, StartWork: true });
            page.OpenWrapUpLineCommand.Execute(Line(WrapUpKind.FollowUpNotTold));
            Assert.Equal((site.SiteID, unit.id, true), (opened!.SiteId, opened.UnitId, opened.OpensSheet));
            page.OpenWrapUpLineCommand.Execute(Line(WrapUpKind.InstrumentOut));
            Assert.Equal(ApplicationPageNames.TestEquipment, destination!.Page);
        }
        finally
        {
            SiteWorkspaceNavigator.OpenHandler = before;
        }

        var mileage = new VisitMileageViewModel(new DialogManager(), site.SiteID!.Value, "Test Hospital", DateTime.Today.AddDays(-1));
        mileage.SaveCommand.Execute(null);
        Assert.NotNull(mileage.Message);
        (mileage.Miles, mileage.TravelTime) = ("42", "1:15");
        mileage.SaveCommand.Execute(null);
        Assert.Null(mileage.Message);
        Assert.Equal(75, VisitTravel.ForVisit(site.SiteID.Value, DateTime.Today.AddDays(-1))!.TravelMinutes);
        page.RefreshCommand.Execute(null);
        Assert.DoesNotContain(page.WrapUp!.Lines, l => l.Kind == WrapUpKind.MileageMissing);
    }
}
