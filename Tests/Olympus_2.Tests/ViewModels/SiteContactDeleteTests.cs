using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>A19-18 (WP-75): deleting a site contact asks first, like the other deletes on the site pages.</summary>
public class SiteContactDeleteTests
{
    [AvaloniaFact]
    public void Delete_asks_first_and_the_contact_stays_until_it_is_confirmed()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var contacts = new SiteContactsViewModel(new DialogManager(), site, readOnly: false);
        contacts.Name = "Ana Ruiz";
        contacts.SaveCommand.Execute(null);
        Assert.Single(contacts.Contacts);

        contacts.DeleteCommand.Execute(null);
        Assert.Single(SiteContacts.ForSite(site.SiteID ?? 0));   // asked, nothing deleted yet
        Assert.Single(contacts.Contacts);
        Assert.False(contacts.Changed && contacts.Contacts.Count == 0);

        contacts.DeleteSelected();                                // what the dialog's Delete button runs
        Assert.Empty(SiteContacts.ForSite(site.SiteID ?? 0));
        Assert.Empty(contacts.Contacts);
    }

    [AvaloniaFact]
    public void A_read_only_dialog_does_not_delete_or_ask()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        SiteContacts.Save(new SiteContact { SiteId = site.SiteID ?? 0, Name = "Ana Ruiz", IsPrimary = true });
        var contacts = new SiteContactsViewModel(new DialogManager(), site, readOnly: true);

        contacts.DeleteSelected();
        Assert.Single(SiteContacts.ForSite(site.SiteID ?? 0));
    }
}
