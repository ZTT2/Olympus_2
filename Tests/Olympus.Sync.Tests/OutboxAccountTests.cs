using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;

namespace Olympus.Sync.Tests;

/// <summary>
/// Each account's unsent changes wait for its own run (D192; security review of 3 Dec, finding 2): the triggers stamp the
/// signed-in account (<c>SyncSession</c>) on each outbox row, a later editor takes the row over, a write with nobody signed in
/// keeps the earlier name, and a run pushes only its account's rows and the unnamed ones.
/// </summary>
public sealed class OutboxAccountTests
{
    private static int AddSite(SyncHarness h, Installation at, string name) => h.As(at, () =>
    {
        var site = new Sites
        {
            Name = name, FacilityName = "Test Health", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501",
            Shortcode = name[..Math.Min(3, name.Length)].ToUpperInvariant()
        };
        Assert.True(EquipmentManager.AddSite(site));
        return site.SiteID!.Value;
    });

    private static void AddUnit(SyncHarness h, Installation at, int siteId, string serial) => h.As(at, () =>
        Assert.True(EquipmentManager.AddUnit(new Units
        {
            SiteID = siteId, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio", SerialNumber = serial, Room = "3",
            Department = "Radiology"
        })));

    private static void EditNotes(SyncHarness h, Installation at, string serial, string notes) => h.As(at, () =>
    {
        var unit = EquipmentManager.GetUnit(EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial).id!.Value)!;
        unit.Notes = notes;
        Assert.True(EquipmentManager.EditUnit(unit));
    });

    private static void SignedIn(Installation at, string? username)
    {
        using var connection = at.Open();
        SyncStore.SetSessionAccount(connection, username);
    }

    private static string? Scalar(Installation at, string sql)
    {
        using var connection = at.Open();
        return Db.Query(connection, sql, r => r.IsDBNull(0) ? null : Convert.ToString(r.GetValue(0), System.Globalization.CultureInfo.InvariantCulture))
            .FirstOrDefault();
    }

    private static async Task<(SyncHarness H, Installation A, Installation B)> TwoUnitsAsync()
    {
        var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = AddSite(h, a, "North Clinic");
        AddUnit(h, a, site, "SN-1");
        AddUnit(h, a, site, "SN-2");
        await h.SyncAllAsync();
        return (h, a, b);
    }

    [Fact]
    public async Task The_outbox_names_who_changed_a_record_and_the_last_editor_takes_it_over()
    {
        var (h, a, _) = await TwoUnitsAsync();
        using var _h = h;

        SignedIn(a, "dana");
        EditNotes(h, a, "SN-1", "by Dana");
        Assert.Equal("dana", Scalar(a, "SELECT Account FROM SyncOutbox WHERE TableName = 'Units'"));

        SignedIn(a, SyncHarness.AdminUsername);
        EditNotes(h, a, "SN-1", "then by Admin");
        Assert.Equal(SyncHarness.AdminUsername, Scalar(a, "SELECT Account FROM SyncOutbox WHERE TableName = 'Units'"));

        SignedIn(a, null);   // a start-up fix, nobody signed in: the change stays the last editor's
        EditNotes(h, a, "SN-1", "by nobody");
        Assert.Equal(SyncHarness.AdminUsername, Scalar(a, "SELECT Account FROM SyncOutbox WHERE TableName = 'Units'"));
    }

    [Fact]
    public async Task A_run_pushes_only_its_own_accounts_changes_and_the_others_wait_for_theirs()
    {
        var (h, a, b) = await TwoUnitsAsync();
        using var _h = h;

        SignedIn(a, "dana");
        EditNotes(h, a, "SN-1", "Dana's edit");
        SignedIn(a, SyncHarness.AdminUsername);
        EditNotes(h, a, "SN-2", "Admin's edit");

        await h.SyncAsync(a);   // the harness runs as Admin
        await h.SyncAsync(b);

        Assert.Equal("Admin's edit", Scalar(b, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-2'"));
        Assert.NotEqual("Dana's edit", Scalar(b, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
        Assert.Equal("dana", Scalar(a, "SELECT Account FROM SyncOutbox WHERE TableName = 'Units' AND State = 'Pending'"));
    }

    [Fact]
    public async Task The_packer_takes_an_accounts_own_rows_and_the_unnamed_ones_and_everything_without_an_account()
    {
        var (h, a, _) = await TwoUnitsAsync();
        using var _h = h;
        SignedIn(a, "dana");
        EditNotes(h, a, "SN-1", "Dana's edit");
        SignedIn(a, null);
        EditNotes(h, a, "SN-2", "nobody's edit");

        int Packed(string? account)
        {
            using var connection = a.Open();
            using var transaction = Db.BeginWrite(connection);
            // Units only: each edit also writes an audit entry, which syncs with its maker's name too.
            return SyncPacker.Pack(transaction, "device:x", TimeSpan.Zero, a.Context.AssetsRoot, account: account)?.Request.Changes?
                .Count(c => c.Table == "Units") ?? 0;
        }

        Assert.Equal(1, Packed(SyncHarness.AdminUsername));   // only the unnamed one
        Assert.Equal(2, Packed("dana"));
        Assert.Equal(2, Packed(null));                       // the founding upload sends everything
    }

    [Fact]
    public async Task A_trainees_cbt_questions_notes_and_saved_items_go_to_the_service_and_reach_its_other_computer()
    {
        var h = new SyncHarness();
        using var _h = h;
        var a = await h.AddAsync("A");
        var patId = h.As(a, () => UserManager.SaveAccount(new User { Username = "pat", FirstName = "Pat", LastName = "Lee", AccessLevel = AccessLevels.Trainee },
            "local-password-1", Array.Empty<int>(), null, false));
        var danaId = h.As(a, () => UserManager.SaveAccount(new User { Username = "dana", FirstName = "Dana", LastName = "Ray", AccessLevel = AccessLevels.Physicist },
            "local-password-1", Array.Empty<int>(), null, false));
        var node = h.As(a, () => Olympus_2.Models.Cbt.CbtLibrary.Add(new Olympus_2.Models.Cbt.CbtNode(0, Olympus_2.Models.Cbt.CbtLibraries.Physics, null,
            Olympus_2.Models.Cbt.CbtKinds.Text, "Beam hardening", Body: "x")));
        await h.SyncAllAsync();   // the service made Pat's and Dana's accounts
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        foreach (var id in new[] { patId, danaId })
            accounts.SetPassword(accounts.FindByUserUid(Scalar(a, $"SELECT Uid FROM Users WHERE ID = {id}")!)!.AccountUid,
                Olympus.Sync.Contracts.PasswordHasher.Hash(SyncHarness.ServicePassword, 1000));

        // A is a shared computer: Pat signs in there first (D190: the signed-in account syncs).
        async Task SignInOnA(string username, int level)
        {
            a.Context = a.Context with { Account = username, LocalAccessLevel = level };
            await h.SignInAsync(a, username);
            SignedIn(a, username);
        }
        await SignInOnA("pat", AccessLevels.Trainee);

        User Pat(Installation at) => h.As(at, () => UserManager.GetUser(int.Parse(Scalar(at, "SELECT ID FROM Users WHERE Username = 'pat'")!,
            System.Globalization.CultureInfo.InvariantCulture))!);
        var patOnA = Pat(a);

        h.As(a, () =>
        {
            Olympus_2.Models.Cbt.CbtSaved.SetSaved(patOnA.UserId!.Value, node, true);
            Olympus_2.Models.Records.RecordComments.SetPrivateNote(Olympus_2.Models.Cbt.CbtLibrary.Entity, node, "remember the filter", patOnA);
            Olympus_2.Models.Records.RecordComments.Add(Olympus_2.Models.Cbt.CbtLibrary.Entity, node, Olympus_2.Models.Records.CommentKind.Comment,
                "Why does the HVL rise?", patOnA);
        }, patOnA);

        // Queued like any change, and taken by the service (no Blocked entry, no conflict).
        Assert.Equal("3", Scalar(a, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName IN ('RecordComments', 'CbtSaved') AND Account = 'pat'"));
        await h.SyncAsync(a);
        Assert.Equal("0", Scalar(a, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName IN ('RecordComments', 'CbtSaved')"));
        Assert.Equal(0, h.ServiceCount("SELECT COUNT(*) FROM Conflicts"));

        // Dana, a physicist, answers on A.
        await SignInOnA("dana", AccessLevels.Physicist);
        var dana = h.As(a, () => UserManager.GetUser(danaId)!);
        h.As(a, () => Olympus_2.Models.Records.RecordComments.Add(Olympus_2.Models.Cbt.CbtLibrary.Entity, node, Olympus_2.Models.Records.CommentKind.Comment,
            "The soft photons go first.", dana), dana);
        await h.SyncAsync(a);
        Assert.Equal("0", Scalar(a, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'RecordComments'"));

        // Pat's own computer, where only Pat syncs, pulls the CBT library, its own rows and the answer.
        var b = await h.AddAsync("B", username: "pat", accessLevel: AccessLevels.Trainee);
        SignedIn(b, "pat");
        await h.SyncAsync(b);
        var nodeOnB = int.Parse(Scalar(b, "SELECT ID FROM CbtNodes WHERE Title = 'Beam hardening'")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("The soft photons go first.", Scalar(b, $"SELECT Body FROM RecordComments WHERE Kind = 'Comment' AND EntityID = {nodeOnB} AND (UserID IS NULL OR UserID <> (SELECT ID FROM Users WHERE Username = 'pat'))"));
        var patOnB = Pat(b);
        Assert.Equal($"{nodeOnB}", Scalar(b, $"SELECT NodeID FROM CbtSaved WHERE UserID = {patOnB.UserId}"));
        Assert.Equal("remember the filter", Scalar(b, $"SELECT Body FROM RecordComments WHERE Kind = 'Private' AND UserID = {patOnB.UserId} AND EntityID = {nodeOnB}"));
        Assert.Equal("Why does the HVL rise?", Scalar(b, $"SELECT Body FROM RecordComments WHERE Kind = 'Comment' AND UserID = {patOnB.UserId}"));

        // Taken off My Saved on B: gone on A after both sync.
        h.As(b, () => Olympus_2.Models.Cbt.CbtSaved.SetSaved(patOnB.UserId!.Value, nodeOnB, false), patOnB);
        await h.SyncAsync(b);
        await h.SyncAsync(a);
        Assert.Equal("0", Scalar(a, "SELECT COUNT(*) FROM CbtSaved"));
    }

    /// <summary>The tables of the next batch <paramref name="account"/>'s run would push, in order; <paramref name="keep"/> commits what packing changed.</summary>
    private static string[] PackedTables(Installation at, string? account, bool keep = true)
    {
        using var connection = at.Open();
        using var transaction = Db.BeginWrite(connection);
        var tables = SyncPacker.Pack(transaction, "device:x", TimeSpan.Zero, at.Context.AssetsRoot, account: account)?.Request.Changes?
            .Select(c => c.Table ?? "").ToArray() ?? [];
        if (keep) transaction.Commit();
        return tables;
    }

    [Fact]
    public async Task A_client_accounts_audit_entries_stay_on_its_computer_unsent()
    {
        var h = new SyncHarness();
        using var _h = h;
        var a = await h.AddAsync("A");
        h.As(a, () => UserManager.SaveAccount(new User { Username = "cli", FirstName = "Cli", LastName = "Ent", AccessLevel = AccessLevels.Client },
            "local-password-1", Array.Empty<int>(), null, false));
        await h.SyncAllAsync();

        void Audit(string account)
        {
            SignedIn(a, account);
            using var connection = a.Open();
            Db.Execute(connection, "INSERT INTO AuditLog (At, UserName, Entity, EntityID, Action, Field) VALUES ('2026-12-12 10:00:00', $a, 'Site', '1', 'Changed', 'Name')",
                ("$a", account));
        }

        // The service takes the audit trail from staff only: a client's entries would only be refused, so they stay here.
        Audit("cli");
        Assert.DoesNotContain("AuditLog", PackedTables(a, "cli"));
        Assert.Equal("0", Scalar(a, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'AuditLog' AND Account = 'cli'"));
        Assert.Equal("1", Scalar(a, "SELECT COUNT(*) FROM AuditLog WHERE UserName = 'cli'"));   // the entry itself stays

        Audit(SyncHarness.AdminUsername);   // staff entries still go
        Assert.Contains("AuditLog", PackedTables(a, SyncHarness.AdminUsername));
    }

    [Fact]
    public async Task A_requested_documents_file_goes_first_and_the_item_waits_while_its_file_does()
    {
        Assert.True(SyncPacker.RankOf("MessageAttachments") < SyncPacker.RankOf("RequestedDocuments"));
        var h = new SyncHarness();
        using var _h = h;
        var a = await h.AddAsync("A");
        var site = AddSite(h, a, "North Clinic");
        await h.SyncAllAsync();
        var admin = h.As(a, () => UserManager.GetUsers().Single(u => u.Username == SyncHarness.AdminUsername));
        h.As(a, () =>
        {
            var now = DateTime.Now;
            var conversation = Olympus_2.Models.Messages.Conversations.Start(site, "Before the visit", Olympus.Sync.Contracts.ClientWrites.MessageConversation,
                null, null, now);
            Olympus_2.Models.Messages.RequestedDocuments.Request(conversation, ["Floor plan"], null, now);
            var item = Olympus_2.Models.Messages.RequestedDocuments.ForConversations([conversation]).Single();
            Olympus_2.Models.Messages.RequestedDocuments.Provide(item.Id, new Olympus_2.Models.Messages.AttachmentFile("plan.pdf", [1, 2, 3]), now);
        }, admin);

        // In one batch the file goes before the item that names it.
        var tables = PackedTables(a, null, keep: false).ToList();
        Assert.Contains("RequestedDocuments", tables);
        Assert.True(tables.LastIndexOf("MessageAttachments") < tables.IndexOf("RequestedDocuments"));

        // While the file is not sent (here: another account's change), the item waits for it.
        using (var connection = a.Open())
            Db.Execute(connection, "UPDATE SyncOutbox SET Account = 'someone' WHERE TableName = 'MessageAttachments'");
        Assert.DoesNotContain("RequestedDocuments", PackedTables(a, SyncHarness.AdminUsername, keep: false));
    }
}
