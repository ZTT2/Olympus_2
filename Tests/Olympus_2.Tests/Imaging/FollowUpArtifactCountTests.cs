using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// WP-23 (A17-23): the Follow-ups page's Images count per follow-up. One read for every unit with a follow-up, through the
/// same filtered read as a unit's series, so the client-visibility filter still applies.
/// </summary>
public class FollowUpArtifactCountTests
{
    public FollowUpArtifactCountTests() => TestEnvironment.UseInvariantNumbers();

    private static TestIssue OpenIssue(Units unit, DateTime day)
    {
        TestingTestData.CompleteSession(unit, day, scale: 3.0);
        return TestIssues.Get(unit.id!.Value).First();
    }

    private static int Count(FollowUpsViewModel page, TestIssue issue) => page.Items.Single(r => r.Issue.Id == issue.Id).ArtifactCount;

    [AvaloniaFact]
    public async Task A_client_accounts_count_leaves_out_a_series_of_a_site_it_cannot_see()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (north, northUnit) = db.AddSiteAndUnit("North Clinic", "SN-N");
            var (_, southUnit) = db.AddSiteAndUnit("South Hospital", "SN-S");
            var northIssue = OpenIssue(northUnit, new DateTime(2026, 11, 7));
            var southIssue = OpenIssue(southUnit, new DateTime(2026, 11, 8));
            await UnitImagesTests.SaveCt(northUnit.id!.Value, "Ring check", kind: SeriesKinds.Artifact, issueId: northIssue.Id);
            await UnitImagesTests.SaveCt(northUnit.id!.Value, "Streaks", kind: SeriesKinds.Artifact, issueId: northIssue.Id);
            await UnitImagesTests.SaveCt(northUnit.id!.Value, "Not linked", kind: SeriesKinds.Artifact);
            await UnitImagesTests.SaveCt(southUnit.id!.Value, "Ring check", kind: SeriesKinds.Artifact, issueId: southIssue.Id);

            GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
            var physicist = new FollowUpsViewModel();
            Assert.Equal((2, 1), (Count(physicist, northIssue), Count(physicist, southIssue)));

            GlobalConfig.currentUser = null;
            var id = UserManager.AddUser(new User { Username = "client", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass");
            var client = UserManager.GetUser(id)!;
            ClientAccess.SetSites(client.UserId, [north.SiteID!.Value]);
            GlobalConfig.currentUser = client;
            var page = new FollowUpsViewModel();

            Assert.Equal((2, 0), (Count(page, northIssue), Count(page, southIssue)));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
