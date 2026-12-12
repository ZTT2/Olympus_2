using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The Site Workspace ideas: a site's access and rules card (SWS.02), pinned unit notes (SWS.03), Copy Summary (SWS.04), site test
/// rules (SWS.07), the forecast month rule (SWS.08), unit trends (SWS.10) and who receives which notice (SWS.14).
/// </summary>
public class SiteWorkspaceIdeasTests
{
    private static readonly DateTime Today = new(2026, 12, 11);

    [Fact]
    public void Access_card_saves_replaces_reads_room_windows_and_goes_with_the_site()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = TestUsers.AddAccount("sws-admin", AccessLevels.Administrator);
        var (site, _) = db.AddSiteAndUnit();
        var id = site.SiteID!.Value;
        Assert.True(SiteAccess.For(id).IsEmpty);

        SiteAccess.Save(new SiteAccessInfo(id, "Lot B", null, "Lead apron", null, null, "4821", "CT 2: after 17:00\nEvery day 07:00-09:00"));
        var read = SiteAccess.For(id);
        Assert.Equal("Lot B", read.Parking);
        Assert.Equal(4, read.Lines().Count);
        var windows = read.RoomWindows();
        Assert.Equal("after 17:00", SiteAccess.WindowFor(windows, "CT 2"));
        Assert.Equal("Every day 07:00-09:00", SiteAccess.WindowFor(windows, "MRI"));

        SiteAccess.Save(new SiteAccessInfo(id, "Lot C", null, null, null, null, null, null));
        Assert.Equal("Lot C", SiteAccess.For(id).Parking);
        Assert.Null(SiteAccess.For(id).DoorCodes);
        Assert.NotNull(SiteAccess.Problem(new SiteAccessInfo(id, new string('x', SiteAccess.MaxLength + 1), null, null, null, null, null, null)));
    }

    [Fact]
    public void Pinned_notes_belong_to_their_unit_and_only_the_author_or_an_administrator_unpins()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = TestUsers.AddAccount("sws-admin", AccessLevels.Administrator);
        var dana = TestUsers.AddAccount("sws-dana", AccessLevels.Physicist);
        var lee = TestUsers.AddAccount("sws-lee", AccessLevels.Physicist);
        GlobalConfig.currentUser = dana;
        var (_, unit) = db.AddSiteAndUnit();
        var id = unit.id!.Value;

        Assert.NotNull(UnitNotes.Problem(" "));
        Assert.NotNull(UnitNotes.Problem(new string('x', UnitNotes.MaxLength + 1)));
        var note = UnitNotes.Pin(id, "  Table drifts: use the second phantom ", dana);
        var notes = UnitNotes.Pinned(new[] { id, id + 99 });
        Assert.Equal("Table drifts: use the second phantom", Assert.Single(notes).Body);
        Assert.Single(UnitNotes.Of(notes, id));
        Assert.Empty(UnitNotes.Of(notes, id + 99));

        Assert.Throws<UnauthorizedAccessException>(() => UnitNotes.Unpin(note.Id, lee));
        UnitNotes.Unpin(note.Id, admin);
        Assert.Empty(UnitNotes.Pinned(new[] { id }));
    }

    [Fact]
    public void Copy_summary_lists_the_set_facts_only()
    {
        var unit = new Units { Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio", SerialNumber = "SN-9", Room = "3" };
        var text = UnitSummaryText.Build(unit, "Test Hospital", null);
        Assert.Contains("Serial number: SN-9", text);
        Assert.Contains("Site: Test Hospital", text);
        Assert.Contains("Last tested: Never", text);
        Assert.DoesNotContain("Local ID", text);
        Assert.DoesNotContain("Next due", text);
    }

    [Fact]
    public void A_site_rule_sets_the_interval_of_its_units_and_a_unit_override_still_wins()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = TestUsers.AddAccount("sws-admin", AccessLevels.Administrator);
        var (site, unit) = db.AddSiteAndUnit();
        var id = site.SiteID!.Value;
        var standard = TestSchedule.Evaluate(unit, TestSchedule.GetIntervals(), Today);
        Assert.Null(standard.SiteRule);

        var rules = new[] { new SiteTestRule(0, id, Modalities.XRayRoom, 6, "Acceptance test on new units", "State rule") };
        Assert.Null(SiteTestRules.Problem(rules));
        SiteTestRules.Save(id, rules);
        var ruled = TestSchedule.Evaluate(unit, TestSchedule.GetIntervals(), Today);
        Assert.Equal(6, ruled.IntervalMonths);
        Assert.Contains("site rule", ruled.IntervalText);
        Assert.Contains("State rule", ruled.DueReason);

        Assert.NotNull(SiteTestRules.Problem(new[] { rules[0], rules[0] with { Reason = "twice" } }));
        Assert.NotNull(SiteTestRules.Problem(new[] { new SiteTestRule(0, id, null, null, null, "nothing") }));

        SiteTestRules.Save(id, Array.Empty<SiteTestRule>());
        Assert.Empty(SiteTestRules.ForSite(id));
        Assert.Equal(standard.IntervalMonths, TestSchedule.Evaluate(unit, TestSchedule.GetIntervals(), Today).IntervalMonths);
    }

    [Fact]
    public void Deleting_a_site_removes_its_access_card_and_rules()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = TestUsers.AddAccount("sws-admin", AccessLevels.Administrator);
        EquipmentManager.AddSite(new Sites { Name = "Empty Site", FacilityName = "Empty Health", AddressLine1 = "2 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501", Shortcode = "ES" });
        var id = EquipmentManager.GetSites().Single(s => s.Name == "Empty Site").SiteID!.Value;
        SiteAccess.Save(new SiteAccessInfo(id, "Lot A", null, null, null, null, null, null));
        SiteTestRules.Save(id, new[] { new SiteTestRule(0, id, null, 12, null, null) });

        EquipmentManager.DeleteSite(id);
        Assert.True(SiteAccess.For(id).IsEmpty);
        Assert.Empty(SiteTestRules.ForSite(id));
    }

    [Fact]
    public void Unit_trends_take_the_newest_judged_tests_and_flag_a_falling_pass_rate()
    {
        var tests = Enumerable.Range(0, 10).Select(i => (UnitId: 1, TestDate: Today.AddMonths(i - 10),
                (SessionResultCount?)new SessionResultCount(i < 7 ? 10 : 10 - (i - 6) * 2, 10, Array.Empty<string>())))
            .Append((2, Today, new SessionResultCount(0, 0, Array.Empty<string>())))
            .ToList();
        var trends = UnitTrends.Build(tests);
        var trend = trends[1];
        Assert.Equal(UnitTrends.Points, trend.PassRates.Count);
        Assert.True(trend.IsFalling);
        Assert.Contains("falling", trend.Tip);
        Assert.False(trends.ContainsKey(2));
        Assert.False(UnitTrends.IsFalling(new[] { 1.0, 1.0, 1.0, 1.0 }));
    }

    [Fact]
    public void Contacts_receive_their_notices_and_the_primary_is_the_fallback()
    {
        var rso = new SiteContact { Name = "Rae", Email = "rae@example.test", Receives = ContactNotices.Join(true, true, false) };
        var billing = new SiteContact { Name = "Bo", Email = "bo@example.test", Receives = ContactNotices.Join(false, false, true) };
        var primary = new SiteContact { Name = "Pat", Email = "pat@example.test", IsPrimary = true };
        var contacts = new[] { rso, billing, primary };

        Assert.Equal("Reports; Follow-ups", rso.Receives);
        Assert.Equal(new[] { rso }, ContactNotices.RecipientsFor(contacts, ContactNotices.Reports));
        Assert.Equal(new[] { billing }, ContactNotices.RecipientsFor(contacts, ContactNotices.Billing));
        Assert.Equal(new[] { primary }, ContactNotices.RecipientsFor(new[] { billing, primary }, ContactNotices.FollowUps));
        Assert.Null(ContactNotices.Normalize("nonsense"));
    }

    [Fact]
    public void A_unit_falls_due_in_each_month_its_interval_comes_round()
    {
        var unit = new Units { Modality = Modalities.XRayRoom, LastTested = Today.AddMonths(-10) };
        var due = TestSchedule.Evaluate(unit, new Dictionary<string, int> { [Modalities.XRayRoom] = 12 }, Today);
        var month = new DateTime(Today.Year, Today.Month, 1);
        Assert.True(Olympus_2.ViewModels.SiteWorkspaceViewModel.DueInMonth(due, month.AddMonths(2), month.AddMonths(3), Today));
        Assert.False(Olympus_2.ViewModels.SiteWorkspaceViewModel.DueInMonth(due, month.AddMonths(3), month.AddMonths(4), Today));
    }
}
