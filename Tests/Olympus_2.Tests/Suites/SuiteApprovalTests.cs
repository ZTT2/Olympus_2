using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// Second-admin publish approval (SUI.13): the practice setting, ask, approve, stale on change, the approver does not publish, the
/// author and the one who asked do not approve; accounts are compared by UserID, so a rename does not get round it.
/// </summary>
public sealed class SuiteApprovalTests : AdminDatabaseTests
{
    private int SuiteId => SuiteManager.GetSuiteByModality("CT")!.Id;

    private static User Admin => UserManager.GetUsers().Single(u => u.Username == "Admin");

    private static User NewAdmin(string name)
    {
        var user = new User { Username = name, FirstName = name, LastName = "Admin", AccessLevel = AccessLevels.Administrator };
        user.UserId = UserManager.AddUser(user, "first-pass-123");
        return user;
    }

    private static User Renamed(User user, string name) =>
        new() { UserId = user.UserId, Username = name, FirstName = user.FirstName, LastName = user.LastName, AccessLevel = user.AccessLevel };

    private static SuiteDefinition Def(string max = "5") => new()
    {
        Tests =
        {
            new SuiteTest
            {
                Id = "a", Name = "A", Section = "Alpha", Formula = "{x}", Inputs = { new SuiteInput { Id = "x", Label = "X" } },
                Limits = new SuiteLimits { Min = "1", Max = max },
                Walkthrough = new TestWalkthrough { Steps = { WalkthroughStep.From("Do it.") } }
            }
        }
    };

    /// <summary>A new draft written by the signed-in account.</summary>
    private int Draft()
    {
        var draft = SuiteManager.CreateDraft(SuiteId, null, replaceExistingDraft: true);
        SuiteManager.SaveDraft(draft.Id, Def());
        return draft.Id;
    }

    private static PublishResult Publish(int id)
    {
        var result = SuiteManager.Publish(id, "Change", Array.Empty<string>());
        return result.Published || result.Problems.Any(p => p.IsError)
            ? result
            : SuiteManager.Publish(id, "Change", result.Problems.Select(p => p.Code).ToList());   // acknowledge the warnings
    }

    [Fact]
    public void Off_by_default_so_any_administrator_publishes()
    {
        Assert.False(SuiteApprovals.IsRequired());
        Assert.True(Publish(Draft()).Published);
    }

    [Fact]
    public void With_the_setting_on_publish_waits_for_another_administrators_approval_of_the_current_draft()
    {
        var admin2 = NewAdmin("second.admin");
        var admin3 = NewAdmin("third.admin");
        SuiteApprovals.SetRequired(true);
        Assert.True(SuiteApprovals.IsRequired());
        var id = Draft();   // written by Admin
        Assert.Throws<SuiteLifecycleException>(() => Publish(id));

        SuiteApprovals.Request(id);   // Admin asks
        Assert.True(SuiteApprovals.Of(id).IsWaiting);
        Assert.Throws<SuiteLifecycleException>(() => SuiteApprovals.Approve(id));   // nobody approves their own request

        GlobalConfig.currentUser = admin2;
        SuiteApprovals.Approve(id);
        Assert.True(SuiteApprovals.Of(id).IsApproved);
        Assert.Throws<SuiteLifecycleException>(() => Publish(id));   // the approver does not publish

        // A change after the approval makes it stale.
        GlobalConfig.currentUser = Admin;
        SuiteManager.SaveDraft(id, Def("6"));
        Assert.False(SuiteApprovals.Of(id).IsApproved);
        Assert.Throws<SuiteLifecycleException>(() => Publish(id));

        SuiteApprovals.Request(id);
        GlobalConfig.currentUser = admin2;
        SuiteApprovals.Approve(id);
        GlobalConfig.currentUser = admin3;
        var result = Publish(id);
        Assert.True(result.Published, string.Join("; ", result.Problems.Select(p => p.Code)));
        Assert.Equal(SuiteStates.Published, SuiteManager.GetVersion(id)!.State);
        Assert.Equal(admin2.UserId, SuiteApprovals.Of(id).ApprovedById);   // the approval stays on the version as its record
    }

    [Fact]
    public void Renamed_administrator_cannot_approve_own_request()
    {
        var admin2 = NewAdmin("second.admin");
        SuiteApprovals.SetRequired(true);
        GlobalConfig.currentUser = admin2;
        var id = Draft();
        GlobalConfig.currentUser = Admin;
        SuiteApprovals.Request(id);   // Admin asks about admin2's draft
        GlobalConfig.currentUser = Renamed(Admin, "someone.else");
        Assert.Throws<SuiteLifecycleException>(() => SuiteApprovals.Approve(id));
        Assert.Null(SuiteApprovals.Of(id).ApprovedById);
    }

    [Fact]
    public void Renamed_approver_cannot_publish_own_approval()
    {
        var admin2 = NewAdmin("second.admin");
        SuiteApprovals.SetRequired(true);
        var id = Draft();
        SuiteApprovals.Request(id);
        GlobalConfig.currentUser = admin2;
        SuiteApprovals.Approve(id);
        GlobalConfig.currentUser = Renamed(admin2, "fresh.name");
        Assert.Throws<SuiteLifecycleException>(() => Publish(id));
    }

    [Fact]
    public void Author_cannot_approve_own_draft()
    {
        var admin2 = NewAdmin("second.admin");
        SuiteApprovals.SetRequired(true);
        GlobalConfig.currentUser = admin2;
        var id = Draft();   // admin2 writes the draft
        GlobalConfig.currentUser = Admin;
        SuiteApprovals.Request(id);   // Admin asks
        GlobalConfig.currentUser = admin2;
        var problem = SuiteApprovals.ApproveProblem(SuiteApprovals.Of(id), admin2.UserId);
        Assert.Equal("Another administrator approves a draft you wrote.", problem);
        Assert.Throws<SuiteLifecycleException>(() => SuiteApprovals.Approve(id));
    }

    [Fact]
    public void Clients_and_physicists_cannot_change_the_setting_or_approve()
    {
        var id = Draft();
        SuiteApprovals.Request(id);
        GlobalConfig.currentUser = new User { Username = "phys", AccessLevel = AccessLevels.Physicist };
        Assert.ThrowsAny<Exception>(() => SuiteApprovals.SetRequired(true));
        Assert.ThrowsAny<Exception>(() => SuiteApprovals.Approve(id));
    }

    [Fact]
    public void The_setting_is_a_synced_administrator_only_key_and_the_columns_sync_with_the_version()
    {
        Assert.Contains(SuiteApprovals.SettingKey, Olympus.Sync.Contracts.AdministratorTables.SettingKeys.ToArray());
        var table = Olympus.Sync.Contracts.SyncSchema.Tables.Single(t => t.Name == "TestSuiteVersions");
        foreach (var column in new[] { "CreatedByUserID", "ApprovalRequestedBy", "ApprovalRequestedByUserID", "ApprovalRequestedDate", "ApprovedBy",
                     "ApprovedByUserID", "ApprovedDate", "ApprovedHash" })
            Assert.Contains(table.Columns, c => c.Name == column);
    }
}
