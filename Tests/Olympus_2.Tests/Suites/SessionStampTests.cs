using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Suites;

/// <summary>The stamp on a test session: the suite version, release, override layers and assignment source it was run against.</summary>
public sealed class SessionStampTests
{
    private static void SignInAsAdmin()
    {
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    [Fact]
    public void Stamp_round_trips_through_save_and_load()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        var session = new TestSession
        {
            UnitId = 1, UnitType = "CT", ProtocolName = "Stamped", Status = TestSession.Draft, TestDate = new DateTime(2026, 3, 12),
            SuiteVersionId = 7, ReleaseId = 3, OverrideMake = "Siemens", OverrideModel = "Somatom Go",
            AssignmentSource = "pin", ReportTemplate = "standard"
        };
        TestManager.SaveSession(session);

        var loaded = TestManager.GetSession(session.Id!.Value);

        Assert.NotNull(loaded);
        Assert.Equal(7, loaded!.SuiteVersionId);
        Assert.Equal(3, loaded.ReleaseId);
        Assert.Equal("Siemens", loaded.OverrideMake);
        Assert.Equal("Somatom Go", loaded.OverrideModel);
        Assert.Equal("pin", loaded.AssignmentSource);
        Assert.Equal("standard", loaded.ReportTemplate);
    }

    [Fact]
    public void Stamp_round_trips_as_null_when_not_set()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        var session = new TestSession
        {
            UnitId = 1, UnitType = "CT", ProtocolName = "Unstamped", Status = TestSession.Draft, TestDate = new DateTime(2026, 3, 12)
        };
        TestManager.SaveSession(session);

        var loaded = TestManager.GetSession(session.Id!.Value);

        Assert.NotNull(loaded);
        Assert.Null(loaded!.SuiteVersionId);
        Assert.Null(loaded.ReleaseId);
        Assert.Null(loaded.OverrideMake);
        Assert.Null(loaded.OverrideModel);
        Assert.Null(loaded.AssignmentSource);
        Assert.Null(loaded.ReportTemplate);
    }

    [Fact]
    public void Session_saves_and_loads_without_stamp_columns_before_the_upgrade()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        Assert.False(SuiteTestHelpers.HasColumn(db, "TestSessions", "SuiteVersionID"));

        var session = new TestSession
        {
            UnitId = 1, UnitType = "CT", ProtocolName = "Pre-upgrade", Status = TestSession.Draft, TestDate = new DateTime(2026, 3, 12)
        };
        TestManager.SaveSession(session);
        session.Notes = "Edited";
        TestManager.SaveSession(session);

        var loaded = TestManager.GetSession(session.Id!.Value);

        Assert.NotNull(loaded);
        Assert.Equal("Edited", loaded!.Notes);
        Assert.Null(loaded.SuiteVersionId);
        Assert.Null(loaded.ReleaseId);
        Assert.Null(loaded.OverrideMake);
        Assert.Null(loaded.OverrideModel);
        Assert.Null(loaded.AssignmentSource);
        Assert.Null(loaded.ReportTemplate);
    }
}
