using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// The modality limit of a client account (Q77) and a site's reports (Q29, Q48, Q76) between real computers and the service: what comes
/// in, what leaves again, what an old computer can not undo, and two accounts on one computer. Invented data.
/// </summary>
public sealed class ClientAreaSyncTests
{
    private static User Person(SyncHarness h, Installation at, string username) => h.As(at, () => UserManager.GetUsers().Single(u => u.Username == username));

    private static int AddCt(SyncHarness h, Installation at, int site, string serial) => h.As(at, () =>
    {
        Assert.True(EquipmentManager.AddUnit(new Units { SiteID = site, Modality = Modalities.CT, Make = "Example", Model = "Vision", SerialNumber = serial, Room = "1" }));
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial).id!.Value;
    });

    private static void Limit(SyncHarness h, Installation at, string username, int site, params string[] modalities)
    {
        var user = Person(h, at, username);
        user.ClientModalities = ClientArea.Store(modalities);
        h.As(at, () => UserManager.SaveAccount(user, null, [site], null, false), Person(h, at, SyncHarness.AdminUsername));
    }

    private static string Serials(Installation at) => Scalar(at, "SELECT group_concat(SerialNumber) FROM (SELECT SerialNumber FROM Units ORDER BY SerialNumber)") ?? "";

    private static long Sessions(Installation at) => Count(at, "SELECT COUNT(*) FROM TestSessions");

    /// <summary>The office with a site that has a CT and an X-ray room, each with a finished test, and the client "jo" on a computer of its own.</summary>
    private static async Task<(Installation Office, Installation Clinic, int Site, int Ct, int Room)> OfficeAndClinicAsync(SyncHarness h)
    {
        var office = await h.AddAsync("Office");
        var admin = Person(h, office, SyncHarness.AdminUsername);
        admin.FirstName = "Ada";   // so the administrator's own record is sent too: the service takes an answer only in the account's own name
        h.As(office, () => UserManager.UpdateUser(admin), admin);
        var site = h.AddSite(office, "North");
        var ct = AddCt(h, office, site, "SN-CT");
        var room = h.AddUnit(office, site, "SN-XR");
        h.AddSession(office, ct, "ct", TestSession.Complete, "noise");
        h.AddSession(office, room, "room", TestSession.Complete, "kvp");
        var clinic = await h.AddClientAsync(office, "Clinic", "jo", site);
        using (var connection = clinic.Open()) SyncStore.SetSessionAccount(connection, "jo");   // what the app's sign-in does
        await h.SyncAsync(clinic);
        Assert.Equal("SN-CT,SN-XR", Serials(clinic));
        return (office, clinic, site, ct, room);
    }

    [Fact]
    public async Task A_new_limit_takes_the_other_units_off_the_clients_computer_and_lifting_it_brings_them_back()
    {
        using var h = new SyncHarness();
        var (office, clinic, site, _, _) = await OfficeAndClinicAsync(h);

        Limit(h, office, "jo", site, Modalities.CT);
        await h.SyncAsync(office);
        await h.SyncAsync(clinic);
        Assert.Equal("SN-CT", Serials(clinic));
        Assert.Equal(1, Sessions(clinic));
        Assert.Equal(0, Count(clinic, "SELECT COUNT(*) FROM TestResults WHERE TestID = 'kvp'"));

        Limit(h, office, "jo", site, Modalities.XRayRoom);
        await h.SyncAsync(office);
        await h.SyncAsync(clinic);
        Assert.Equal("SN-XR", Serials(clinic));

        Limit(h, office, "jo", site);
        await h.SyncAsync(office);
        await h.SyncAsync(clinic);
        Assert.Equal("SN-CT,SN-XR", Serials(clinic));
        Assert.Equal(2, Sessions(clinic));
        Assert.Equal(0, Count(clinic, "SELECT COUNT(*) FROM SyncOutbox"));              // nothing that left was sent as a delete
        Assert.Equal(0, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE TableName = 'Units' AND Deleted = 1"));
    }

    /// <summary>A delete group that leaves a mark out is refused, so the app must send the marks of the site's units with it.</summary>
    [Fact]
    public async Task An_administrators_delete_of_a_site_takes_the_down_marks_of_its_units_along()
    {
        using var h = new SyncHarness();
        var (office, clinic, site, ct, room) = await OfficeAndClinicAsync(h);
        var there = int.Parse(Scalar(clinic, "SELECT ID FROM Units WHERE SerialNumber = 'SN-CT'")!);
        h.As(clinic, () => UnitDownMarks.MarkAsClient(there, SiteReportWrites.Down, "No X-rays", DateTime.Now), Person(h, clinic, "jo"));
        await h.SyncAsync(clinic);
        await h.SyncAsync(office);
        var admin = Person(h, office, SyncHarness.AdminUsername);
        h.As(office, () => UnitDownMarks.Answer(ct, SiteReportWrites.Confirmed, null, admin, DateTime.Now), admin);
        await h.SyncAllAsync();
        Assert.Equal(2, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE TableName = 'UnitDownMarks' AND Deleted = 0"));

        h.As(office, () =>
        {
            EquipmentManager.DeleteUnit(ct);   // the app deletes a site only after its units
            EquipmentManager.DeleteUnit(room);
            EquipmentManager.DeleteSite(site);
        }, admin);
        await h.SyncAllAsync();
        Assert.Equal(0, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE TableName IN ('Sites', 'Units', 'UnitDownMarks') AND Deleted = 0"));
        foreach (var at in new[] { office, clinic }) Assert.Equal(0, Count(at, "SELECT (SELECT COUNT(*) FROM Units) + (SELECT COUNT(*) FROM UnitDownMarks)"));
    }

    [Fact]
    public async Task An_administrators_phone_number_typed_on_an_old_copy_does_not_take_the_limit_away()
    {
        using var h = new SyncHarness();
        var (office, clinic, site, _, _) = await OfficeAndClinicAsync(h);
        var laptop = await h.AddAsync("Laptop");
        await h.SyncAsync(laptop);

        Limit(h, office, "jo", site, Modalities.CT);
        await h.SyncAsync(office);

        // The laptop was offline: its copy of jo has no limit, and it sends the whole row.
        var jo = Person(h, laptop, "jo");
        Assert.Null(jo.ClientModalities);
        jo.PhoneNumber = "555 0177";
        h.As(laptop, () => UserManager.UpdateUser(jo), Person(h, laptop, SyncHarness.AdminUsername));
        await h.SyncAllAsync();

        Assert.Equal("555 0177", Scalar(office, "SELECT Phone FROM Users WHERE Username = 'jo'"));
        foreach (var at in new[] { office, laptop }) Assert.Equal(ClientArea.Store([Modalities.CT]), Person(h, at, "jo").ClientModalities);
        Assert.Equal("SN-CT", Serials(clinic));
    }

    [Fact]
    public async Task A_small_page_of_other_units_does_not_stop_the_reset_before_the_clients_own_later_rows()
    {
        using var h = new SyncHarness();
        var (office, clinic, site, _, _) = await OfficeAndClinicAsync(h);
        for (var i = 0; i < 4; i++) h.AddUnit(office, site, "SN-XR-" + i);
        var late = AddCt(h, office, site, "SN-CT-LATE");
        h.AddSession(office, late, "late", TestSession.Complete, "noise");
        await h.SyncAsync(office);
        await h.SyncAsync(clinic);
        Assert.Contains("SN-CT-LATE", Serials(clinic));

        Limit(h, office, "jo", site, Modalities.CT);
        await h.SyncAsync(office);
        clinic.Context = clinic.Context with { PullPageSize = 2 };
        await h.SyncAsync(clinic);
        Assert.Equal("SN-CT,SN-CT-LATE", Serials(clinic));
        Assert.Equal(2, Sessions(clinic));
    }

    /// <summary>The service gave its last page, but the computer never got it: the reset is not done.</summary>
    [Fact]
    public async Task A_reset_whose_last_page_was_lost_runs_again()
    {
        using var h = new SyncHarness();
        var (office, clinic, site, _, _) = await OfficeAndClinicAsync(h);
        Limit(h, office, "jo", site, Modalities.CT);
        await h.SyncAsync(office);
        var lost = 0;
        clinic.Interceptor.Faults = (request, _) => request.RequestUri!.AbsolutePath == "/sync/pull" && lost++ == 0 ? Fault.AfterResponse : Fault.None;
        await h.SyncAsync(clinic, expectSuccess: false);
        Assert.Equal("SN-CT,SN-XR", Serials(clinic));
        clinic.Interceptor.Faults = null;
        await h.SyncAsync(clinic);
        Assert.Equal("SN-CT", Serials(clinic));
        Assert.Equal(1, Sessions(clinic));
        var log = clinic.Log.Lines.Count(l => l.Contains("Scope reset: pulling"));
        await h.SyncAsync(clinic);
        Assert.Equal(log, clinic.Log.Lines.Count(l => l.Contains("Scope reset: pulling")));   // once is enough
    }

    [Fact]
    public async Task Use_this_version_changes_neither_the_limit_nor_the_status_that_staff_gave_with_an_answer()
    {
        using var h = new SyncHarness();
        var (office, clinic, site, ct, _) = await OfficeAndClinicAsync(h);
        var laptop = await h.AddAsync("Laptop");
        await h.SyncAsync(laptop);
        var unit = Scalar(office, "SELECT Uid FROM Units WHERE SerialNumber = 'SN-CT'");

        // Offline on the laptop: a name and a room, on the rows from before the limit and the answer.
        h.As(laptop, () =>
        {
            var jo = UserManager.GetUsers().Single(u => u.Username == "jo");
            jo.FirstName = "Joanna";
            UserManager.UpdateUser(jo);
            var own = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-CT");
            own.Room = "Laptop 7";
            Assert.True(EquipmentManager.EditUnit(own));
        });
        await Later();
        h.As(clinic, () => UnitDownMarks.MarkAsClient((int)Count(clinic, "SELECT ID FROM Units WHERE SerialNumber = 'SN-CT'"), SiteReportWrites.Down, "No X-rays", DateTime.Now), Person(h, clinic, "jo"));
        await h.SyncAsync(clinic);
        await h.SyncAsync(office);
        Limit(h, office, "jo", site, Modalities.CT);
        h.As(office, () =>
        {
            var jo = UserManager.GetUsers().Single(u => u.Username == "jo");
            jo.FirstName = "Josephine";
            UserManager.UpdateUser(jo);
            var own = EquipmentManager.GetUnit(ct)!;
            own.Room = "Office 1";
            Assert.True(EquipmentManager.EditUnit(own));
            UnitDownMarks.Answer(ct, SiteReportWrites.Confirmed, null, Person(h, office, SyncHarness.AdminUsername), DateTime.Now);
        });
        await h.SyncAsync(office);
        await h.SyncAsync(laptop);

        var conflicts = SyncConflictList.For(laptop.Context.ConnectionString, null, isAdministrator: true).Where(c => c.TableName is "Users" or "Units").ToList();
        Assert.Equal(["Units", "Users"], conflicts.Select(c => c.TableName).Order());
        foreach (var conflict in conflicts)
            Assert.Null(h.As(laptop, () => SyncConflictActions.UseThisVersion(laptop.Context.ConnectionString, laptop.Context.AssetsRoot, conflict, SyncHarness.AdminUsername)));
        await h.SyncAllAsync();

        foreach (var at in new[] { office, laptop })
        {
            Assert.Equal(("Joanna", ClientArea.Store([Modalities.CT])), (Person(h, at, "jo").FirstName, Person(h, at, "jo").ClientModalities));
            Assert.Equal("Laptop 7", Scalar(at, "SELECT Room FROM Units WHERE Uid = $u", ("$u", unit)));
            Assert.Equal(UnitServiceStatus.OutOfService, Scalar(at, "SELECT ServiceStatus FROM Units WHERE Uid = $u", ("$u", unit)));
        }
        Assert.Equal("SN-CT", Serials(clinic));
    }

    [Fact]
    public async Task A_sites_reports_reach_the_practice_and_the_answers_come_back()
    {
        using var h = new SyncHarness();
        var (office, clinic, site, ct, _) = await OfficeAndClinicAsync(h);
        var other = await h.AddClientAsync(office, "Other contact", "kim", site);
        h.SignSession(office, Scalar(office, "SELECT Uid FROM TestSessions WHERE UnitID = $u", ("$u", ct))!, "Dr Test");
        h.As(office, () => ReportDeliveries.MarkSent(TestManager.GetSessions(ct).Single().Id!.Value, DateTime.Today));
        await h.SyncAsync(office);
        await h.SyncAsync(clinic);
        var jo = Person(h, clinic, "jo");
        var uid = Scalar(office, "SELECT Uid FROM Units WHERE SerialNumber = 'SN-CT'");
        int AtClinic(string table, string where) => (int)Count(clinic, $"SELECT ID FROM {table} WHERE {where}");
        h.As(clinic, () =>
        {
            UnitDownMarks.MarkAsClient(AtClinic("Units", $"Uid = '{uid}'"), SiteReportWrites.Down, "No X-rays", DateTime.Now);
            ClientRequests.ReportUnitChange(AtClinic("Sites", "1 = 1"), SiteReportWrites.UnitAdded, null, new ReportedUnit(Modalities.CT, "Example", "Vision 2", "SN-NEW", "4"),
                DateTime.Today, "New room", DateTime.Now);
        }, jo);
        await h.SyncAsync(clinic);
        await h.SyncAsync(office);

        // The practice sees who and what; nothing in the register changed by itself.
        var admin = Person(h, office, SyncHarness.AdminUsername);
        var mark = h.As(office, () => UnitDownMarks.Current()[ct], admin);
        Assert.Equal((UnitDownState.ReportedDown, "No X-rays"), (mark.State, mark.Mark.Note));
        Assert.Contains("jo", mark.Mark.By);
        Assert.True(h.As(office, () => EquipmentManager.GetUnit(ct)!.IsInService));
        Assert.Equal("SN-CT,SN-XR", Serials(office));
        var request = h.As(office, () => ClientRequests.Open().Single(r => r.Kind == SiteReportWrites.UnitAdded), admin);
        h.As(office, () =>
        {
            ClientRequests.AcceptUnitChange(request.Id, admin, DateTime.Now);
            UnitDownMarks.Answer(ct, SiteReportWrites.Confirmed, "We come on Monday", admin, DateTime.Now);
        }, admin);
        await h.SyncAsync(office);
        await h.SyncAsync(clinic);

        Assert.Equal("SN-CT,SN-NEW,SN-XR", Serials(clinic));
        Assert.Equal(SiteReportWrites.Accepted, Scalar(clinic, "SELECT Status FROM ClientRequests"));
        Assert.Equal("We come on Monday", Scalar(clinic, "SELECT Note FROM UnitDownMarks WHERE Kind = $k", ("$k", SiteReportWrites.Confirmed)));

        // The second contact of the site: the unit's state, but nobody's rating but its own.
        await h.SyncAsync(other);
        Assert.Equal(2, Count(other, "SELECT COUNT(*) FROM UnitDownMarks"));
        var session = AtClinic("TestSessions", $"UnitID = {AtClinic("Units", $"Uid = '{uid}'")}");
        h.As(clinic, () => ReportDeliveries.AcknowledgeAsClient(session, DateTime.Now), jo);
        h.As(clinic, () => VisitRatings.Rate(session, 2, "Late", DateTime.Now), jo);
        await h.SyncAsync(clinic);
        await h.SyncAsync(office);
        await h.SyncAsync(other);
        Assert.Equal(1, Count(office, "SELECT COUNT(*) FROM VisitRatings WHERE Stars = 2"));
        Assert.Equal(0, Count(other, "SELECT COUNT(*) FROM VisitRatings"));
        Assert.Equal("", Scalar(clinic, "SELECT group_concat(TableName || ' ' || COALESCE(Reason, '')) FROM SyncConflicts") ?? "");
    }

    [Fact]
    public async Task Two_contacts_with_other_limits_and_a_physicist_share_one_computer()
    {
        using var h = new SyncHarness();
        var (office, shared, site, _, _) = await OfficeAndClinicAsync(h);
        h.As(office, () =>
        {
            UserManager.SaveAccount(new User { Username = "kim", FirstName = "Kim", LastName = "X", AccessLevel = AccessLevels.Client, ClientModalities = ClientArea.Store([Modalities.XRayRoom]) }, "local-password-1", [site], null, false);
            UserManager.SaveAccount(new User { Username = "pat", FirstName = "Pat", LastName = "X", AccessLevel = AccessLevels.Physicist }, "local-password-1", [], null, false);
        }, Person(h, office, SyncHarness.AdminUsername));
        Limit(h, office, "jo", site, Modalities.CT);
        await h.SyncAsync(office);
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        foreach (var name in new[] { "kim", "pat" })
            accounts.SetPassword(accounts.FindByUserUid(Scalar(office, "SELECT Uid FROM Users WHERE Username = $u", ("$u", name))!)!.AccountUid, PasswordHasher.Hash(SyncHarness.ServicePassword, 1000));

        async Task<string> SeesAsync(string name, int level)
        {
            shared.Context = shared.Context with { Account = name, LocalAccessLevel = level };
            await h.SignInAsync(shared, name);
            using (var connection = shared.Open()) SyncStore.SetSessionAccount(connection, name);
            await h.SyncAsync(shared);
            var user = Person(h, shared, name);
            return h.As(shared, () => string.Join(",", EquipmentManager.GetUnits().Select(u => u.SerialNumber).Order()), user);
        }

        for (var round = 0; round < 2; round++)
        {
            Assert.Equal("SN-CT", await SeesAsync("jo", AccessLevels.Client));
            Assert.Equal("SN-XR", await SeesAsync("kim", AccessLevels.Client));
            Assert.Equal("SN-CT,SN-XR", await SeesAsync("pat", AccessLevels.Physicist));
            Assert.Equal(2, Sessions(shared));
        }
        Assert.Equal(0, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE Deleted = 1"));
    }

    /// <summary>The limit and the status that the service kept come with the answer: a second edit before the next pull does not undo them.</summary>
    [Fact]
    public async Task A_second_edit_before_the_pull_undoes_neither_the_limit_nor_the_status_that_staff_gave()
    {
        using var h = new SyncHarness();
        var (office, clinic, site, ct, _) = await OfficeAndClinicAsync(h);
        Limit(h, office, "jo", site, Modalities.XRayRoom, Modalities.CT);
        await h.SyncAsync(office);
        var laptop = await h.AddAsync("Laptop");
        await h.SyncAsync(laptop);
        h.As(clinic, () => UnitDownMarks.MarkAsClient((int)Count(clinic, "SELECT ID FROM Units WHERE SerialNumber = 'SN-CT'"), SiteReportWrites.Down, "No X-rays", DateTime.Now), Person(h, clinic, "jo"));
        await h.SyncAsync(clinic);
        await h.SyncAsync(office);
        Limit(h, office, "jo", site, Modalities.CT);
        h.As(office, () => UnitDownMarks.Answer(ct, SiteReportWrites.Confirmed, null, Person(h, office, SyncHarness.AdminUsername), DateTime.Now));
        await h.SyncAsync(office);
        await Later();

        void Edit(string name, string room) => h.As(laptop, () =>
        {
            var jo = UserManager.GetUsers().Single(u => u.Username == "jo");
            jo.FirstName = name;
            UserManager.UpdateUser(jo);
            var own = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-CT");
            own.Room = room;
            Assert.True(EquipmentManager.EditUnit(own));
        });
        Edit("Joanna", "Laptop 7");
        laptop.Interceptor.Faults = (request, _) => request.RequestUri?.AbsolutePath == "/sync/pull" ? Fault.BeforeSend : Fault.None;
        await h.SyncAsync(laptop, expectSuccess: false);
        laptop.Interceptor.Faults = null;
        await Later();
        Edit("Johanna", "Laptop 8");
        await h.SyncAllAsync();

        foreach (var at in new[] { office, laptop })
        {
            Assert.Equal(("Johanna", ClientArea.Store([Modalities.CT])), (Person(h, at, "jo").FirstName, Person(h, at, "jo").ClientModalities));
            Assert.Equal(("Laptop 8", UnitServiceStatus.OutOfService), (Scalar(at, "SELECT Room FROM Units WHERE SerialNumber = 'SN-CT'"), Scalar(at, "SELECT ServiceStatus FROM Units WHERE SerialNumber = 'SN-CT'")));
        }
    }
}
