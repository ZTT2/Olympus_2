using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Resources page after the UI/UX unification (RES-01 to RES-10): header, filters, pills, tabs and linked units.</summary>
public class ResourceUnificationTests
{
    [AvaloniaFact]
    public void The_header_Add_follows_the_tab_and_its_category_and_offers_the_others()
    {
        using var db = TestDatabase.Create();
        var page = new ResourceViewModel();
        var xray = page.Tabs.Single(t => t.Name == ModalityGroup.XRay);
        page.SelectedTab = xray;

        Assert.Equal("Add Reference Model", page.AddText);
        Assert.Same(page.AddCommand, page.HeaderAddCommand);
        Assert.Equal(new[] { "Add Reference Model", "Add X-ray Detector", "Add Document" }, page.AddChoices.Select(c => c.Label));
        Assert.True(page.HasAddChoices);

        xray.SelectedView = ResourceViewModel.ResourcesView;
        Assert.Equal("Add Document", page.AddText);

        page.SelectedTab = page.Tabs.Single(t => t.IsGeneral);
        Assert.Equal("Add Document", page.AddText);
        Assert.False(page.HasAddChoices);   // General has only documents: no menu beside Add
    }

    [AvaloniaFact]
    public void A_client_gets_no_Add_in_the_header()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = new User { UserId = 97, Username = "client.add", FirstName = "Cy", AccessLevel = AccessLevels.Client };
        try
        {
            var page = new ResourceViewModel();
            Assert.Null(page.HeaderAddCommand);
            Assert.Empty(page.AddChoices);
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
