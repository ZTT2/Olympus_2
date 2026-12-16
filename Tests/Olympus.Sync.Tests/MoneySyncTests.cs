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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task After_a_restore_every_invoice_that_was_issued_keeps_its_number(bool draftsInTheBackup)
    {
        using var h = new SyncHarness();
        var (a, b) = (await ComputerAsync(h, "A"), await ComputerAsync(h, "B"));
        h.AddSite(a, "North");
        h.AddSite(a, "South");
        await h.SyncAllAsync();
        var backup = h.SnapshotService();
        var first = h.As(a, () => Invoices.SaveDraft(Draft(Site(a, "North"))));
        var second = h.As(b, () => Invoices.SaveDraft(Draft(Site(b, "South"), 900m)));
        if (draftsInTheBackup)
        {
            await h.SyncAllAsync();
            backup = h.SnapshotService();
        }

        h.As(a, () => Invoices.Issue(first));
        await h.SyncAllAsync();
        h.As(b, () => Invoices.Issue(second));
        await h.SyncAllAsync();
        Assert.Equal(("INV-0001", "INV-0002"), (h.As(a, () => Invoices.Get(first)!.NumberText), h.As(b, () => Invoices.Get(second)!.NumberText)));   // the clients have them

        h.RestoreService(backup);
        await h.SyncAsync(b);   // the other order
        await h.SyncAsync(a);
        await h.SyncAllAsync();
        Assert.Equal(("INV-0001", "INV-0002"), (h.As(a, () => Invoices.Get(first)!.NumberText), h.As(b, () => Invoices.Get(second)!.NumberText)));
        foreach (var at in new[] { a, b })
        {
            Assert.Equal([(1, 850m), (2, 900m)], h.As(at, () => Invoices.All().Select(i => (i.Number!.Value, i.Totals.Total)).Order().ToArray()));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncConflicts WHERE Dismissed = 0") + Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox"));
        }

        var third = h.As(a, () => Invoices.Issue(Invoices.SaveDraft(Draft(Site(a, "North"), 10m, visit: false)))).Id;
        await h.SyncAllAsync();
        Assert.Equal("INV-0003", h.As(a, () => Invoices.Get(third)!.NumberText));
    }

    [Fact]
    public async Task A_number_that_went_to_another_invoice_after_a_restore_is_a_conflict_and_a_new_number_is_possible()
    {
        using var h = new SyncHarness();
        var (a, b) = (await ComputerAsync(h, "A"), await ComputerAsync(h, "B"));
        h.AddSite(a, "North");
        await h.SyncAllAsync();
        var backup = h.SnapshotService();
        var lost = h.As(a, () => Invoices.Issue(Invoices.SaveDraft(Draft(Site(a, "North"), visit: false)))).Id;
        await h.SyncAsync(a);
        h.As(a, () => Invoices.MarkSent(lost, Day));
        await h.SyncAsync(a);
        h.RestoreService(backup);
        h.As(b, () => Invoices.Issue(Invoices.SaveDraft(Draft(Site(b, "North"), 30m, visit: false))));
        await h.SyncAsync(b);   // b got number 1 before a came back
        await h.SyncAsync(a);

        Assert.Equal("INV-0001", h.As(a, () => Invoices.Get(lost)!.NumberText));   // not changed in silence
        var conflict = Assert.Single(h.As(a, () => SyncConflictList.For(a.Context.ConnectionString, "admin", true)));
        Assert.Contains("this number", new Olympus_2.ViewModels.SyncConflictRow(conflict, TimeZoneInfo.Utc, false).Explanation);
        h.As(a, () =>
        {
            Invoices.BackToDraft(lost);
            Assert.Null(Invoices.Get(lost)!.Number);
            var history = AuditTrail.For(Invoices.Entity, lost.ToString());   // the number and the mark that a client's copy may have
            Assert.Contains(history, e => e is { Field: "Number", OldValue: "INV-0001" } && string.IsNullOrEmpty(e.NewValue));
            Assert.Contains(history, e => e.Field == "Sent" && e.OldValue == Day.ToString("yyyy-MM-dd") && string.IsNullOrEmpty(e.NewValue));
            Invoices.Issue(lost);
        });
        await h.SyncAllAsync();
        Assert.Equal("INV-0002", h.As(a, () => Invoices.Get(lost)!.NumberText));
        Assert.Throws<ArgumentException>(() => h.As(a, () => Invoices.BackToDraft(lost)));
        Assert.Equal([1, 2], h.As(b, () => Invoices.All().Select(i => i.Number!.Value).Order().ToArray()));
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
    public async Task An_invoice_is_marked_paid_after_its_agreement_is_deleted_and_its_two_sites_are_merged()
    {
        using var h = new SyncHarness();
        var (a, b) = (await ComputerAsync(h, "A"), await ComputerAsync(h, "B"));
        h.AddSite(a, "North");
        h.AddSite(a, "South");
        await h.SyncAllAsync();
        var (north, south) = (Site(a, "North"), Site(a, "South"));
        var agreement = h.As(a, () => Agreement(north));
        var id = h.As(a, () => Invoices.Issue(Invoices.SaveDraft(Draft(north) with
        {
            AgreementId = agreement,
            Lines = [new MoneyLine("CT at North", 1, 850m, VisitDay: Day, SiteId: north), new MoneyLine("CT at South", 1, 100m, VisitDay: Day, SiteId: south)]
        }))).Id;
        await h.SyncAllAsync();
        h.As(a, () => ServiceAgreements.Delete(agreement));
        h.As(a, () => Invoices.MarkSent(id, Day.AddDays(1)));
        await h.SyncAllAsync();
        h.As(a, () => RecordMerges.Merge(MergeKind.Site, north, south, new Dictionary<string, MergeTake>()));
        await h.SyncAllAsync();
        h.As(a, () => Invoices.MarkPaid(id, Day.AddDays(9), "Transfer 12"));
        await h.SyncAllAsync();
        Assert.Equal(0, Fixtures.Count(a, "SELECT COUNT(*) FROM SyncConflicts"));
        foreach (var at in new[] { a, b })
        {
            var invoice = h.As(at, () => Invoices.All().Single());
            Assert.Equal((Day.AddDays(1), Day.AddDays(9), 950m), (invoice.SentDate, invoice.PaidDate, invoice.Totals.Total));
        }
    }

    [Fact]
    public async Task A_conflict_with_prices_is_not_listed_for_an_account_that_may_not_see_them_and_leaves_the_computer()
    {
        using var h = new SyncHarness();
        var at = await ComputerAsync(h, "A");
        h.As(at, () => UserManager.SaveAccount(new User { Username = "pat", FirstName = "Pat", LastName = "X", AccessLevel = AccessLevels.Physicist }, "local-password-1", [], null, false));
        await h.SyncAllAsync();
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        accounts.SetPassword(accounts.FindByUserUid(Fixtures.Scalar(at, "SELECT Uid FROM Users WHERE Username = 'pat'")!)!.AccountUid, PasswordHasher.Hash(SyncHarness.ServicePassword, 1000));
        var pat = Person(h, at, "pat");
        using (var connection = at.Open())   // recorded by a run of pat while the practice let physicists see prices
            foreach (var table in new[] { "Invoices", "Sites" })
                Db.Execute(connection, "INSERT INTO SyncConflicts (Uid, TableName, RowUid, Kind, LocalPayload, CreatedAt, Account) VALUES ($t, $t, $t, 'lost', '{\"row\":{\"ClientName\":\"Secret 850.25\"}}', '2026-11-08T12:00:00Z', 'pat')", ("$t", table));
        await SignInAsync(h, at, pat, AccessLevels.Physicist);
        h.As(at, () =>
        {
            Assert.Equal("Sites", Assert.Single(SyncConflictList.For(at.Context.ConnectionString, "pat", false)).TableName);
            Assert.Equal(1, SyncConflictList.CountFor(at.Context.ConnectionString, "pat", false));
        }, pat);
        await h.SyncAsync(at);
        Assert.Equal("Sites", Fixtures.Scalar(at, "SELECT GROUP_CONCAT(TableName) FROM SyncConflicts WHERE LocalPayload LIKE '%Secret%'"));
    }

    [Fact]
    public async Task The_history_of_an_expense_leaves_a_shared_computer_with_its_person_and_comes_back()
    {
        using var h = new SyncHarness();
        var at = await ComputerAsync(h, "A");
        h.AddSite(at, "North");
        h.As(at, () =>
        {
            foreach (var name in new[] { "pat", "sam" })
                UserManager.SaveAccount(new User { Username = name, FirstName = name, LastName = "X", AccessLevel = AccessLevels.Physicist }, "local-password-1", [], null, false);
        });
        await h.SyncAllAsync();
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        foreach (var name in new[] { "pat", "sam" })
            accounts.SetPassword(accounts.FindByUserUid(Fixtures.Scalar(at, $"SELECT Uid FROM Users WHERE Username = '{name}'")!)!.AccountUid, PasswordHasher.Hash(SyncHarness.ServicePassword, 1000));
        var (pat, sam, admin) = (Person(h, at, "pat"), Person(h, at, "sam"), Person(h, at, SyncHarness.AdminUsername));
        string Held() => Fixtures.Scalar(at, "SELECT COALESCE(GROUP_CONCAT(UserName, ','), '') FROM (SELECT UserName FROM AuditLog WHERE Entity = 'VisitExpense' ORDER BY UserName)")!;
        void Spend() => VisitExpenses.Save(0, Site(at, "North"), Day, ExpenseKind.Hotel, 99m, "USD", null, null);

        await SignInAsync(h, at, pat, AccessLevels.Physicist);
        h.As(at, Spend, pat);
        await h.SyncAsync(at);
        await SignInAsync(h, at, sam, AccessLevels.Physicist);
        h.As(at, Spend, sam);
        h.As(at, () => Assert.All(AuditTrail.Recent().Where(e => e.Entity == VisitExpenses.Entity), e => Assert.Equal("sam", e.UserName)), sam);   // before the first sync already
        await h.SyncAsync(at);
        Assert.Equal("sam", Held());
        await SignInAsync(h, at, pat, AccessLevels.Physicist);
        await h.SyncAsync(at);
        Assert.Equal("pat", Held());
        await SignInAsync(h, at, admin, AccessLevels.Administrator);
        await h.SyncAsync(at);
        Assert.Equal("pat,sam", Held());
        Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncDeleteMarkers"));
    }

    [Fact]
    public async Task The_first_run_of_a_person_fetches_the_history_of_their_own_expenses_that_is_missing_here()
    {
        using var h = new SyncHarness();
        var at = await ComputerAsync(h, "A");
        h.AddSite(at, "North");
        h.As(at, () => UserManager.SaveAccount(new User { Username = "pat", FirstName = "pat", LastName = "X", AccessLevel = AccessLevels.Physicist }, "local-password-1", [], null, false));
        h.As(at, () => VisitExpenses.Save(0, Site(at, "North"), Day, ExpenseKind.Hotel, 99m, "USD", null, null), Person(h, at, "pat"));
        await h.SyncAllAsync();
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        accounts.SetPassword(accounts.FindByUserUid(Fixtures.Scalar(at, "SELECT Uid FROM Users WHERE Username = 'pat'")!)!.AccountUid, PasswordHasher.Hash(SyncHarness.ServicePassword, 1000));
        long Held() => Fixtures.Count(at, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'VisitExpense'");
        Assert.Equal(1, Held());
        using (var connection = at.Open())   // what an earlier pull of this computer did not have
        using (var transaction = Db.BeginWrite(connection))
        {
            Db.Execute(transaction, "INSERT INTO SyncApplying (Id) VALUES (1)");
            Db.Execute(transaction, "DELETE FROM SyncRowState WHERE RowUid IN (SELECT Uid FROM AuditLog WHERE Entity = 'VisitExpense')");
            Db.Execute(transaction, "DELETE FROM AuditLog WHERE Entity = 'VisitExpense'");
            Db.Execute(transaction, "DELETE FROM SyncApplying");
            transaction.Commit();
        }

        await SignInAsync(h, at, Person(h, at, "pat"), AccessLevels.Physicist);
        await h.SyncAsync(at);
        Assert.Equal(1, Held());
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

    /// <summary>The service kept a payment that this computer had not heard of. A second edit on the version of that answer must not take it off.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_second_edit_before_the_pull_does_not_take_the_payment_mark_off(bool savedDuringThePush)
    {
        using var h = new SyncHarness();
        var (a, b) = (await ComputerAsync(h, "A"), await ComputerAsync(h, "B"));
        h.AddSite(a, "North");
        await h.SyncAllAsync();
        var idA = h.As(a, () => Invoices.Issue(Invoices.SaveDraft(Draft(Site(a, "North"))))).Id;
        var agreementA = h.As(a, () => Agreement(Site(a, "North")));
        await h.SyncAllAsync();
        var idB = h.As(b, () => Invoices.All().Single().Id);
        var agreementB = h.As(b, () => ServiceAgreements.All().Single().Id);
        h.As(a, () =>
        {
            Invoices.MarkPaid(idA, Day.AddDays(9), "Transfer 12");
            ServiceAgreements.Renew(agreementA, Day.AddYears(2));
        });
        await h.SyncAsync(a);
        await Fixtures.Later();

        void Title(string title)
        {
            using var connection = b.Open();
            Db.Execute(connection, "UPDATE ServiceAgreements SET Title = $t WHERE ID = $id", ("$t", title), ("$id", agreementB));   // a plain edit of another field
        }

        h.As(b, () => Invoices.MarkSent(idB, Day.AddDays(1)));   // b has not heard of the payment or the renewal
        Title("First edit");
        void Second()
        {
            h.As(b, () => Invoices.MarkSent(idB, Day.AddDays(2)));
            Title("Second edit");
        }

        if (savedDuringThePush)
        {
            b.Interceptor.BeforePush = async () =>
            {
                await Fixtures.Later();
                Second();
            };
            await h.SyncAsync(b);
        }
        else
        {
            b.Interceptor.Faults = (request, _) => request.RequestUri?.AbsolutePath == "/sync/pull" ? Fault.BeforeSend : Fault.None;
            await h.SyncAsync(b, expectSuccess: false);
            b.Interceptor.Faults = null;
            Assert.Equal(Day.AddDays(9), h.As(b, () => Invoices.Get(idB)!.PaidDate));   // with the answer, before any pull
            await Fixtures.Later();
            Second();
        }

        await h.SyncAllAsync();
        foreach (var (at, id, agreement) in new[] { (a, idA, agreementA), (b, idB, agreementB) })
        {
            var invoice = h.As(at, () => Invoices.Get(id)!);
            Assert.Equal((Day.AddDays(2), Day.AddDays(9), "Transfer 12"), (invoice.SentDate, invoice.PaidDate, invoice.PaidReference));
            var kept = h.As(at, () => ServiceAgreements.All().Single(x => x.Id == agreement));
            Assert.Equal(("Second edit", Day.AddYears(2)), (kept.Title, kept.End));
        }
    }

    [Fact]
    public async Task A_refused_document_that_is_void_already_says_that_it_stays_here()
    {
        using var h = new SyncHarness();
        var (a, b) = (await ComputerAsync(h, "A"), await ComputerAsync(h, "B"));
        h.AddSite(a, "North");
        await h.SyncAllAsync();
        var backup = h.SnapshotService();
        var lost = h.As(a, () => Invoices.Issue(Invoices.SaveDraft(Draft(Site(a, "North"), visit: false)))).Id;
        await h.SyncAsync(a);
        h.As(a, () => Invoices.Void(lost, "Twice"));
        await h.SyncAsync(a);
        h.RestoreService(backup);
        h.As(b, () => Invoices.Issue(Invoices.SaveDraft(Draft(Site(b, "North"), 30m, visit: false))));
        await h.SyncAsync(b);   // b got number 1 before a came back
        await h.SyncAsync(a);

        var conflict = Assert.Single(h.As(a, () => SyncConflictList.For(a.Context.ConnectionString, "admin", true)));
        Assert.Contains("stays on this computer only", new Olympus_2.ViewModels.SyncConflictRow(conflict, TimeZoneInfo.Utc, false).Explanation);
        // The service has it as issued: not the number is refused but the void, and the service's version is back on this computer.
        var creditNote = conflict with { Reason = ChangeReason.Duplicate, ServerPayload = conflict.LocalPayload!.Replace("\"Void\"", "\"Issued\"") };
        Assert.StartsWith("Not voided: another invoice bills the visits", new Olympus_2.ViewModels.SyncConflictRow(creditNote, TimeZoneInfo.Utc, false).Explanation);
        var answered = conflict with { TableName = MoneyTables.Quotes, LocalPayload = conflict.LocalPayload!.Replace("\"Void\"", "\"Accepted\"") };
        Assert.Contains("Make a new quote", new Olympus_2.ViewModels.SyncConflictRow(answered, TimeZoneInfo.Utc, false).Explanation);
    }
}
