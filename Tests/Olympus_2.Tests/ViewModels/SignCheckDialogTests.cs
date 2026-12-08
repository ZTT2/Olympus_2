using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing;
using Olympus_2.ViewModels;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The check before signing on the Test Results tab: what it reads from the stored test, and its dialog's lines.</summary>
public class SignCheckDialogTests
{
    private static TestSession Complete(int unitId, DateTime date, double value, string status, string? notes = null)
    {
        var session = new TestSession { UnitId = unitId, UnitType = "CT", TestDate = date, Status = TestSession.Complete };
        session.Results.Add(new TestResult
        {
            TestId = "t", TestName = "Output", Method = "formula", ResultValue = value, ResultUnit = "mGy", Status = status, Notes = notes
        });
        TestManager.SaveSession(session);
        return session;
    }

    [AvaloniaFact]
    public void The_check_compares_the_stored_test_with_the_previous_completed_test()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            Complete(unit.id!.Value, new DateTime(2025, 3, 1), 10, TestStatus.Pass);
            var changed = Complete(unit.id!.Value, new DateTime(2026, 3, 1), 15, TestStatus.Pass);
            var noted = Complete(unit.id!.Value, new DateTime(2026, 3, 2), 30, TestStatus.Fail, "Tube replaced: retest after service");

            var testing = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { });
            var item = Assert.Single(testing.SignCheckFor(changed.Id!.Value));
            Assert.Equal("Output", item.TestName);
            Assert.Contains("+50%", item.ProblemText);
            Assert.Empty(testing.SignCheckFor(noted.Id!.Value));
            Assert.Empty(testing.SignCheckFor(12345));
        }
    }

    [AvaloniaFact]
    public void The_dialog_lists_each_test_with_Go_to_test_when_it_can_open_it()
    {
        var items = new[]
        {
            new SignCheckItem("a", "Output", new[] { SignCheck.FailedText }),
            new SignCheckItem("b", "Timer", new[] { SignCheck.NotPerformedText })
        };

        var check = new SignCheckViewModel(new DialogManager(), "Annual survey of 2026-03-01 · Fail", items, () => { }, _ => { });
        var listOnly = new SignCheckViewModel(new DialogManager(), "Annual survey of 2026-03-01 · Fail", items, () => { });

        Assert.Equal(new[] { "Output", "Timer" }, check.Items.Select(i => i.TestName));
        Assert.StartsWith("2 tests may need a note", check.Lead);
        Assert.All(check.Items, i => Assert.True(i.CanGoTo));
        Assert.All(listOnly.Items, i => Assert.False(i.CanGoTo));
        Assert.Null(check.Result);
    }
}
