using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Money;

namespace Olympus_2.Tests.Money;

/// <summary>Service agreements (Q30): which one counts for a site, what is outside, renewal, who sees prices.</summary>
public sealed class AgreementTests : IDisposable
{
    private readonly MoneyFixture _f = new();
    private static DateTime Today => MoneyFixture.Today;
    public void Dispose() => _f.Dispose();

    [Fact]
    public void The_agreement_of_a_group_counts_for_sites_in_the_groups_below_and_the_nearest_one_wins()
    {
        _f.Agreement(null, _f.Group, title: "Lakeside");
        Assert.Equal("Lakeside", AgreementCoverage.ActiveFor(ServiceAgreements.ForSite(_f.NorthId), Today)!.Title);
        Assert.Equal("Lakeside", AgreementCoverage.ActiveFor(ServiceAgreements.ForSite(_f.SouthId), Today)!.Title);
        _f.Agreement(null, _f.Region, title: "Region");
        Assert.Equal("Region", AgreementCoverage.ActiveFor(ServiceAgreements.ForSite(_f.NorthId), Today)!.Title);
        Assert.Equal("Lakeside", AgreementCoverage.ActiveFor(ServiceAgreements.ForSite(_f.SouthId), Today)!.Title);
        _f.Agreement(_f.NorthId, title: "Own");
        Assert.Equal("Own", AgreementCoverage.ActiveFor(ServiceAgreements.ForSite(_f.NorthId), Today)!.Title);
        Assert.Equal([_f.NorthId, _f.SouthId], _f.Client(group: _f.Group).SiteIds().Order());
    }

    [Fact]
    public void A_test_beyond_the_times_a_year_or_without_a_line_is_shown_as_outside_and_nothing_is_blocked()
    {
        _f.Agreement(_f.NorthId);
        _f.Test(_f.NorthUnit, Today.AddDays(-40));
        var second = _f.Test(_f.NorthUnit, Today.AddDays(-2));
        var test = Assert.Single(AgreementCoverage.OfVisit(_f.NorthId, Today.AddDays(-2)));
        Assert.Equal("The agreement includes 1 a year for this unit. This is number 2.", test.Outside);
        Assert.Null(Assert.Single(AgreementCoverage.OfVisit(_f.NorthId, Today.AddDays(-40))).Outside);

        Assert.Throws<ArgumentException>(() => OutsideWork.MarkTest(second, " "));
        OutsideWork.MarkTest(second, "Second survey after a tube change");
        OutsideWork.MarkVisit(_f.NorthId, Today.AddDays(-2), "Extra visit");
        Assert.Equal(["Extra visit", "Second survey after a tube change"], OutsideWork.OfVisit(_f.NorthId, Today.AddDays(-2)).Select(m => m.Reason).Order());
        Olympus_2.Models.Testing.TestManager.DeleteSession(second);
        Assert.Equal("Extra visit", Assert.Single(OutsideWork.OfVisit(_f.NorthId, Today.AddDays(-2))).Reason);
        Assert.Equal(1, Db.CountRows("OutsideWork"));
        OutsideWork.ClearVisit(_f.NorthId, Today.AddDays(-2));
        Assert.Equal(0, Db.CountRows("OutsideWork"));
    }

    [Fact]
    public void An_agreement_warns_in_its_notice_period_until_it_is_renewed_or_followed()
    {
        var id = _f.Agreement(_f.NorthId, end: Today.AddDays(30));
        Assert.Equal(id, Assert.Single(ServiceAgreements.Renewing(Today)).Id);
        Assert.Contains("in 30 days", ServiceAgreements.Get(id)!.RenewalText(Today));
        ServiceAgreements.Renew(id, Today.AddYears(1));
        Assert.Empty(ServiceAgreements.Renewing(Today));
        Assert.NotNull(ServiceAgreements.Prices(id)!.For("a"));
    }

    [Fact]
    public void An_editor_that_was_open_during_a_renewal_keeps_it()
    {
        var id = _f.Agreement(_f.NorthId, end: Today.AddDays(30));
        var opened = ServiceAgreements.Get(id)!;
        ServiceAgreements.Renew(id, Today.AddYears(1));
        ServiceAgreements.Save(opened with { Title = "New name" }, "USD", null, opened);
        Assert.Equal(("New name", Today.AddYears(1)), (ServiceAgreements.Get(id)!.Title, ServiceAgreements.Get(id)!.End));
    }

    [Fact]
    public void A_physicist_reads_the_agreement_but_no_price_and_changes_nothing_until_an_administrator_allows_to_see()
    {
        var id = _f.Agreement(_f.NorthId);
        var invoice = Invoices.SaveDraft(_f.Draft());
        GlobalConfig.currentUser = _f.Physicist;
        Assert.Equal("Annual testing", Assert.Single(ServiceAgreements.All()).Title);
        Assert.Null(ServiceAgreements.Prices(id));
        Assert.Empty(Invoices.All());
        Assert.Empty(Quotes.All());
        Assert.DoesNotContain(AuditTrail.Recent(), e => e.Entity == Invoices.Entity);
        Assert.Throws<UnauthorizedAccessException>(() => _f.Agreement(_f.SouthId));
        Assert.Throws<UnauthorizedAccessException>(() => (MoneySettings.Load() with { PhysicistsSeePrices = true }).Save());

        GlobalConfig.currentUser = _f.Admin;
        (MoneySettings.Load() with { PhysicistsSeePrices = true }).Save();
        GlobalConfig.currentUser = _f.Physicist;
        Assert.Equal(850.25m, ServiceAgreements.Prices(id)!.For("a")!.Price);
        Assert.Equal(invoice, Assert.Single(Invoices.All()).Id);
        Assert.Throws<UnauthorizedAccessException>(() => Invoices.Issue(invoice));
    }

    [Fact]
    public void Clients_and_trainees_get_nothing()
    {
        _f.Agreement(_f.NorthId);
        Invoices.SaveDraft(_f.Draft());
        foreach (var level in new[] { AccessLevels.Client, AccessLevels.Trainee })
        {
            GlobalConfig.currentUser = new User { UserId = 99, Username = "x", AccessLevel = level };
            Assert.Empty(ServiceAgreements.All());
            Assert.Empty(Invoices.All());
            Assert.Empty(MoneyClient.All());
            Assert.Empty(VisitExpenses.Between(Today.AddYears(-1), Today));
            Assert.Empty(ReplacementPlans.All());
        }
    }

    [Fact]
    public void A_site_and_a_group_with_an_agreement_are_not_deleted()
    {
        _f.Agreement(null, _f.Group);
        Assert.Contains("can't be deleted", Assert.Throws<InvalidOperationException>(() => HealthSystems.Delete(_f.Group)).Message);
        HealthSystems.Delete(_f.Region);
        _f.Agreement(_f.SouthId);
        EquipmentManager.DeleteUnit(_f.SouthUnit);
        Assert.Contains("Archive it instead", Assert.Throws<InvalidOperationException>(() => EquipmentManager.DeleteSite(_f.SouthId)).Message);
    }

    [Fact]
    public void Settings_change_only_what_the_editor_changed()
    {
        var opened = MoneySettings.Load();
        (opened with { PhysicistsSeePrices = true }).Save();   // another administrator's, pulled while the editor was open
        (opened with { Currency = "EUR", TaxLabel = "VAT", TaxRate = 21m }).Save(opened);
        var now = MoneySettings.Load();
        Assert.Equal(("EUR", "VAT", 21m, true), (now.Currency, now.TaxLabel, now.TaxRate, now.PhysicistsSeePrices));
    }
}
