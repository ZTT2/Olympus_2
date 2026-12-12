using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Suites;

/// <summary>Second-admin publish approval (SUI.13): the practice setting, ask, approve, stale on change, approver does not publish.</summary>
public sealed class SuiteApprovalTests : AdminDatabaseTests
{
    private static readonly User Admin2 = new() { Username = "second.admin", AccessLevel = AccessLevels.Administrator };
    private static readonly User Admin3 = new() { Username = "third.admin", AccessLevel = AccessLevels.Administrator };

    private int SuiteId => SuiteManager.GetSuiteByModality("CT")!.Id;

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

    private int Draft()
    {
        var draft = SuiteManager.GetDraft(SuiteId) ?? SuiteManager.CreateDraft(SuiteId, null);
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
        SuiteApprovals.SetRequired(true);
        Assert.True(SuiteApprovals.IsRequired());
        var id = Draft();
        Assert.Throws<SuiteLifecycleException>(() => Publish(id));

        SuiteApprovals.Request(id);   // Admin asks
        Assert.True(SuiteApprovals.Of(id).IsWaiting);
        Assert.NotNull(SuiteApprovals.ApproveProblem(SuiteApprovals.Of(id), "Admin"));   // nobody approves their own request
        Assert.Throws<SuiteLifecycleException>(() => SuiteApprovals.Approve(id));

        GlobalConfig.currentUser = Admin2;
        SuiteApprovals.Approve(id);
        Assert.True(SuiteApprovals.Of(id).IsApproved);
        Assert.Throws<SuiteLifecycleException>(() => Publish(id));   // the approver does not publish

        // A change after the approval makes it stale.
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        SuiteManager.SaveDraft(id, Def("6"));
        Assert.False(SuiteApprovals.Of(id).IsApproved);
        Assert.Throws<SuiteLifecycleException>(() => Publish(id));

        SuiteApprovals.Request(id);
        GlobalConfig.currentUser = Admin2;
        SuiteApprovals.Approve(id);
        GlobalConfig.currentUser = Admin3;
        var result = Publish(id);
        Assert.True(result.Published, string.Join("; ", result.Problems.Select(p => p.Code)));
        var stored = SuiteManager.GetVersion(id)!;
        Assert.Equal(SuiteStates.Published, stored.State);
        Assert.Equal("second.admin", SuiteApprovals.Of(id).ApprovedBy);   // the approval stays on the version as its record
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
        foreach (var column in new[] { "ApprovalRequestedBy", "ApprovalRequestedDate", "ApprovedBy", "ApprovedDate", "ApprovedHash" })
            Assert.Contains(table.Columns, c => c.Name == column);
    }
}
