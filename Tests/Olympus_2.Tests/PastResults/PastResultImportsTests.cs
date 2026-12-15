using System.Text;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;

namespace Olympus_2.Tests.PastResults;

/// <summary>Storing, reading and undoing an import of past results (Q37).</summary>
public class PastResultImportsTests
{
    private static readonly byte[] File = Encoding.UTF8.GetBytes("serial,date,test,value\r\n");

    /// <summary>A plan with one kVp result per day (value 1, 2, …) for the unit.</summary>
    internal static PastResultPlan Plan(Units unit, params string[] days)
    {
        var past = new PastUnit(unit.id!.Value, Units.MakeModelLabel(unit), unit.SerialNumber, unit.LocalID, unit.Modality!);
        var planner = new PastResultPlanner(new[] { past }, _ => new PastSuite(new[] { PastResultPlannerTests.Kvp, PastResultPlannerTests.Hvl }), PastResultImports.StoredOf, past, new DateTime(2026, 12, 15));
        return planner.Plan(days.Select((d, i) => new PastResultLine(i + 2) { Date = d, Test = "kVp accuracy", Value = $"{i + 1}.0 %", Status = "Pass", Physicist = "R. Moss" }).ToList(), new PastResultChoices());
    }

    internal static PastResultSource Source(string name = "old results.csv") => new(PastResultSource.Spreadsheet, name, File, "Old Physics Ltd");

    internal static User SignIn(int id, int level = AccessLevels.Physicist, string name = "Dr Test")
    {
        var user = new User { UserId = id, Username = name.Replace(" ", "."), FirstName = name.Split(' ')[0], LastName = name.Split(' ')[1], AccessLevel = level };
        GlobalConfig.currentUser = user;
        return user;
    }

    private static TestSession Signed(Units unit, DateTime day)
    {
        var s = TestingTestData.CompleteSession(unit, day);
        TestManager.Sign(s.Id!.Value, "Tester", "PhD");
        return s;
    }

    [Fact]
    public void An_imported_test_is_locked_not_signed_and_says_who_imported_it()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var me = SignIn(1);
        PastResultImports.Import(Plan(unit, "2021-04-03"), Source(), new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc));

        var session = TestManager.GetSession(Assert.Single(TestManager.GetSessions(unit.id!.Value)).Id!.Value)!;
        Assert.True(session.IsImported);
        Assert.True(session.IsLocked);
        Assert.False(session.IsSigned);
        Assert.False(session.IsComplete);
        Assert.Null(session.SignedBy);
        Assert.Null(session.SignedDate);
        Assert.Null(session.OverallResult);
        Assert.Equal(("R. Moss", "2021-04-03", 1), (session.Physicist!, session.OriginalDateText!, session.Results.Count));
        Assert.Equal($"Imported by {me.DisplayName} on 2026-12-15", session.ImportedText);
        Assert.Contains("Not done in Olympus", session.Notes);

        Assert.Throws<InvalidOperationException>(() => TestManager.SaveSession(session));
        Assert.Throws<InvalidOperationException>(() => TestManager.Sign(session.Id!.Value, "Tester", "PhD"));
        Assert.Throws<InvalidOperationException>(() => TestManager.DeleteSession(session.Id!.Value));
        session.Status = TestSession.Complete;   // not even under another status
        Assert.Throws<InvalidOperationException>(() => TestManager.SaveSession(session));
    }

    [Fact]
    public void Imported_results_feed_trends_and_previous_values_and_nothing_done_in_Olympus()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        SignIn(1);
        PastResultImports.Import(Plan(unit, "2020-04-03", "2021-04-03"), Source());

        var points = TestManager.GetTestHistory(new[] { "kvp_acc" }, unit.Modality);
        Assert.Equal(2, points.Count);
        Assert.All(TestManager.GetResults(new[] { unit.id!.Value }), p => Assert.StartsWith("Imported by", p.ImportedText));
        Assert.Equal(new DateTime(2021, 4, 3), TestManager.GetPreviousCompleted(unit.id.Value, null, new DateTime(2022, 1, 1))!.TestDate);
        var stored = EquipmentManager.GetUnits().Single(u => u.id == unit.id);
        Assert.Equal(new DateTime(2021, 4, 3), stored.LastTested);
        Assert.Equal(unit.CurrentStatus, stored.CurrentStatus);   // an import never sets the unit's status
        Assert.DoesNotContain(TestManager.GetSessionsForSite(site.SiteID!.Value), s => s.IsComplete);
    }

    [Fact]
    public void A_client_account_sees_no_imported_result()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        SignIn(1);
        PastResultImports.Import(Plan(unit, "2021-04-03"), Source());
        GlobalConfig.currentUser = new User { UserId = 9, Username = "client", AccessLevel = AccessLevels.Client };
        Assert.Empty(TestManager.GetResults(new[] { unit.id!.Value }));
        Assert.Null(TestManager.GetPreviousCompleted(unit.id.Value, null, new DateTime(2022, 1, 1)));
        Assert.Empty(PastResultImports.All());
        Assert.ThrowsAny<Exception>(() => PastResultImports.Import(Plan(unit, "2019-04-03"), Source()));
    }

    [Fact]
    public void A_second_import_finds_the_duplicates_and_the_store_checks_again()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        SignIn(1);
        var plan = Plan(unit, "2021-04-03");
        PastResultImports.Import(plan, Source());
        Assert.Contains("Already imported", Plan(unit, "2021-04-03").Rows[0].Reason);
        // The preview was made before another window imported the same file.
        Assert.Contains("since the preview", Assert.Throws<InvalidOperationException>(() => PastResultImports.Import(plan, Source())).Message);
        Assert.Single(PastResultImports.All());
        Assert.Single(TestManager.GetSessions(unit.id!.Value));
    }

    [Fact]
    public void Undo_takes_the_whole_import_back_and_restores_a_typed_date()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using (var c = db.Open()) Db.Execute(c, "UPDATE Units SET LastTested = '2018-02-01' WHERE ID = $id", ("$id", unit.id));
        SignIn(1);
        PastResultImports.Import(Plan(unit, "2020-04-03", "2021-04-03"), Source());
        var import = Assert.Single(PastResultImports.All(unit.id));
        Assert.Equal("2 results in 2 tests on 1 unit · 2020-04-03 to 2021-04-03", import.ContentText);
        Assert.Equal("Old Physics Ltd", import.Company);
        Assert.Equal(File, PastResultImports.SourceOf(import));
        Assert.Empty(PastResultImports.Dependents(import));

        SignIn(2, name: "Other Person");
        Assert.Throws<UnauthorizedAccessException>(() => PastResultImports.Undo(import));
        SignIn(1);
        PastResultImports.Undo(import);
        Assert.Empty(PastResultImports.All());
        Assert.Empty(TestManager.GetSessions(unit.id!.Value));
        Assert.Equal(new DateTime(2018, 2, 1), EquipmentManager.GetUnits().Single(u => u.id == unit.id).LastTested);
        Assert.Equal(0, Db.CountRows("RecordAttachments"));
        Assert.Equal(0, Db.CountRows("TestResults"));
        PastResultImports.Import(Plan(unit, "2021-04-03"), Source());   // and the file can be imported again
    }

    [Fact]
    public void An_import_a_later_signed_test_compares_with_cannot_be_undone()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        SignIn(1);
        Signed(unit, new DateTime(2022, 4, 3));   // signed before the import: it does not show the imported values
        PastResultImports.Import(Plan(unit, "2021-04-03"), Source());
        var import = Assert.Single(PastResultImports.All());
        Assert.Empty(PastResultImports.Dependents(import));
        Signed(unit, new DateTime(2020, 4, 3));   // a test of an earlier day never compares with it
        Assert.Empty(PastResultImports.Dependents(import));
        Signed(unit, new DateTime(2023, 4, 3));
        Assert.Contains("1 signed test that compares with it", Assert.Throws<InvalidOperationException>(() => PastResultImports.Undo(import)).Message);
        Assert.Single(PastResultImports.All());
    }

    [Fact]
    public void A_signed_test_keeps_the_previous_values_it_was_signed_with()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        SignIn(1);
        var signed = TestManager.GetSession(Signed(unit, new DateTime(2022, 4, 3)).Id!.Value)!;
        // Its date says it was imported long before the signature (a wrong clock, or another computer whose import came here later).
        PastResultImports.Import(Plan(unit, "2021-04-03"), Source(), DateTime.UtcNow.AddYears(-1));
        Assert.Null(TestManager.GetPreviousCompleted(unit.id!.Value, signed.Id, signed.TestDate));
        Assert.Empty(ResultHistory.Recent(unit.id.Value, signed.Id, signed.TestDate));
        Assert.DoesNotContain(TestManager.GetResults([unit.id.Value], signed.Id), p => p.IsImported);
        Assert.NotNull(TestManager.GetPreviousCompleted(unit.id.Value, null, signed.TestDate));   // a new test compares with it
    }

    [Fact]
    public void A_signed_test_keeps_the_imported_values_it_was_signed_with_whatever_date_the_import_gets()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        SignIn(1);
        PastResultImports.Import(Plan(unit, "2021-04-03"), Source());
        var signed = Signed(unit, new DateTime(2022, 4, 3));
        // The service dates the import when it arrives there, which can be after the signature.
        using (var c = db.Open()) Db.Execute(c, "UPDATE TestSessions SET ImportedDate = '2099-01-01' WHERE Status = 'Imported'");
        Assert.Equal(new DateTime(2021, 4, 3), TestManager.GetPreviousCompleted(unit.id!.Value, signed.Id, signed.TestDate)!.TestDate);
        Assert.Contains(TestManager.GetResults([unit.id.Value], signed.Id), p => p.IsImported);
        // An amendment keeps it too.
        var amended = TestManager.GetSession(signed.Id!.Value)!;
        amended.AmendmentReason = "Typing error";
        TestManager.SaveSession(amended);
        Assert.NotNull(TestManager.GetPreviousCompleted(unit.id.Value, signed.Id, signed.TestDate));
        Assert.Single(PastResultImports.Dependents(PastResultImports.All()[0]));
    }

    [Fact]
    public void An_import_without_tests_is_listed_and_can_be_removed()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        SignIn(1);
        PastResultImports.Import(Plan(unit, "2021-04-03"), Source());
        using (var c = db.Open()) Db.Execute(c, "DELETE FROM TestSessions WHERE Status = 'Imported'");
        var left = Assert.Single(PastResultImports.All());
        Assert.StartsWith("No test is left", left.ContentText);
        Assert.NotNull(left.File);
        PastResultImports.Undo(left);
        Assert.Empty(PastResultImports.All());
        Assert.Equal(0, Db.CountRows("RecordAttachments"));
        Assert.Throws<InvalidOperationException>(() => PastResultImports.Undo(left));
    }

    [Fact]
    public void A_file_that_was_replaced_is_not_shown_as_the_source()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        PastResultImports.Import(Plan(unit, "2021-04-03"), Source());
        using (var c = db.Open()) Db.Execute(c, "UPDATE RecordAttachments SET Data = x'00'");
        Assert.Throws<InvalidOperationException>(() => PastResultImports.SourceOf(PastResultImports.All()[0]));
    }

    [Fact]
    public void A_unit_with_imported_tests_is_not_deleted()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        PastResultImports.Import(Plan(unit, "2021-04-03"), Source());
        Assert.ThrowsAny<Exception>(() => EquipmentManager.DeleteUnit(unit.id!.Value));
        Assert.Single(TestManager.GetSessions(unit.id!.Value));
    }
}
