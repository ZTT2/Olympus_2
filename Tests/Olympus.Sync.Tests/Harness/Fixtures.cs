using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus.Sync.Tests.Harness;

/// <summary>Records made through the app's own managers on one installation, and reads of an installation's database, for scenario tests.</summary>
public static class Fixtures
{
    public static int AddSite(this SyncHarness h, Installation at, string name) => h.As(at, () =>
    {
        var site = new Sites
        {
            Name = name, FacilityName = "Test Health", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501",
            Shortcode = name[..Math.Min(3, name.Length)].ToUpperInvariant()
        };
        Assert.True(EquipmentManager.AddSite(site));
        return site.SiteID!.Value;
    });

    public static int AddUnit(this SyncHarness h, Installation at, int siteId, string serial) => h.As(at, () =>
    {
        Assert.True(EquipmentManager.AddUnit(new Units
        {
            SiteID = siteId, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio", SerialNumber = serial, Room = "3",
            Department = "Radiology"
        }));
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial).id!.Value;
    });

    /// <summary>A site with one unit on <paramref name="at"/>; returns the unit's local row ID.</summary>
    public static int AddSiteAndUnit(this SyncHarness h, Installation at, string serial = "SN-1", string site = "North Clinic") =>
        h.AddUnit(at, h.AddSite(at, site), serial);

    public static int UnitId(this SyncHarness h, Installation at, string serial) =>
        h.As(at, () => EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial).id!.Value);

    /// <summary>A test session with results named <paramref name="testIds"/> (values 1, 2, …); returns its local row ID.</summary>
    public static int AddSession(this SyncHarness h, Installation at, int unitId, string notes, string status = TestSession.Draft, params string[] testIds) =>
        h.As(at, () =>
        {
            var session = new TestSession
            {
                UnitId = unitId, UnitType = Modalities.XRayRoom, Physicist = "Dr Test", Notes = notes, Status = status,
                Results = testIds.Select((id, i) => new TestResult
                {
                    TestId = id, TestName = "Test " + id, ResultValue = i + 1, Status = TestStatus.Pass, SortOrder = i
                }).ToList()
            };
            TestManager.SaveSession(session);
            return session.Id!.Value;
        });

    /// <summary>Loads the session with <paramref name="uid"/> on <paramref name="at"/>, changes it and saves it through the manager.</summary>
    public static void EditSession(this SyncHarness h, Installation at, string uid, Action<TestSession> change) => h.As(at, () =>
    {
        var id = (int)Count(at, "SELECT ID FROM TestSessions WHERE Uid = $u", ("$u", uid));
        var session = TestManager.GetSession(id)!;
        change(session);
        TestManager.SaveSession(session);
    });

    public static void SignSession(this SyncHarness h, Installation at, string uid, string by) => h.As(at, () =>
        TestManager.Sign((int)Count(at, "SELECT ID FROM TestSessions WHERE Uid = $u", ("$u", uid)), by, "DABR"));

    public static string? Scalar(Installation at, string sql, params (string, object?)[] parameters)
    {
        using var connection = at.Open();
        return Db.Query(connection, sql, r => r.IsDBNull(0) ? null : Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture), parameters)
            .FirstOrDefault();
    }

    public static long Count(Installation at, string sql, params (string, object?)[] parameters)
    {
        using var connection = at.Open();
        return Db.ScalarLong(connection, sql, parameters);
    }

    public static string Uid(Installation at, string table, long localId) =>
        Scalar(at, $"SELECT Uid FROM {table} WHERE ID = $id", ("$id", localId))!;

    /// <summary>Waits long enough that the next save's change time (SQLite's clock, ms) is later than the last one.</summary>
    public static Task Later() => Task.Delay(20, TestContext.Current.CancellationToken);
}
