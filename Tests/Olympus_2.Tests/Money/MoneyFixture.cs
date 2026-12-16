using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Money;

/// <summary>Two sites in two nested site groups, with units, for the tests of agreements and money. Invented data only.</summary>
internal sealed class MoneyFixture : IDisposable
{
    public static readonly DateTime Today = DateTime.Today;

    public TestDatabase Db { get; } = TestDatabase.Create();
    public User Admin { get; }
    public User Physicist { get; }
    public Sites North { get; }
    public Sites South { get; }
    public int NorthId => North.SiteID!.Value;
    public int SouthId => South.SiteID!.Value;
    public int NorthUnit { get; }
    public int SouthUnit { get; }
    public int Group { get; }
    public int Region { get; }

    public MoneyFixture()
    {
        Db.SkipAdminPasswordChange();
        using (var connection = Olympus_2.Data.Db.Open())   // the test database has no AppSettings table (SyncStore adds its Uid)
        {
            Olympus_2.Data.Db.Execute(connection, AppSettings.TableSql);
            Olympus_2.Data.Db.Execute(connection, "ALTER TABLE AppSettings ADD COLUMN Uid TEXT");
        }

        CalendarTaskRepository.EnsureTables();
        Admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = Admin;
        UserManager.SaveAccount(new User { Username = "pat", FirstName = "Pat", LastName = "Example", AccessLevel = AccessLevels.Physicist }, "local-password-1", [], null, false);
        Physicist = UserManager.GetUsers().Single(u => u.Username == "pat");
        (North, var north) = Db.AddSiteAndUnit("North Clinic", "SN-1");
        (South, var south) = Db.AddSiteAndUnit("South Hospital", "SN-2");
        (NorthUnit, SouthUnit) = (north.id!.Value, south.id!.Value);
        Group = HealthSystems.Save(null, "Lakeside Health", null, [SouthId]);
        Region = HealthSystems.Save(null, "North Region", null, [NorthId], Group);
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        Db.Dispose();
    }

    public int Test(int unit, DateTime day, string result = TestStatus.Pass, string status = TestSession.Complete)
    {
        using var c = Olympus_2.Data.Db.Open();
        return (int)Olympus_2.Data.Db.Insert(c, "INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, Physicist) VALUES ($u, 'CT', $d, $s, $r, 'Pat Example')",
            ("$u", unit), ("$d", day.ToIsoDay()), ("$s", status), ("$r", result));
    }

    public static AgreementLine Line(string key, AgreementScope scope = AgreementScope.Any, string? modality = null, int? unit = null, int? times = 1, PricePer per = PricePer.Test, string text = "Annual survey") =>
        new(key, text, scope, modality, unit, times, per);

    /// <summary>An agreement that runs now, for a site or a group, with the price of its one line.</summary>
    public int Agreement(int? site, int? group = null, decimal price = 850.25m, AgreementLine? line = null, DateTime? end = null, string title = "Annual testing") =>
        ServiceAgreements.Save(new ServiceAgreement(0, title, site, group, Today.AddMonths(-6), end ?? Today.AddMonths(6), true, 60, null, null, [line ?? Line("a")], string.Empty), "USD",
            new Dictionary<string, AgreementPrice> { [line?.Key ?? "a"] = new(price, false) });

    public Invoice Draft(decimal price = 100m, DateTime? visit = null, int? site = null) => new()
    {
        ClientName = "North Clinic", SiteId = site ?? NorthId, Currency = "USD", InvoiceDate = Today, DueDate = Today.AddDays(30),
        Lines = [new MoneyLine("Annual survey", 1, price, VisitDay: visit, SiteId: visit is null ? null : site ?? NorthId)]
    };

    public MoneyClient Client(int? site = null, int? group = null) => MoneyClient.All().Single(c => c.SiteId == site && c.HealthSystemId == group);
}
