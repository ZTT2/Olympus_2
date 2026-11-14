using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The site picker as site cards (rework R1-A): one card per site the page exposes, the states drop-down and the
///     filter text narrow them, a card opens its site, and the Add Site card appears only when the page can add.
/// </summary>
public class SitePickerTests
{
    private static Sites NewSite(string name, string state, string facility) => new()
    {
        Name = name, FacilityName = facility, AddressLine1 = "1 Main St", City = "Anchorage",
        State = state, ZIP = "99501", Shortcode = name[..2].ToUpperInvariant()
    };

    /// <summary>Alpha (2 never-tested units) and Beta in Alaska / North Health, Gamma in Texas / South Health.</summary>
    private static EquipmentManagerViewModel PageWithTwoStates()
    {
        EquipmentManager.AddSite(NewSite("Alpha Clinic", "Alaska", "North Health"));
        EquipmentManager.AddSite(NewSite("Beta Clinic", "Alaska", "North Health"));
        EquipmentManager.AddSite(NewSite("Gamma Clinic", "Texas", "South Health"));
        var alpha = EquipmentManager.GetSites().Single(s => s.Name == "Alpha Clinic").SiteID;
        EquipmentManager.AddUnit(new Units { SiteID = alpha, Modality = Modalities.CT, Make = "Acme", Model = "C1", SerialNumber = "SN-1" });
        EquipmentManager.AddUnit(new Units { SiteID = alpha, Modality = Modalities.MRI, Make = "Acme", Model = "M1", SerialNumber = "SN-2" });
        return new EquipmentManagerViewModel();
    }

    private static Window Show(Control content)
    {
        var window = new Window { Width = 2200, Height = 1300, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void The_cards_are_the_sites_the_page_exposes_with_address_count_and_overdue_chip()
    {
        using var db = TestDatabase.Create();
        var page = PageWithTwoStates();

        Assert.Equal(page.SiteList.Select(s => s.SiteID!.Value).OrderBy(i => i), page.SiteCards.Select(c => c.Id).OrderBy(i => i));
        Assert.Equal(new[] { "Alpha Clinic", "Beta Clinic", "Gamma Clinic" }, page.SiteCards.Select(c => c.Name));
        var alpha = page.SiteCards.Single(c => c.Name == "Alpha Clinic");
        Assert.Equal("1 Main St, Anchorage, Alaska 99501", alpha.Address);
        Assert.Equal("2 units", alpha.CountText);
        Assert.Equal(ChipKind.Error, alpha.ChipKind);   // never tested: due now
        Assert.Equal("2 overdue", alpha.ChipText);
        Assert.Equal("0 units", page.SiteCards.Single(c => c.Name == "Beta Clinic").CountText);
        Assert.Equal(new[] { "Alaska", "Texas" }, page.SiteStates);
        Assert.Equal("3 sites", page.SiteSummaryText);
    }

    [AvaloniaFact]
    public void The_state_drop_down_and_the_filter_text_narrow_the_cards()
    {
        using var db = TestDatabase.Create();
        var page = PageWithTwoStates();

        page.SelectedSiteState = "Alaska";
        Assert.Equal(new[] { "Alpha Clinic", "Beta Clinic" }, page.SiteCards.Select(c => c.Name));
        Assert.Equal("Alaska · North Health · 2 sites", page.SiteSummaryText);
        Assert.True(page.IsFiltering);

        page.SiteFilterString = "beta";
        Assert.Equal(new[] { "Beta Clinic" }, page.SiteCards.Select(c => c.Name));

        page.SiteFilterString = "Gamma";   // in Texas: nothing left in Alaska
        Assert.Empty(page.SiteCards);
        Assert.True(page.NoSitesMatch);

        page.ClearSiteFilterCommand.Execute(null);
        Assert.Null(page.SelectedSiteState);
        Assert.Equal(3, page.SiteCards.Count);
        Assert.False(page.IsFiltering);
    }

    [AvaloniaFact]
    public void Choosing_a_state_in_the_picker_filters_the_page_and_a_card_click_opens_its_site()
    {
        using var db = TestDatabase.Create();
        var page = PageWithTwoStates();
        var view = new EquipmentManagerView { DataContext = page };
        var window = Show(view);
        try
        {
            var picker = view.GetVisualDescendants().OfType<SitePicker>().Single();
            var states = picker.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "StateBox");
            Assert.Equal(new[] { SitePicker.AllStates, "Alaska", "Texas" }, states.Items.OfType<string>());

            states.SelectedItem = "Texas";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Texas", page.SelectedSiteState);
            Assert.Equal(new[] { "Gamma Clinic" }, page.SiteCards.Select(c => c.Name));

            var card = picker.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter is SiteCard);
            card.Command!.Execute(card.CommandParameter);
            Dispatcher.UIThread.RunJobs();

            Assert.False(page.IsSitePickerOpen);
            Assert.Equal("Gamma Clinic", page.SiteName);
            Assert.True(view.GetVisualDescendants().OfType<SiteBand>().Single().IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_Add_Site_card_appears_only_when_an_add_command_is_set()
    {
        using var db = TestDatabase.Create();
        var page = PageWithTwoStates();
        var picker = new SitePicker { Cards = page.SiteCards, OpenCommand = page.OpenSiteCommand };
        var window = Show(picker);
        try
        {
            Button? AddCard() => picker.GetVisualDescendants().OfType<Button>().SingleOrDefault(b => b.Classes.Contains("AddCard"));
            Assert.Equal(3, picker.GetVisualDescendants().OfType<Button>().Count(b => b.CommandParameter is SiteCard));
            Assert.Null(AddCard());

            picker.AddCommand = page.AddNewSiteCommand;
            Dispatcher.UIThread.RunJobs();
            var add = AddCard();
            Assert.NotNull(add);
            Assert.Same(page.AddNewSiteCommand, add!.Command);
            Assert.True(add.Focusable);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_search_jump_clears_the_state_and_lands_on_the_unit_with_the_picker_closed()
    {
        using var db = TestDatabase.Create();
        var page = PageWithTwoStates();
        var alpha = page.SiteList.Single(s => s.Name == "Alpha Clinic");
        var unit = page.UnitList.First(u => u.SiteID == alpha.SiteID);
        page.SelectedSiteState = "Texas";   // Alpha is not shown

        page.Reveal(alpha.SiteID, unit.id, 1);

        Assert.Null(page.SelectedSiteState);
        Assert.False(page.IsSitePickerOpen);
        Assert.Equal("Alpha Clinic", page.SiteName);
        Assert.True(page.UnitSelected);
        Assert.Equal(1, page.SelectedUnitTabIndex);
    }
}
