using System.Linq;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using Avalonia.Headless.XUnit;
using Xunit;


namespace Olympus_2.Tests.Services;

public class SiteDuplicatesTests
{
    private static Sites Site(int id, string name, string a1, string zip = "99501") =>
        new() { SiteID = id, Name = name, AddressLine1 = a1, City = "Anchorage", ZIP = zip };

    [Theory]
    [InlineData("12 North Main Street.", "12 N Main St")]
    [InlineData("500  Oak Road", "500 oak rd")]
    [InlineData("9 Elm Ave", "9 Elm Avenue")]
    public void Short_forms_and_punctuation_match(string a, string b) => Assert.Equal(SiteDuplicates.Normalise(a), SiteDuplicates.Normalise(b));

    [Fact]
    public void Same_address_with_another_name_is_a_match()
    {
        var found = SiteDuplicates.Find("New Clinic", "12 Main Street", "99501", new[] { Site(1, "Old Clinic", "12 Main St") });
        Assert.Equal("Same address", Assert.Single(found).Reason);
    }

    [Fact]
    public void Same_address_in_another_zip_is_not_a_match() =>
        Assert.Empty(SiteDuplicates.Find("New Clinic", "12 Main Street", "10001", new[] { Site(1, "Old Clinic", "12 Main St") }));

    [Fact]
    public void Similar_names_match_and_different_names_do_not()
    {
        var sites = new[] { Site(1, "St. Mary's Medical Center", "1 A St"), Site(2, "Riverside Imaging", "2 B St") };
        var found = SiteDuplicates.Find("Saint Marys Medical Centre", "99 Z Rd", "99501", sites);
        Assert.Equal(1, Assert.Single(found).Site.SiteID);
        Assert.Empty(SiteDuplicates.Find("Harbor Radiology", "99 Z Rd", "99501", sites));
    }

    [Fact]
    public void The_edited_site_is_skipped() =>
        Assert.Empty(SiteDuplicates.Find("A Clinic", "1 Main St", "99501", new[] { Site(1, "A Clinic", "1 Main St") }, editingId: 1));

    [Fact]
    public void Exact_name_is_flagged_as_same_name() =>
        Assert.True(SiteDuplicates.Find("a clinic", "5 Other Rd", "99501", new[] { Site(1, "A Clinic", "1 Main St") }).Single().SameName);

    [Fact]
    public void The_add_site_dialog_shows_a_match_first_and_add_anyway_saves()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Harbor Clinic", "SN-DUP");
        var add = new SiteEditorViewModel(new DialogManager(), null)
        {
            FacilityName = "F", Name = "Different Name", Al1 = "7 Pine St", City = "Anchorage", State = "Alaska", Zip = "99501", Shortcode = "DN"
        };
        var existing = EquipmentManager.GetSites().Single();
        add.Al1 = existing.AddressLine1;
        add.Zip = existing.ZIP;
        add.SaveCommand.Execute(null);
        Assert.True(add.HasDuplicateMatches);
        Assert.True(add.CanAddAnyway);
        Assert.Single(EquipmentManager.GetSites());
        add.AddAnywayCommand.Execute(null);
        Assert.Equal(2, EquipmentManager.GetSites().Count);
    }
}
