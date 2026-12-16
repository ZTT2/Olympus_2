using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Sync;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Suites;

/// <summary>A new database has no built-in test suite, release or report template (D380); existing ones and the practice's own server keep theirs.</summary>
public class NewDatabaseSuitesTests
{
    /// <summary>The app's own setting (the test run seeds new databases), with the practice defaults on.</summary>
    private sealed class AsApp : IDisposable
    {
        public AsApp() { SuiteSeeder.SeedNewDatabases = false; PracticeDefaults.Enabled = true; PracticeDefaults.ResetState(); }
        public void Dispose() { SuiteSeeder.SeedNewDatabases = true; PracticeDefaults.Enabled = false; PracticeDefaults.ResetState(); }
    }

    private static void AssertEmpty()
    {
        Assert.Empty(SuiteManager.GetSuites());
        Assert.Empty(ReleaseManager.GetReleases());
        Assert.Empty(ReportTemplateManager.GetTemplates());
        Assert.Null(AppSettings.Get(AppSettings.DefaultReleaseId));
    }

    [Fact]
    public void A_new_database_starts_with_no_suite_release_or_template_and_stays_so()
    {
        using var app = new AsApp();
        using var db = TestDatabase.Create(includeSuites: true, fromEmpty: true);

        Assert.Equal(SeedOutcome.StartedEmpty, SuiteSeeder.LastResult!.Outcome);
        AssertEmpty();
        Assert.False(SuiteSeeder.State.Pending);
        Assert.False(PracticeDefaults.Pending());   // so no before-upgrade backup at the next start

        // The first test session of the new practice must not make the next start take the database for one from before suites.
        AddSession("CT");
        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.Equal(SeedOutcome.AlreadySeeded, SuiteSeeder.LastResult!.Outcome);
        AssertEmpty();
        Assert.False(new Olympus_2.ViewModels.SuiteSeedBannerViewModel().IsVisible);
    }

    [Fact]
    public void A_new_database_says_no_suite_is_released_and_still_prints_the_standard_layout()
    {
        using var app = new AsApp();
        using var db = TestDatabase.Create(includeSuites: true, fromEmpty: true);

        var answer = ReleaseManager.ResolveFor((int?)null, new Units { Modality = "CT" });

        Assert.Null(answer.Assignment);
        Assert.Contains("No test suite is released for CT", answer.DisabledReason);
        Assert.NotEmpty(LayoutJson.Write(ReportTemplateManager.LayoutFor(null)));
        Assert.Equal(LayoutJson.Write(ReportTemplateManager.StandardLayout()), LayoutJson.Write(ReportTemplateManager.LayoutFor(null)));
    }

    [Fact]
    public void A_database_with_sessions_from_before_suites_gets_their_version_1()
    {
        using var app = new AsApp();
        PracticeDefaults.Enabled = false;
        using var db = TestDatabase.Create(includeSuites: false);
        var id = AddSession("CT");

        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.Equal(SeedOutcome.Seeded, SuiteSeeder.LastResult!.Outcome);
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {id} AND SuiteVersionID IS NOT NULL"));
    }

    [Fact]
    public void An_existing_database_keeps_its_suites_release_and_templates()
    {
        using var db = TestDatabase.Create(includeSuites: true, fromEmpty: true);
        var suites = SuiteManager.GetSuites().Count;
        var release = AppSettings.Get(AppSettings.DefaultReleaseId);
        using var app = new AsApp();
        PracticeDefaults.Enabled = false;

        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.True(suites > 0);
        Assert.Equal(suites, SuiteManager.GetSuites().Count);
        Assert.NotNull(release);
        Assert.Equal(release, AppSettings.Get(AppSettings.DefaultReleaseId));
        Assert.NotNull(ReportTemplateManager.GetStandardVersion1());
    }

    [Theory]
    [InlineData(SyncServerSignIn.DefaultServer, true)]
    [InlineData("https://sync.example.org", false)]
    [InlineData(null, false)]
    public void Only_the_practices_own_sync_server_brings_the_built_in_suites(string? server, bool expected)
    {
        using var app = new AsApp();
        using var db = TestDatabase.Create(includeSuites: true, fromEmpty: true);
        if (server is not null)
        {
            SyncSettings.Normalise(server, out var address);
            SyncSettings.Save(GlobalConfig.ConnectionString, address!, "Here");
        }

        using var connection = db.Open();
        Assert.Equal(expected, SuiteSeeder.GetsBuiltIns(connection));
    }
}
