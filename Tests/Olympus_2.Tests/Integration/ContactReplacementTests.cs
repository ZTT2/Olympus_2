using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>Replace a contact everywhere (Q73): the preview names every place, the chosen ones change, and the rest stays.</summary>
public sealed class ContactReplacementTests
{
    private static readonly ContactPerson Rivera = new("J. Rivera", "rivera@north.test", "555 010 1234");
    private static readonly ContactPerson Ortiz = new("Sam Ortiz", "ortiz@north.test", "555 010 9999");

    private sealed record Seed(User Admin, Sites North, Sites South, Sites East, int Issue, int Queued, ExportScheduleStore Store);

    private static Seed Full(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        var (north, unit) = db.AddSiteAndUnit("North Clinic", "SN-1");
        var (south, _) = db.AddSiteAndUnit("South Hospital", "SN-2");
        var (east, _) = db.AddSiteAndUnit("East Imaging", "SN-3");
        SiteContacts.Save(new SiteContact { SiteId = north.SiteID!.Value, Name = "J. Rivera", Email = "Rivera@north.test", Role = "Lead technologist", IsPrimary = true, Receives = "Reports; Messages", Notes = "Back door" });
        SiteContacts.Save(new SiteContact { SiteId = south.SiteID!.Value, Name = "J. Rivera", Email = "rivera@north.test", Receives = "Reports" });
        SiteContacts.Save(new SiteContact { SiteId = south.SiteID!.Value, Name = "Sam Ortiz", Email = "ortiz@north.test", Receives = "Billing" });
        SiteContacts.Save(new SiteContact { SiteId = east.SiteID!.Value, Name = "J. Rivera", Email = "another.rivera@east.test", Receives = "Reports" });   // the same name, another person
        Db.Execute("INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status) VALUES ($u, 'CT', '2026-12-01', 'Complete')", ("$u", unit.id));
        Db.Execute("INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, Responsible, OpenedDate) SELECT MAX(ID), 'noise', 'Noise', 'Major', 'J. Rivera', '2026-12-01' FROM TestSessions");
        Conversations.StartAndSend(north.SiteID!.Value, "Room 2 door", "Message", null, null, "Hello", null, null, DateTime.Now);
        var queued = ScheduledSends.AddEmail("Quarterly list", "See the file.", ["boss@x.test", "rivera@north.test"], DateTime.Now.AddDays(2));
        var store = new ExportScheduleStore(() => Path.Combine(GlobalConfig.appFolder, "replace-" + ExportScheduleStore.FileName));
        store.Save(admin.UserId!.Value, new ExportScheduleState { Schedules = [new ExportSchedule { ListName = "Units", Recipients = ["rivera@north.test"] }, new ExportSchedule { ListName = "Sites", Recipients = ["boss@x.test"] }] });
        return new Seed(admin, north, south, east, Db.Query("SELECT ID FROM TestIssues", r => r.GetInt32(0)).Single(), queued, store);
    }

    private static List<string> Recipients(Seed seed) => seed.Store.Load(seed.Admin.UserId!.Value).Schedules.SelectMany(s => s.Recipients).ToList();

    [Fact]
    public void The_preview_names_every_place_and_counts_the_rules_and_conversations()
    {
        using var db = TestDatabase.Create();
        var seed = Full(db);
        var places = ContactReplacement.Places(Rivera, seed.Admin.UserId!.Value, seed.Store);
        Assert.Equal(["North Clinic", "South Hospital", "Noise", "Units", "Quarterly list"], places.Select(p => p.Title));
        Assert.Equal("Lead technologist · primary contact · receives Reports, Messages · 1 open conversation", places[0].Detail);
        Assert.Equal("J. Rivera is on 2 sites, 3 notice rules, 1 open conversation, 1 open follow-up, 1 export schedule and 1 waiting email.", ContactReplacement.Summary(Rivera, places));
    }

    [Fact]
    public void Every_chosen_place_gets_the_new_person_and_a_person_of_the_same_name_stays()
    {
        using var db = TestDatabase.Create();
        var seed = Full(db);
        var me = seed.Admin.UserId!.Value;
        var dialog = new DialogManager();
        var model = new ReplaceContactViewModel(dialog, Rivera, seed.Admin, seed.Store);
        Assert.Equal("Replace in 9 places", model.PrimaryText);
        Assert.Null(model.TrustNote);
        model.Person = model.People.Single(p => p.Name == "Sam Ortiz");
        model.ReplaceCommand.Execute(null);
        Assert.Null(model.ValidationMessage);
        Assert.Equal("J. Rivera replaced by Sam Ortiz in 9 places", model.ResultText);

        var north = Assert.Single(SiteContacts.ForSite(seed.North.SiteID!.Value));
        Assert.Equal(("Sam Ortiz", "ortiz@north.test", "Lead technologist", true, "Reports; Messages", "Back door"), (north.Name, north.Email, north.Role, north.IsPrimary, north.Receives, north.Notes));
        var south = Assert.Single(SiteContacts.ForSite(seed.South.SiteID!.Value));   // was a contact there already: one row, both notice rules
        Assert.Equal(("Sam Ortiz", "Reports; Billing"), (south.Name, south.Receives));
        Assert.Equal("another.rivera@east.test", Assert.Single(SiteContacts.ForSite(seed.East.SiteID!.Value)).Email);
        Assert.Equal("Sam Ortiz", TestIssues.Get().Single(i => i.Id == seed.Issue).Responsible);
        Assert.Equal("boss@x.test, ortiz@north.test", ScheduledSends.Queue(me).Single(q => q.Id == seed.Queued).Recipients);
        Assert.Equal(["ortiz@north.test", "boss@x.test"], Recipients(seed));
        Assert.Empty(ContactReplacement.Places(Rivera, me, seed.Store));
        Assert.Contains(Models.Audit.AuditTrail.For("SiteContact", north.Id!.Value.ToString()), e => e is { Field: "Email", OldValue: "Rivera@north.test", NewValue: "ortiz@north.test" });
    }

    [Fact]
    public void A_place_without_its_tick_and_the_sends_of_another_account_stay()
    {
        using var db = TestDatabase.Create();
        var seed = Full(db);
        var id = UserManager.AddUser(new User { Username = "phys", FirstName = "Pat", AccessLevel = AccessLevels.Physicist }, "test-pass");
        var phys = UserManager.GetUser(id)!;
        GlobalConfig.currentUser = phys;
        var model = new ReplaceContactViewModel(new DialogManager(), Rivera, phys, seed.Store) { Name = "Lee Park", Email = "park@north.test" };
        Assert.DoesNotContain(model.Places, p => p.Place.Kind is ContactPlaceKind.ExportSchedule or ContactPlaceKind.QueuedEmail);
        Assert.Contains("administrator", model.TrustNote);   // D353: no trust from a physicist's replacement
        model.Places.Single(p => p.Title == "South Hospital").IsSelected = false;
        model.ReplaceCommand.Execute(null);
        Assert.Equal(["Lee Park"], SiteContacts.ForSite(seed.North.SiteID!.Value).Select(c => c.Name));
        Assert.Contains(SiteContacts.ForSite(seed.South.SiteID!.Value), c => c.Name == "J. Rivera");
        Assert.Contains("rivera@north.test", ScheduledSends.Queue(seed.Admin.UserId!.Value).Single().Recipients);
        Assert.Contains("rivera@north.test", Recipients(seed));
    }

    [Fact]
    public void Bad_input_and_accounts_without_the_right_change_nothing()
    {
        using var db = TestDatabase.Create();
        var seed = Full(db);
        var model = new ReplaceContactViewModel(new DialogManager(), Rivera, seed.Admin, seed.Store);
        foreach (var (name, email) in new[] { ("", "a@b.test"), ("Sam", "no address"), ("Sam", ""), ("J. Rivera", "rivera@north.test") })
        {
            (model.Name, model.Email) = (name, email);
            model.ReplaceCommand.Execute(null);
            Assert.NotNull(model.ValidationMessage);
        }

        foreach (var level in new[] { AccessLevels.Client, AccessLevels.Trainee })
        {
            GlobalConfig.currentUser = new User { UserId = 77, Username = "x", AccessLevel = level };
            Assert.Throws<UnauthorizedAccessException>(() => ContactReplacement.Places(Rivera, 77, seed.Store));
            Assert.Throws<UnauthorizedAccessException>(() => ContactReplacement.Replace(Rivera, Ortiz, [new ContactPlace(ContactPlaceKind.Site, "1", "", "")], 77, seed.Store));
        }

        GlobalConfig.currentUser = seed.Admin;
        Assert.Equal(5, ContactReplacement.Places(Rivera, seed.Admin.UserId!.Value, seed.Store).Count);
    }
}
