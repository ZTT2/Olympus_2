using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The Site Workspace tables on the service (SWS.02, SWS.07, SWS.14): one access card per site and one test rule per site and
/// modality (natural keys with a link column compare by the linked Uid), who pulls which of them, and who may push them.
/// </summary>
public sealed class SiteWorkspaceSyncTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _siteA = NewUid(), _siteB = NewUid(), _contact = NewUid(), _access = NewUid(), _rule = NewUid();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator))).Status);
        var response = await _admin.PushAsync(Site(_siteA, "A"), Site(_siteB, "B"),
            Up("SiteContacts", _contact, Row(("SiteID", Link(_siteA)), ("Name", "Pat"), ("Role", "RSO"), ("Receives", "Reports, Billing"))),
            Access(_access, _siteA, "4821"), Rule(_rule, _siteA, "CT", 12));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
    }

    private async Task<SyncDriver> AccountAsync(string name, string level, params string[] sites)
    {
        _s.AddAccount(name, level);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(NewUid(), name, level, sites))).Status);
        return new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC"));
    }

    private static PushChange Access(string uid, string site, string doorCodes) =>
        Up("SiteAccess", uid, Row(("SiteID", Link(site)), ("Parking", "Lot B"), ("DoorCodes", doorCodes), ("ModifiedDate", "2026-12-11")));

    private static PushChange Rule(string uid, string site, string? modality, int months) =>
        Up("SiteTestRules", uid, Row(("SiteID", Link(site)), ("Modality", modality), ("IntervalMonths", months), ("ModifiedDate", "2026-12-11")));

    [Fact]
    public void A_natural_key_with_a_link_column_compares_by_the_linked_uid()
    {
        var table = SyncSchema.Find("SiteTestRules")!;
        var a = RowDerivation.NaturalKey(table, Row(("SiteID", Link("site-a")), ("Modality", "CT")));
        var b = RowDerivation.NaturalKey(table, Row(("SiteID", Link("site-b")), ("Modality", "CT")));
        Assert.NotNull(a);
        Assert.NotEqual(a, b);
        Assert.Equal(a, RowDerivation.NaturalKey(table, Row(("SiteID", Link("site-a")), ("Modality", " ct "))));
        Assert.Equal(new[] { "SiteID" }, SyncSchema.Find("SiteAccess")!.NaturalKey);
    }

    [Fact]
    public async Task A_second_access_card_or_rule_for_the_same_site_and_modality_is_a_duplicate_and_another_site_is_not()
    {
        await SetUpAsync();
        var card = await _admin.PushOneAsync(Access(NewUid(), _siteA, "0000"));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Duplicate), (card.Status, card.Reason));
        var rule = await _admin.PushOneAsync(Rule(NewUid(), _siteA, "CT", 6));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Duplicate), (rule.Status, rule.Reason));

        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Access(NewUid(), _siteB, "0000"))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Rule(NewUid(), _siteB, "CT", 6))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Rule(NewUid(), _siteA, null, 24))).Status);   // every modality
    }

    [Fact]
    public async Task A_trainee_pulls_no_access_card_or_rules()
    {
        await SetUpAsync();
        var trainee = await AccountAsync("trainee", AccessLevel.Trainee);
        var pulled = await trainee.PullAllAsync();
        Assert.DoesNotContain(pulled, c => c.Table is "SiteAccess" or "SiteTestRules" && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task A_client_pulls_its_sites_rules_and_contacts_without_who_receives_what_and_never_the_access_card()
    {
        await SetUpAsync();
        var client = await AccountAsync("cli", AccessLevel.Client, _siteA);
        var pulled = (await client.PullAllAsync()).Where(c => c.Op == SyncOp.Upsert).ToList();
        Assert.Contains(pulled, c => c.Uid == _rule);
        Assert.DoesNotContain(pulled, c => c.Table == "SiteAccess");
        var contact = Assert.Single(pulled, c => c.Uid == _contact).Row!;
        Assert.Equal("Pat", contact["Name"]!.GetValue<string>());
        Assert.False(contact.ContainsKey("Receives"));

        // Staff pull the contact whole.
        var staff = (await _admin.PullAllAsync()).Single(c => c.Uid == _contact);
        Assert.Equal("Reports, Billing", staff.Row!["Receives"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_client_push_of_a_site_rule_or_access_card_is_refused()
    {
        await SetUpAsync();
        var client = await AccountAsync("cli", AccessLevel.Client, _siteA);
        var rule = await client.PushOneAsync(Rule(NewUid(), _siteA, "MR", 6));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (rule.Status, rule.Reason));
        var card = await client.PushOneAsync(Access(NewUid(), _siteB, "1111"));
        Assert.Equal(ChangeStatus.Rejected, card.Status);
    }
}
