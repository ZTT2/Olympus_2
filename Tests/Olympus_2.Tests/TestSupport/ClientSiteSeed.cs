using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.TestSupport;

/// <summary>A site with a CT and an MRI unit, an administrator, and client accounts of the site (QoL D2). Invented data.</summary>
public sealed class ClientSiteSeed : IDisposable
{
    public TestDatabase Db { get; } = TestDatabase.Create();
    public User Admin { get; }
    public int Site { get; }
    public Units Ct { get; }
    public Units Mr { get; }

    public ClientSiteSeed()
    {
        Db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        Admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = Admin;
        var (site, unit) = Db.AddSiteAndUnit("Harbor Clinic", "SN-CT");
        Site = site.SiteID!.Value;
        Ct = AddUnit("SN-CT2", "CT", "Optima 660", "1");
        Mr = AddUnit("SN-MR", "MRI", "Signa One", "2");
        EquipmentManager.DeleteUnit(unit.id!.Value);
    }

    public Units AddUnit(string serial, string modality, string model, string room)
    {
        var unit = new Units
        {
            SiteID = Site, Modality = modality, Make = "Example", Model = model, SerialNumber = serial, Room = room, Owner = "Admin",
            ManufactureDate = new DateTime(2020, 1, 1)
        };
        Assert.True(EquipmentManager.AddUnit(unit));
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    public User AddAccount(string username, int level, string? area = null)
    {
        var before = GlobalConfig.currentUser;
        GlobalConfig.currentUser = Admin;
        var id = UserManager.AddUser(new User { Username = username, FirstName = username, LastName = "Example", AccessLevel = level, ClientModalities = area }, "test-pass");
        if (level == AccessLevels.Client) ClientAccess.SetSites(id, [Site]);
        GlobalConfig.currentUser = before;
        return UserManager.GetUser(id)!;
    }

    /// <summary>A signed, complete test of a unit, with a report that was sent (and acknowledged).</summary>
    public int Session(Units unit, DateTime tested, bool sent = true, bool acknowledged = false, string result = "Pass", string physicist = "Admin", bool signed = true)
    {
        using var c = Data.Db.Open();
        Data.Db.Execute(c, """
                           INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, SignedDate, SignedBy, Physicist)
                           VALUES ($unit, $type, $date, 'Complete', $result, $signed, $by, $by)
                           """, ("$unit", unit.id), ("$type", unit.Modality), ("$date", tested.ToString("yyyy-MM-dd")), ("$result", result),
            ("$signed", signed ? tested.AddDays(1).ToString("yyyy-MM-dd") : null), ("$by", physicist));
        var id = (int)Data.Db.ScalarLong(c, "SELECT last_insert_rowid()");
        Data.Db.Execute(c, "UPDATE Units SET LastTested = $d WHERE ID = $u AND (LastTested IS NULL OR LastTested < $d)", ("$d", tested.ToString("yyyy-MM-dd")), ("$u", unit.id));
        if (sent)
            Data.Db.Execute(c, "INSERT INTO ReportDeliveries (SessionID, SentDate, AcknowledgedDate) VALUES ($s, $sent, $ack)", ("$s", id),
                ("$sent", tested.AddDays(2).ToString("yyyy-MM-dd")), ("$ack", acknowledged ? tested.AddDays(3).ToString("yyyy-MM-dd") : null));
        return id;
    }

    public int Visit(int? siteId, int? unitId, DateTime day)
    {
        using var c = Data.Db.Open();
        Data.Db.Execute(c, """
                           INSERT INTO CalendarTasks (Name, StartAt, EndAt, AssignedUserID, CreatedByUserID, CreatedAt, IsScheduled, IsCompleted, SiteID, UnitID)
                           VALUES ('Annual survey', $start, $end, $admin, $admin, $start, 1, 0, $site, $unit)
                           """, ("$start", day.ToString("yyyy-MM-ddT09:00:00")), ("$end", day.ToString("yyyy-MM-ddT12:00:00")), ("$admin", Admin.UserId),
            ("$site", siteId), ("$unit", unitId));
        return (int)Data.Db.ScalarLong(c, "SELECT last_insert_rowid()");
    }

    public void As(User user) => GlobalConfig.currentUser = user;

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        Db.Dispose();
    }
}
