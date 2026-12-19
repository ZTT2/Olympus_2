using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.FieldWork;

/// <summary>The on-call rota for clients (B3.03): weeks start on Monday, only an administrator writes, this week's lines make the summary.</summary>
public class OnCallRotaTests
{
    private static readonly DateTime Tuesday = new(2026, 12, 15);   // week of Mon 14 Dec

    [Fact]
    public void A_week_starts_on_Monday_and_this_weeks_lines_come_back_for_any_day_in_it()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        Assert.Equal(new DateTime(2026, 12, 14), OnCallRota.Monday(Tuesday));
        Assert.Equal(new DateTime(2026, 12, 14), OnCallRota.Monday(new DateTime(2026, 12, 20)));   // Sunday
        OnCallRota.Save(0, Tuesday, null, "Dana Reyes", "555-0100", "24 hours", null);
        OnCallRota.Save(0, Tuesday.AddDays(7), null, "Lee Cho", "555-0101", null, null);
        var week = OnCallRota.ForWeek(new DateTime(2026, 12, 18));
        var line = Assert.Single(week);
        Assert.Equal("Dana Reyes, 555-0100, 24 hours", line.Text);
        Assert.Equal("On call this week: Dana Reyes, 555-0100, 24 hours", OnCallRota.SummaryFor(week));
        Assert.Null(OnCallRota.SummaryFor([]));
    }

    [Fact]
    public void Only_an_administrator_can_write_the_rota()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Account("dreyes", "Dana", "Reyes");
        Assert.ThrowsAny<Exception>(() => OnCallRota.Save(0, Tuesday, null, "Dana Reyes", "555-0100", null, null));
        GlobalConfig.currentUser = Admin;
        var id = OnCallRota.Save(0, Tuesday, null, "Dana Reyes", "555-0100", null, null);
        GlobalConfig.currentUser = Account("dreyes", "Dana", "Reyes");
        Assert.ThrowsAny<Exception>(() => OnCallRota.Delete(id));
    }

    [Fact]
    public void Problems_name_the_missing_field()
    {
        Assert.NotNull(OnCallRota.Problem(null, "x", "1", null, null));
        Assert.NotNull(OnCallRota.Problem(Tuesday, " ", "1", null, null));
        Assert.NotNull(OnCallRota.Problem(Tuesday, "x", "", null, null));
        Assert.Null(OnCallRota.Problem(Tuesday, "x", "1", null, null));
    }

    [Fact]
    public void Editing_a_line_changes_it_and_removing_it_clears_the_week()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var id = OnCallRota.Save(0, Tuesday, null, "Dana Reyes", "555-0100", null, null);
        OnCallRota.Save(id, Tuesday, null, "Dana Reyes", "555-0199", "8 to 6", "CT only");
        Assert.Equal("555-0199", OnCallRota.ForWeek(Tuesday).Single().Phone);
        OnCallRota.Delete(id);
        Assert.Empty(OnCallRota.ForWeek(Tuesday));
    }

    [Fact]
    public void The_admin_card_adds_edits_and_reports_a_problem_in_words()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var vm = new OnCallRotaEditorViewModel(() => Tuesday);
        vm.SaveCommand.Execute(null);
        Assert.Contains("on call", vm.Message, StringComparison.OrdinalIgnoreCase);
        vm.Person = "Dana Reyes";
        vm.Phone = "555-0100";
        vm.SaveCommand.Execute(null);
        var row = Assert.Single(vm.Rows);
        vm.EditCommand.Execute(row);
        Assert.Equal("Dana Reyes", vm.Person);
        vm.RemoveCommand.Execute(row);
        Assert.Empty(vm.Rows);
    }
}
