using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Boards round 2 (BRD-02, 03, 04, 06, 07, 08, 09, 10): task kinds, the tray, lanes, filters, moves, the lane of days.</summary>
public class BoardsRound2Tests
{
    private static int AddTask(User assignee, string name, TaskKind kind = TaskKind.Task, bool dated = true, int? unitId = null,
        int? siteId = null, List<int>? visitUnits = null, BoardColumnType column = BoardColumnType.ToDo)
    {
        var board = TaskBoardManager.GetDefaultBoard()!;
        return CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = name, StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(11), IsScheduled = dated,
            AssignedUserId = assignee.UserId!.Value, ColumnId = board.FirstOf(column)!.Id, Kind = kind, UnitId = unitId, SiteId = siteId,
            VisitUnitIds = visitUnits
        }, [], [], assignee);
    }

    private static BoardCardViewModel Card(BoardsViewModel page, string title) =>
        page.Board.Columns.SelectMany(c => c.Cards).Single(c => c.Title == title);

    // ------------------------------------------------------------------ BRD-02 task kinds

    [AvaloniaFact]
    public void A_kind_and_a_visits_units_are_stored_and_read_back()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("k-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (site, unit) = db.AddSiteAndUnit();

        var id = AddTask(admin, "Visit North", TaskKind.Visit, siteId: site.SiteID, visitUnits: [unit.id!.Value]);
        var task = CalendarTaskRepository.GetTask(id)!;

        Assert.Equal(TaskKind.Visit, task.Kind);
        Assert.Equal(new[] { unit.id!.Value }, CalendarTaskRepository.GetVisitUnits(id));
        CalendarTaskRepository.FillVisitUnits([task]);
        Assert.Equal("0 of 1 unit tested", task.VisitProgressText);
    }

    [AvaloniaFact]
    public void A_visit_counts_a_unit_tested_on_or_after_its_day()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("k-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (site, unit) = db.AddSiteAndUnit();
        var id = AddTask(admin, "Visit North", TaskKind.Visit, siteId: site.SiteID, visitUnits: [unit.id!.Value]);
        TestManager.SaveSession(new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "CT", ProtocolName = "CT annual survey", ProtocolVersion = 1,
            TestDate = DateTime.Today, TestType = "Annual survey", Status = TestSession.Complete
        });

        var task = CalendarTaskRepository.GetTask(id)!;
        CalendarTaskRepository.FillVisitUnits([task]);

        Assert.Equal("1 of 1 unit tested", task.VisitProgressText);
    }

    [AvaloniaFact]
    public void Cards_carry_the_kind_pill_and_a_plain_task_none()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("k-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (_, unit) = db.AddSiteAndUnit();
        AddTask(admin, "Retest CT", TaskKind.Retest, unitId: unit.id);
        AddTask(admin, "Buy toner");

        var page = new BoardsViewModel();

        Assert.Equal("Retest", Card(page, "Retest CT").KindText);
        Assert.False(Card(page, "Buy toner").HasKindText);
    }

    [AvaloniaFact]
    public void New_visit_opens_the_sheet_as_a_visit_and_needs_a_site()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("k-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (site, unit) = db.AddSiteAndUnit();
        var page = new BoardsViewModel();

        page.NewOfKindCommand.Execute(TaskKind.Visit);
        var editor = page.Sheet.Editor!;
        Assert.True(editor.IsVisit);
        editor.SaveCommand.Execute(null);
        Assert.Equal("Choose the site to visit.", editor.ErrorMessage);

        editor.SelectedSite = editor.SiteChoices.Single(c => c.Id == site.SiteID);
        Assert.Contains(editor.VisitUnits, v => v.UnitId == unit.id);
        foreach (var choice in editor.VisitUnits) choice.IsChecked = true;
        editor.SaveCommand.Execute(null);

        Assert.Null(editor.ErrorMessage);
        var saved = Card(page, $"Visit: {site.Name}");
        Assert.Equal("Visit", saved.KindText);
        Assert.Equal("0 of 1 unit tested", saved.Progress);
    }

    [AvaloniaFact]
    public void Task_kinds_read_unknown_values_as_a_plain_task_and_store_none_for_it()
    {
        Assert.Equal(TaskKind.Task, TaskKinds.Parse(null));
        Assert.Equal(TaskKind.Task, TaskKinds.Parse("Something"));
        Assert.Equal(TaskKind.TestDue, TaskKinds.Parse("TestDue"));
        Assert.Null(TaskKinds.Store(TaskKind.Task));
        Assert.Equal("Visit", TaskKinds.Store(TaskKind.Visit));
        Assert.Null(TaskKinds.VisitProgressText(0, 0));
        Assert.Equal("3 of 5 units tested", TaskKinds.VisitProgressText(3, 5));
    }
}
