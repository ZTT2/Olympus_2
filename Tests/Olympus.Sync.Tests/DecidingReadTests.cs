using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;

namespace Olympus.Sync.Tests;

/// <summary>
/// The reads that decide an update (does the record still exist, may this account change it, the audit "before" values) run
/// inside the update's write transaction (D146, 2-finish). Another connection holds the write lock and changes the row
/// while the manager waits; the manager must then see the committed change, not the row as it was before the lock.
/// </summary>
public sealed class DecidingReadTests
{
    [Fact]
    public async Task Updating_a_qc_check_deleted_while_waiting_for_the_lock_is_refused()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var check = new QcCheck { UnitId = unit.id!.Value, Name = "Uniformity", Frequency = QcCheck.Daily };
        check.Id = QualityControl.AddCheck(check);
        check.Name = "Uniformity (centre)";

        var error = await WhileAnotherWriterChanges(db, $"DELETE FROM QcChecks WHERE ID = {check.Id}", () => QualityControl.UpdateCheck(check));

        Assert.IsType<InvalidOperationException>(error);
        using var c = db.Open();
        Assert.Equal(0, Db.ScalarLong(c, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'QcCheck' AND Action <> 'Created'"));
    }

    [Fact]
    public async Task Updating_a_catalogue_entry_deleted_while_waiting_for_the_lock_is_refused()
    {
        using var db = TestDatabase.Create();
        var component = new ReferenceComponent { Kind = ReferenceComponentKind.XrayDetector, Make = "Acme", Model = "D1" };
        component.Id = ReferenceComponents.AddComponent(component);
        component.Notes = "Changed";

        var error = await WhileAnotherWriterChanges(db, $"DELETE FROM ReferenceComponents WHERE ID = {component.Id}",
            () => ReferenceComponents.UpdateComponent(component));

        Assert.IsType<InvalidOperationException>(error);
        using var c = db.Open();
        Assert.Equal(0, Db.ScalarLong(c, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'ReferenceComponent' AND Action <> 'Created'"));
    }

    [Fact]
    public async Task A_profile_save_does_not_undo_a_username_change_an_administrator_committed_while_it_waited()
    {
        using var db = TestDatabase.Create();
        var self = new User { Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        self.UserId = UserManager.AddUser(self, "secret1");
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = UserManager.GetUser(self.UserId);
        try
        {
            var edited = UserManager.GetUser(self.UserId)!;
            edited.City = "Juneau";

            var error = await WhileAnotherWriterChanges(db, $"UPDATE Users SET Username = 'pat.renamed' WHERE ID = {self.UserId}",
                () => UserManager.UpdateUser(edited));

            Assert.IsType<UnauthorizedAccessException>(error);
            Assert.Equal("pat.renamed", UserManager.GetUser(self.UserId)!.Username);
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }

    /// <summary>
    /// Takes the write lock on a second connection and runs <paramref name="sql"/>, starts <paramref name="update"/> (which
    /// must wait for the lock), commits after a pause, and returns what the update threw (null when it didn't).
    /// </summary>
    private static async Task<Exception?> WhileAnotherWriterChanges(TestDatabase db, string sql, Action update)
    {
        using var other = db.Open();
        using var transaction = Db.BeginWrite(other);
        Db.Execute(transaction, sql);
        var running = Task.Run(() =>
        {
            try { update(); return null; }
            catch (Exception e) { return e; }
        });
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.False(running.IsCompleted);   // waiting for the lock
        transaction.Commit();
        return await running;
    }
}
