using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// ADM.16: the permission catalogue. With no overrides every permission is what the access level gave before; an administrator
/// changes the editable permissions of a physicist account (audited), and the model guards honour them.
/// </summary>
public class PermissionsTests
{
    private static readonly DateTime Day = new(2026, 11, 2);
    private static readonly DateTime At = new(2026, 11, 3, 9, 0, 0);

    private static void SignIn(User user) => GlobalConfig.currentUser = UserManager.GetUser(user.UserId)!;

    private static User Account(int? level, int? supervisor = null, bool dailyQc = false, string? overrides = null) =>
        new() { AccessLevel = level, SupervisorId = supervisor, CanEnterDailyQc = dailyQc, PermissionOverrides = overrides };

    [Fact]
    public void Without_overrides_every_permission_is_what_the_access_level_gave_before()
    {
        foreach (var level in new int?[] { AccessLevels.Administrator, AccessLevels.Physicist, AccessLevels.Client, AccessLevels.Trainee, 7, null })
        foreach (var supervisor in new int?[] { null, 5 })
        foreach (var qc in new[] { false, true })
        {
            var user = Account(level, supervisor, qc);
            var staff = AccessLevels.CanUsePhysicistApplications(level);
            var admin = level == AccessLevels.Administrator;
            Assert.Equal(admin, Permissions.Has(user, Permission.ManageAccounts));
            Assert.Equal(staff, Permissions.Has(user, Permission.PhysicistPages));
            Assert.Equal(AccessLevels.CanUseEducationApplications(level), Permissions.Has(user, Permission.EducationPages));
            Assert.Equal(staff, Permissions.Has(user, Permission.EditRecords));
            Assert.Equal(staff || (level == AccessLevels.Trainee && supervisor is not null), Permissions.Has(user, Permission.TestUnits));
            Assert.Equal(staff || (level == AccessLevels.Client && qc), Permissions.Has(user, Permission.EnterDailyQc));
            foreach (var p in new[] { Permission.SignTests, Permission.DeleteTests, Permission.ReviewTests, Permission.ExportBilling })
                Assert.Equal(staff, Permissions.Has(user, p));
            Assert.Equal(admin, Permissions.Has(user, Permission.ApproveTasks));
            Assert.Equal(admin, Permissions.Has(user, Permission.ReassignUnits));

            // The routed checks agree with the catalogue.
            Assert.Equal(staff, user.CanUsePhysicistApplications);
            Assert.Equal(staff, ClientAccess.CanEdit(user));
            Assert.Equal(staff || user.IsSupervisedTrainee, ClientAccess.CanTest(user));
        }
        foreach (var p in Enum.GetValues<Permission>()) Assert.False(Permissions.Has(null, p));
        Assert.Equal(Enum.GetValues<Permission>().Length, Permissions.All.Count);
    }

    [Fact]
    public void Overrides_count_only_on_a_physicist_and_only_for_editable_permissions()
    {
        const string text = "-SignTests +ApproveTasks +ManageAccounts +PhysicistPages -Nonsense +ReassignUnits";
        var physicist = Account(AccessLevels.Physicist, overrides: text);
        Assert.False(Permissions.Has(physicist, Permission.SignTests));
        Assert.True(Permissions.Has(physicist, Permission.ApproveTasks));
        Assert.True(Permissions.Has(physicist, Permission.ReassignUnits));
        Assert.False(Permissions.Has(physicist, Permission.ManageAccounts));   // never editable
        Assert.True(Permissions.Has(physicist, Permission.DeleteTests));       // not overridden

        // An administrator keeps everything; a trainee or client gets nothing from an override.
        Assert.True(Permissions.Has(Account(AccessLevels.Administrator, overrides: text), Permission.SignTests));
        Assert.False(Permissions.Has(Account(AccessLevels.Client, overrides: "+SignTests +ApproveTasks +ExportBilling"), Permission.SignTests));
        Assert.False(Permissions.Has(Account(AccessLevels.Client, overrides: "+SignTests +ApproveTasks +ExportBilling"), Permission.ApproveTasks));
        Assert.False(Permissions.Has(Account(AccessLevels.Trainee, 5, overrides: "+SignTests +DeleteTests"), Permission.SignTests));

        Assert.Equal(new Dictionary<string, bool> { ["SignTests"] = false, ["ApproveTasks"] = true, ["ReassignUnits"] = true },
            PermissionOverrides.Parse(text));
        Assert.Equal("-SignTests +ApproveTasks +ReassignUnits", PermissionOverrides.Format(PermissionOverrides.Parse(text)));
        Assert.Null(PermissionOverrides.Format(new Dictionary<string, bool>()));
        Assert.True(PermissionOverrides.Denies(text, PermissionOverrides.SignTests));
        Assert.False(PermissionOverrides.Denies(text, PermissionOverrides.ApproveTasks));
        Assert.All(Permissions.All.Where(p => p.Editable), p => Assert.Contains(p.OverrideKey!, PermissionOverrides.Editable));
        Assert.All(Permissions.All.Where(p => !p.Editable), p => Assert.False(string.IsNullOrWhiteSpace(p.FixedReason)));
    }

    [Fact]
    public void Only_an_administrator_changes_a_physicists_permissions_and_every_change_is_audited()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var phys = TestUsers.AddAccount("phys", AccessLevels.Physicist);
                var client = TestUsers.AddAccount("client", AccessLevels.Client);

                // Values equal to the preset are not stored.
                Assert.False(UserManager.SetPermissionOverrides(phys.UserId!.Value, new Dictionary<Permission, bool> { [Permission.SignTests] = true }));
                Assert.Null(UserManager.GetUser(phys.UserId)!.PermissionOverrides);

                Assert.True(UserManager.SetPermissionOverrides(phys.UserId!.Value,
                    new Dictionary<Permission, bool> { [Permission.SignTests] = false, [Permission.ApproveTasks] = true }));
                Assert.Equal("-SignTests +ApproveTasks", UserManager.GetUser(phys.UserId)!.PermissionOverrides);
                Assert.Contains(AuditTrail.For("User", phys.UserId.ToString()!),
                    e => e.Field == "PermissionOverrides" && e.OldValue is null && e.NewValue == "Sign and amend tests: No; Approve board tasks: Yes");

                Assert.Equal(UserManager.PermissionsLevelRefusal, Assert.Throws<InvalidOperationException>(() =>
                    UserManager.SetPermissionOverrides(client.UserId!.Value, new Dictionary<Permission, bool> { [Permission.SignTests] = true })).Message);

                // A profile save keeps the overrides.
                var stored = UserManager.GetUser(phys.UserId)!;
                stored.Title = "Dr";
                UserManager.UpdateUser(stored);
                Assert.Equal("-SignTests +ApproveTasks", UserManager.GetUser(phys.UserId)!.PermissionOverrides);

                SignIn(phys);
                Assert.Equal(UserManager.PermissionsRefusal, Assert.Throws<UnauthorizedAccessException>(() =>
                    UserManager.SetPermissionOverrides(phys.UserId!.Value, new Dictionary<Permission, bool> { [Permission.SignTests] = true })).Message);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [Fact]
    public void Denied_signing_deleting_and_reviewing_are_refused_by_the_model()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var phys = TestUsers.AddAccount("phys", AccessLevels.Physicist);
                var peer = TestUsers.AddAccount("peer", AccessLevels.Physicist);
                var other = TestUsers.AddAccount("other", AccessLevels.Physicist);
                UserManager.SetPermissionOverrides(phys.UserId!.Value,
                    new Dictionary<Permission, bool> { [Permission.SignTests] = false, [Permission.DeleteTests] = false, [Permission.ReviewTests] = false });

                SignIn(phys);
                var id = TestingTestData.CompleteSession(unit, Day).Id!.Value;
                Assert.Equal(Permissions.SignRefusal, Assert.Throws<UnauthorizedAccessException>(() => TestManager.Sign(id, "Phys", "PhD")).Message);
                Assert.Equal(Permissions.DeleteRefusal, Assert.Throws<UnauthorizedAccessException>(() => TestManager.DeleteSession(id)).Message);
                Assert.Equal(Permissions.DeleteRefusal, Assert.Throws<UnauthorizedAccessException>(() => EquipmentManager.DeleteUnit(unit.id)).Message);
                Assert.NotNull(TestManager.GetSession(id));

                // Request Review… never offers a denied account, and a review is never asked of one.
                SignIn(peer);
                var peerTest = TestingTestData.CompleteSession(unit, Day).Id!.Value;
                var reviewers = TestReviews.Reviewers(ReviewerRule.PeerReview, GlobalConfig.currentUser!, UserManager.GetUsers());
                Assert.DoesNotContain(reviewers, u => u.UserId == phys.UserId);
                Assert.Contains(reviewers, u => u.UserId == other.UserId);
                Assert.Equal(TestReviews.ReviewerDeniedMessage,
                    Assert.Throws<InvalidOperationException>(() => TestReviews.Request(peerTest, phys.UserId!.Value, At)).Message);

                // A review asked before the change is not decided by the denied account.
                TestReviews.Request(peerTest, other.UserId!.Value, At);
                TestUsers.SignInAsAdmin();
                UserManager.SetPermissionOverrides(other.UserId!.Value, new Dictionary<Permission, bool> { [Permission.ReviewTests] = false });
                SignIn(other);
                Assert.Equal(Permissions.ReviewRefusal, Assert.Throws<UnauthorizedAccessException>(() => TestReviews.Approve(peerTest, null, At)).Message);

                // The others still sign and delete.
                SignIn(peer);
                TestManager.Sign(peerTest, "Peer", "PhD");
                Assert.True(TestManager.GetSession(peerTest)!.IsSigned);
                TestManager.DeleteSession(id);
                Assert.Null(TestManager.GetSession(id));
                Assert.NotNull(site);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [Fact]
    public void A_granted_physicist_reassigns_units_and_the_matrix_saves_its_changes()
    {
        var (db, site, _) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var phys = TestUsers.AddAccount("phys", AccessLevels.Physicist);
                TestUsers.AddAccount("client", AccessLevels.Client);

                SignIn(phys);
                Assert.Throws<UnauthorizedAccessException>(() => EquipmentManager.ReassignSite(site.SiteID!.Value, "phys", GlobalConfig.currentUser!));

                TestUsers.SignInAsAdmin();
                var messages = new List<(string Message, bool Success)>();
                var matrix = new PermissionMatrixViewModel((_, message, success) => messages.Add((message, success)));
                matrix.SetAccounts(UserManager.GetUsers());
                Assert.Equal(new[] { "phys" }, matrix.Accounts.Select(u => u.Username));
                Assert.Equal(Permissions.All.Count, matrix.PresetRows.Count);
                Assert.False(matrix.HasChanges);
                var row = matrix.AccountRows.Single(r => r.Info.Permission == Permission.ReassignUnits);
                Assert.False(matrix.AccountRows.Single(r => r.Info.Permission == Permission.ManageAccounts).Editable);
                row.Allowed = true;
                Assert.True(row.IsChanged);
                Assert.True(matrix.HasChanges);
                matrix.SaveCommand.Execute(null);
                Assert.Equal("+ReassignUnits", UserManager.GetUser(phys.UserId)!.PermissionOverrides);
                Assert.True(messages.Single().Success);

                SignIn(phys);
                EquipmentManager.ReassignSite(site.SiteID!.Value, "phys", GlobalConfig.currentUser!);

                TestUsers.SignInAsAdmin();
                matrix.SetAccounts(UserManager.GetUsers());
                matrix.UsePresetCommand.Execute(null);
                matrix.SaveCommand.Execute(null);
                Assert.Null(UserManager.GetUser(phys.UserId)!.PermissionOverrides);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }
}
