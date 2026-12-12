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
    public async Task A_trainees_comments_and_saved_items_stay_on_its_computer_unsent()
    {
        var h = new SyncHarness();
        using var _h = h;
        var a = await h.AddAsync("A");
        h.As(a, () => UserManager.SaveAccount(new User { Username = "pat", FirstName = "Pat", LastName = "Lee", AccessLevel = AccessLevels.Trainee },
            "local-password-1", Array.Empty<int>(), null, false));
        var node = h.As(a, () => Olympus_2.Models.Cbt.CbtLibrary.Add(new Olympus_2.Models.Cbt.CbtNode(0, Olympus_2.Models.Cbt.CbtLibraries.Physics, null,
            Olympus_2.Models.Cbt.CbtKinds.Text, "Beam hardening", Body: "x")));
        await h.SyncAllAsync();
        var user = Scalar(a, $"SELECT ID FROM Users WHERE Username = '{SyncHarness.AdminUsername}'");

        void Write(string? account)
        {
            SignedIn(a, account);
            using var connection = a.Open();
            Db.Execute(connection, "INSERT INTO RecordComments (Entity, EntityID, Kind, UserID, CreatedAt, Body) VALUES ('CbtNode', $n, 'Private', $u, '2026-12-11 10:00:00', 'note')",
                ("$n", node.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("$u", user));
            Db.Execute(connection, "INSERT INTO CbtSaved (UserID, NodeID, SavedAt) VALUES ($u, $n, '2026-12-11T10:00:00Z')", ("$u", user), ("$n", node));
        }

        string[] Packed(string account)
        {
            using var connection = a.Open();
            using var transaction = Db.BeginWrite(connection);
            var tables = SyncPacker.Pack(transaction, "device:x", TimeSpan.Zero, a.Context.AssetsRoot, account: account)?.Request.Changes?
                .Select(c => c.Table ?? "").Where(t => t is "RecordComments" or "CbtSaved").ToArray() ?? [];
            transaction.Commit();
            return tables;
        }

        Write("pat");
        Assert.Empty(Packed("pat"));
        Assert.Equal("0", Scalar(a, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName IN ('RecordComments', 'CbtSaved')"));
        Assert.Equal("1", Scalar(a, "SELECT COUNT(*) FROM RecordComments"));   // the note itself stays

        Write(SyncHarness.AdminUsername);   // staff rows still go
        Assert.Equal(2, Packed(SyncHarness.AdminUsername).Length);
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
