using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Models.Documents;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.Compliance;

/// <summary>The flag on a suite test for a revised standard (Q95): it shows to staff while the place is to review, names the standard, and never changes the test.</summary>
public class StandardFlagTests
{
    [Fact]
    public void A_suite_test_shows_the_flag_to_staff_until_its_place_is_reviewed()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        using var connection = Db.Open();
        var resource = (int)Db.Insert(connection, "INSERT INTO Resources (Title, Modality, SubType) VALUES ('ACR CT Manual', 'CT', 'Standard')");
        var revision = (int)Db.Insert(connection, "INSERT INTO StandardRevisions (ResourceID, Revision, MarkedDate, MarkedBy) VALUES ($r, '2026 edition', '2026-12-01', 'x')", ("$r", resource));
        var item = (int)Db.Insert(connection, "INSERT INTO StandardReviewItems (RevisionID, OwnerKind, OwnerKey, OwnerLabel, State) VALUES ($r, 'SuiteTest', '7/slice-thickness', 'CT Annual > Slice', 'Open')", ("$r", revision));

        var flag = StandardRevisions.FlagFor(CitationOwnerKinds.SuiteTest, "slice-thickness");
        Assert.Contains("ACR CT Manual", flag);
        Assert.Contains("2026 edition", flag);
        Assert.Null(StandardRevisions.FlagFor(CitationOwnerKinds.SuiteTest, "other-test"));
        Assert.Null(StandardRevisions.FlagFor(CitationOwnerKinds.TestLimit, "slice-thickness"));
        Db.Insert(connection, "INSERT INTO StandardReviewItems (RevisionID, OwnerKind, OwnerKey, OwnerLabel, State) VALUES ($r, 'TestLimit', '7/limit-test', 'CT Annual > Limit', 'Open')", ("$r", revision));
        Assert.Contains("this limit", StandardRevisions.FlagFor(CitationOwnerKinds.TestLimit, "limit-test"));
        Assert.Null(StandardRevisions.FlagFor(CitationOwnerKinds.SuiteTest, null));
        foreach (var other in new[] { Account("tina", "Tina", "Trainee", AccessLevels.Trainee), Account("cleo", "Cleo", "Client", AccessLevels.Client) })
        {
            GlobalConfig.currentUser = other;
            Assert.Null(StandardRevisions.FlagFor(CitationOwnerKinds.SuiteTest, "slice-thickness"));   // staff only
        }

        GlobalConfig.currentUser = Admin;
        StandardRevisions.SetState(item, StandardRevisions.NoChange, "Checked");
        Assert.Null(StandardRevisions.FlagFor(CitationOwnerKinds.SuiteTest, "slice-thickness"));
    }
}
