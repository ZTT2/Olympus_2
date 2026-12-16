using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Compliance;
using Olympus_2.Views;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.Ui;

/// <summary>The lists of a Compliance form follow the data in a real window: they fill when the first item is added, keep the person's choice on a refresh, and never pick another site.</summary>
public class ComplianceChoiceTests
{
    private static ComboBox Combo(Window window, string name) =>
        window.GetVisualDescendants().OfType<ComboBox>().First(c => c.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(c) == name);

    private static (Window Window, HomeViewModel Home, ComplianceViewModel Page) Open(string tabTitle)
    {
        var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
        var window = new Window { Width = 2133, Height = 1200, Content = new HomeView { DataContext = home } };
        window.Show();
        PageScreenshotTests.Settle();
        home.GoToComplianceCommand.Execute(null);
        PageScreenshotTests.Settle();
        var page = Assert.IsType<ComplianceViewModel>(home.CurrentView);
        page.Show(tabTitle);
        PageScreenshotTests.Settle();
        return (window, home, page);
    }

    [AvaloniaFact]
    public void A_list_that_was_empty_fills_and_enables_when_the_first_document_is_added()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = Admin;
        var (window, home, page) = Open("Standards");
        try
        {
            var combo = Combo(window, "Document");
            Assert.False(combo.IsEnabled);
            Assert.Equal(0, combo.ItemCount);
            Assert.Contains("No document to choose yet", combo.PlaceholderText);
            using (var connection = Db.Open()) Db.Insert(connection, "INSERT INTO Resources (Title, Modality, SubType) VALUES ('ACR CT Manual', 'CT', 'Standard')");
            page.Tabs.Single(t => t.Title == "Standards").Reload();
            PageScreenshotTests.Settle();
            combo = Combo(window, "Document");
            Assert.True(combo.IsEnabled);
            Assert.Equal(1, combo.ItemCount);
        }
        finally
        {
            window.Close();
            (home.CurrentView as IDisposable)?.Dispose();
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_chosen_site_stays_on_a_refresh_and_is_emptied_when_the_page_filter_removes_it()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (north, _) = db.AddSiteAndUnit("North Clinic", "SN-1");
        var (south, _) = db.AddSiteAndUnit("South Clinic", "SN-2");
        GlobalConfig.currentUser = Admin;
        var (window, home, page) = Open("Lead aprons");
        try
        {
            var tab = page.Tabs.Single(t => t.Title == "Lead aprons");
            var field = tab.Fields.Single(f => f.Label == "Site");
            var combo = Combo(window, "Site");
            Assert.Equal(2, combo.ItemCount);
            combo.SelectedItem = "South Clinic";
            PageScreenshotTests.Settle();
            Assert.Equal("South Clinic", field.Text);
            tab.Reload();
            PageScreenshotTests.Settle();
            Assert.Equal("South Clinic", field.Text);
            Assert.Equal("South Clinic", Combo(window, "Site").SelectedItem);

            tab.Sites = new HashSet<int> { north.SiteID!.Value };
            tab.Reload();
            PageScreenshotTests.Settle();
            combo = Combo(window, "Site");
            Assert.Equal(1, combo.ItemCount);
            Assert.Equal("North Clinic", field.Text);                                // the only site left is the only choice; never the other one
            var third = db.AddSiteAndUnit("East Clinic", "SN-3").Item1.SiteID!.Value;
            tab.Sites = new HashSet<int> { north.SiteID!.Value, south.SiteID!.Value, third };
            tab.Reload();
            PageScreenshotTests.Settle();
            Combo(window, "Site").SelectedItem = "South Clinic";
            PageScreenshotTests.Settle();
            Assert.Equal("South Clinic", field.Text);
            tab.Sites = new HashSet<int> { north.SiteID!.Value, third };
            tab.Reload();
            PageScreenshotTests.Settle();
            Assert.Equal("", field.Text);
            foreach (var other in tab.Fields.Where(x => x.Label != "Site"))
            {
                if (other.IsDate) other.Date = DateTime.Today;
                else if (!other.IsChoice) other.Text = "x";
            }

            tab.SaveCommand.Execute(null);
            Assert.Equal("Choose the site.", tab.ErrorMessage);
        }
        finally
        {
            window.Close();
            (home.CurrentView as IDisposable)?.Dispose();
            GlobalConfig.currentUser = null;
        }
    }
}
