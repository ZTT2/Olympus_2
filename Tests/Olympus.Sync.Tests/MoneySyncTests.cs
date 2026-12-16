using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Money;
using Olympus_2.Services.Sync;

namespace Olympus.Sync.Tests;

/// <summary>
/// Agreements, prices and invoices between computers (QoL D3): the number comes back from the service, an older edit takes no mark back, and
/// an administrator and a physicist who share one computer.
/// </summary>
public sealed class MoneySyncTests
{
    private static readonly DateTime Day = new(2026, 11, 5);

    /// <summary>A computer that syncs: only then does the service give the numbers. The app makes AppSettings with the suites; the template has none.</summary>
    private static async Task<Installation> ComputerAsync(SyncHarness h, string name)
    {
        var at = await h.AddAsync(name);
        using var connection = at.Open();
        Db.Execute(connection, AppSettings.TableSql);
        SyncStore.EnsureSchema(connection);
        using var transaction = Db.BeginWrite(connection);
        SyncStore.SetState(transaction, "Joined", "1");
        transaction.Commit();
        return at;
    }

    private static User Person(SyncHarness h, Installation at, string username) => h.As(at, () => UserManager.GetUsers().Single(u => u.Username == username));

    private static int Site(Installation at, string name) => (int)Fixtures.Count(at, "SELECT ID FROM Sites WHERE SiteName = $n", ("$n", name));

    private static Invoice Draft(int site, decimal price = 850m, bool visit = true) => new()
    {
        ClientName = "North", SiteId = site, Currency = "USD", InvoiceDate = Day, DueDate = Day.AddDays(30),
        Lines = [new MoneyLine("CT annual survey", 1, price, VisitDay: visit ? Day : null, SiteId: visit ? site : null)]
    };

    private static int Agreement(int site) => ServiceAgreements.Save(new ServiceAgreement(0, "Annual testing", site, null, Day, Day.AddYears(1), true, 60, null, null,
        [new AgreementLine("a", "CT survey", AgreementScope.Modality, "CT", null, 1, PricePer.Test)], ""), "USD", new Dictionary<string, AgreementPrice> { ["a"] = new(850.25m, false) });

    [Fact]
    public async Task An_issued_invoice_gets_its_number_from_the_service_also_when_two_computers_issue()
    {
        using var h = new SyncHarness();
        var (a, b) = (await ComputerAsync(h, "A"), await ComputerAsync(h, "B"));
        h.AddSite(a, "North");
        h.AddSite(a, "South");
        await h.SyncAllAsync();
        var first = h.As(a, () => Invoices.Issue(Invoices.SaveDraft(Draft(Site(a, "North")))));
        var second = h.As(b, () => Invoices.Issue(Invoices.SaveDraft(Draft(Site(b, "South")))));
        Assert.All([first, second], i => Assert.True(i.IsWaitingForNumber && i.NumberText == "Draft"));
        Assert.Throws<ArgumentException>(() => h.As(a, () => Invoices.MarkSent(first.Id, Day)));

        await h.SyncAsync(a);
        Assert.Equal("INV-0001", h.As(a, () => Invoices.Get(first.Id)!.NumberText));   // in the same run
        await h.SyncAllAsync();
        Assert.Equal("INV-0002", h.As(b, () => Invoices.Get(second.Id)!.NumberText));
        Assert.Equal([1, 2], h.As(a, () => Invoices.All().Select(i => i.Number!.Value).Order().ToArray()));
    }

    [Fact]
    public async Task A_visit_that_two_computers_bill_is_on_one_invoice_and_the_other_goes_back_to_a_draft()
    {
        using var h = new SyncHarness();
        var (a, b) = (await ComputerAsync(h, "A"), await ComputerAsync(h, "B"));
        h.AddSite(a, "North");
        await h.SyncAllAsync();
        h.As(a, () => Invoices.Issue(Invoices.SaveDraft(Draft(Site(a, "North")))));
        var late = h.As(b, () => Invoices.Issue(Invoices.SaveDraft(Draft(Site(b, "North"), 900m)))).Id;
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await h.SyncAllAsync();
        Assert.Equal(1, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE TableName = 'Invoices' AND Deleted = 0"));
        Assert.Equal(1, Fixtures.Count(b, "SELECT COUNT(*) FROM SyncConflicts WHERE TableName = 'Invoices' AND Dismissed = 0"));
        h.As(b, () =>   // nothing is lost: it can be put right and issued again
        {
            Assert.True(Invoices.Get(late)!.IsWaitingForNumber);
            Invoices.BackToDraft(late);
            Invoices.SaveDraft(Invoices.Get(late)! with { Lines = [new MoneyLine("Report copy", 1, 900m)] });
            Invoices.Issue(late);
        });
        await h.SyncAsync(b);
        Assert.Equal("INV-0002", h.As(b, () => Invoices.Get(late)!.NumberText));
    }

    [Fact]
    public async Task An_offline_mark_takes_no_other_mark_back_and_both_computers_end_the_same()
    {
        using var h = new SyncHarness();
        var (a, b) = (await ComputerAsync(h, "A"), await ComputerAsync(h, "B"));
        h.AddSite(a, "North");
        await h.SyncAllAsync();
        var idA = h.As(a, () => Invoices.Issue(Invoices.SaveDraft(Draft(Site(a, "North"))))).Id;
        await h.SyncAllAsync();
        var idB = h.As(b, () => Invoices.All().Single().Id);
        h.As(a, () => Invoices.MarkPaid(idA, Day.AddDays(9), "Transfer 12"));
        await h.SyncAsync(a);
        h.As(b, () => Invoices.MarkSent(idB, Day.AddDays(1)));   // b has not heard of the payment
        await h.SyncAsync(b);
        await h.SyncAllAsync();
        foreach (var (at, id) in new[] { (a, idA), (b, idB) })
        {
            var invoice = h.As(at, () => Invoices.Get(id)!);
            Assert.Equal((Day.AddDays(1), Day.AddDays(9), "Transfer 12"), (invoice.SentDate, invoice.PaidDate, invoice.PaidReference));
        }
    }

    [Fact]
    public async Task Use_This_Version_takes_no_mark_back_and_does_not_open_an_issued_invoice()
    {
        using var h = new SyncHarness();
        var (a, b) = (await ComputerAsync(h, "A"), await ComputerAsync(h, "B"));
        h.AddSite(a, "North");
        await h.SyncAllAsync();
        var issued = h.As(a, () => Invoices.Issue(Invoices.SaveDraft(Draft(Site(a, "North"))))).Id;
        var draft = h.As(a, () => Invoices.SaveDraft(Draft(Site(a, "North"), 60m, visit: false)));
        await h.SyncAllAsync();
        string UidOf(int id) => Fixtures.Uid(a, "Invoices", id);
        int OnB(int id) => (int)Fixtures.Count(b, "SELECT ID FROM Invoices WHERE Uid = $u", ("$u", UidOf(id)));

        h.As(b, () =>
        {
            Invoices.MarkSent(OnB(issued), Day.AddDays(1));
            Invoices.SaveDraft(Invoices.Get(OnB(draft))! with { Lines = [new MoneyLine("Changed on B", 1, 70m)] });
        });
        await Fixtures.Later();
        h.As(a, () =>
        {
            Invoices.MarkPaid(issued, Day.AddDays(9), "Transfer 12");
            Invoices.Issue(draft);
        });
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        foreach (var conflict in SyncConflictList.For(b.Context.ConnectionString, null, isAdministrator: true))
            h.As(b, () => SyncConflictActions.UseThisVersion(b.Context.ConnectionString, b.Context.AssetsRoot, conflict, SyncHarness.AdminUsername));
        await h.SyncAllAsync();
        foreach (var at in new[] { a, b })
        {
            var paid = h.As(at, () => Invoices.All().Single(i => i.Number == 1));
            Assert.Equal((Day.AddDays(9), "Transfer 12", "Issued"), (paid.PaidDate, paid.PaidReference, paid.State));
            var second = h.As(at, () => Invoices.All().Single(i => i.Number == 2));
            Assert.Equal((60m, "Issued"), (second.Totals.Total, second.State));
        }
    }

    [Fact]
    public async Task Prices_leave_a_shared_computer_when_a_physicist_uses_it_and_come_back_for_the_administrator()
    {
        using var h = new SyncHarness();
        var at = await ComputerAsync(h, "A");
        h.AddSite(at, "North");
        h.As(at, () => UserManager.SaveAccount(new User { Username = "pat", FirstName = "Pat", LastName = "X", AccessLevel = AccessLevels.Physicist }, "local-password-1", [], null, false));
        await h.SyncAllAsync();
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        accounts.SetPassword(accounts.FindByUserUid(Fixtures.Scalar(at, "SELECT Uid FROM Users WHERE Username = 'pat'")!)!.AccountUid, PasswordHasher.Hash(SyncHarness.ServicePassword, 1000));
        var (admin, pat) = (Person(h, at, SyncHarness.AdminUsername), Person(h, at, "pat"));
        await SignInAsync(h, at, admin, AccessLevels.Administrator);
        h.As(at, () =>
        {
            Agreement(Site(at, "North"));
            Invoices.Issue(Invoices.SaveDraft(Draft(Site(at, "North"))));
        }, admin);
        await h.SyncAsync(at);
        h.As(at, () => Invoices.SaveDraft(Draft(Site(at, "North"), 77m, visit: false)), admin);   // not sent yet

        await SignInAsync(h, at, pat, AccessLevels.Physicist);
        h.As(at, () =>   // before the first sync already: no page reads them
        {
            Assert.Empty(Invoices.All());
            Assert.Null(ServiceAgreements.Prices(ServiceAgreements.All().Single().Id));
            Assert.DoesNotContain(AuditTrail.Recent(), e => MoneyTables.AuditEntitiesWithPrices.Contains(e.Entity));
        }, pat);
        await h.SyncAsync(at);
        Assert.Equal(1, Fixtures.Count(at, "SELECT COUNT(*) FROM ServiceAgreements"));
        Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM AgreementPrices"));
        Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM AgreementPriceLines"));
        Assert.Equal(1, Fixtures.Count(at, "SELECT COUNT(*) FROM Invoices"));   // the unsent draft is the only copy
        Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncDeleteMarkers"));

        await SignInAsync(h, at, admin, AccessLevels.Administrator);
        await h.SyncAsync(at);
        h.As(at, () =>
        {
            Assert.Equal(2, Invoices.All().Count);
            Assert.Equal(850.25m, ServiceAgreements.Prices(ServiceAgreements.All().Single().Id)!.For("a")!.Price);
            Assert.Contains(AuditTrail.Recent(), e => e.Entity == Invoices.Entity);
            (MoneySettings.Load() with { PhysicistsSeePrices = true }).Save();
        }, admin);
        Assert.Equal(2, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE TableName = 'Invoices' AND Deleted = 0"));
        await h.SyncAsync(at);

        await SignInAsync(h, at, pat, AccessLevels.Physicist);
        await h.SyncAsync(at);
        h.As(at, () =>
        {
            Assert.Equal(2, Invoices.All().Count);
            Assert.Throws<UnauthorizedAccessException>(() => Invoices.SaveDraft(Draft(Site(at, "North"), visit: false)));
        }, pat);
    }

    private static async Task SignInAsync(SyncHarness h, Installation at, User user, int level)
    {
        at.Context = at.Context with { Account = user.Username!, LocalAccessLevel = level };
        await h.SignInAsync(at, user.Username!);
        using var connection = at.Open();
        SyncStore.SetSessionAccount(connection, user.Username!);
    }
}
