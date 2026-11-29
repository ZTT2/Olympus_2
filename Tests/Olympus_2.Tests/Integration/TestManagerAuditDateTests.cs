using System.Globalization;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// A09-09: new audit rows of a test session give its test date as yyyy-MM-dd in the invariant culture, like every other
/// audit writer, whatever the user's culture or calendar; screens keep the user's culture.
/// </summary>
public class TestManagerAuditDateTests
{
    private static T InCulture<T>(string name, Func<T> action)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(name);   // th-TH: Buddhist calendar, 2026 is 2569
        try
        {
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Created_changed_and_deleted_rows_give_the_test_date_in_the_invariant_iso_format()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            var id = InCulture("th-TH", () =>
            {
                var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1), status: TestSession.Draft);
                session.TestDate = new DateTime(2026, 3, 2);
                TestManager.SaveSession(session);
                TestManager.DeleteSession(session.Id!.Value);
                return session.Id.Value;
            });

            var rows = AuditTrail.For("TestSession", id.ToString(CultureInfo.InvariantCulture));
            var created = Assert.Single(rows, e => e.Action == AuditTrail.Created);
            Assert.EndsWith(", 2026-03-01", created.NewValue);
            var changed = Assert.Single(rows, e => e.Field == "TestDate");
            Assert.Equal("2026-03-01", changed.OldValue);
            Assert.Equal("2026-03-02", changed.NewValue);
            var deleted = Assert.Single(rows, e => e.Action == AuditTrail.Deleted);
            Assert.EndsWith(", 2026-03-02", deleted.OldValue);
        }
    }

    [Fact]
    public void The_screen_text_keeps_the_users_culture()
    {
        var session = new TestSession { TestDate = new DateTime(2026, 3, 1) };
        Assert.Equal("2569-03-01", InCulture("th-TH", () => session.TestDateDisplay));
        Assert.Equal("2026-03-01", InCulture("en-GB", () => session.TestDateDisplay));
    }
}
