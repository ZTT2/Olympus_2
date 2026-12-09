using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Test Equipment page's filter and the status badge of its rows.</summary>
public class TestEquipmentListTests
{
    private static void Seed()
    {
        InstrumentManager.Save(new TestInstrument { Name = "Barracuda", Category = "Multi-function meter (kVp, dose, time, HVL)", Make = "RTI", Model = "Piranha", SerialNumber = "SN-100" });
        InstrumentManager.Save(new TestInstrument { Name = "Farmer chamber", Category = "Ion chamber", Make = "PTW", Model = "30013", SerialNumber = "ZZ-9" });
        InstrumentManager.Save(new TestInstrument { Name = "Cs-137 source", Category = TestInstrument.CheckSourceCategory });
    }

    [AvaloniaFact]
    public void The_filter_narrows_the_tree_and_drops_empty_groups()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            Seed();
            var page = new TestEquipmentViewModel();
            Assert.Equal(3, page.Groups.Count);
            Assert.False(page.Filters.HasActiveFilters);

            page.Filters.SearchText = "piranha";
            Assert.True(page.Filters.HasActiveFilters);
            var group = Assert.Single(page.Groups);
            Assert.Equal("Barracuda", Assert.Single(group.Children).Item!.Name);
            Assert.Equal(3, page.Items.Count);

            page.Filters.SearchText = "zz-9";
            Assert.Equal("Farmer chamber", Assert.Single(Assert.Single(page.Groups).Children).Item!.Name);

            page.Filters.SearchText = "ION CHAMBER";
            Assert.Equal("Farmer chamber", Assert.Single(Assert.Single(page.Groups).Children).Item!.Name);

            page.Filters.ClearAllCommand.Execute(null);
            Assert.Equal(string.Empty, page.Filters.SearchText);
            Assert.Equal(3, page.Groups.Count);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Typing_in_the_filter_keeps_a_selected_instrument_that_still_matches()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            Seed();
            var page = new TestEquipmentViewModel();
            GroupedRows.Select(page.Source, page.Groups, i => i.Name == "Barracuda");
            Assert.Equal("Barracuda", page.Selected?.Name);

            page.Filters.SearchText = "barra";

            Assert.Equal("Barracuda", page.Selected?.Name);
            Assert.Equal("Barracuda", page.Source.RowSelection!.SelectedItem?.Item?.Name);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void No_matches_is_different_from_no_instruments()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var empty = new TestEquipmentViewModel();
            empty.Filters.SearchText = "anything";
            Assert.True(empty.HasNoItems);
            Assert.False(empty.NoMatches);

            Seed();
            var page = new TestEquipmentViewModel();
            Assert.False(page.NoMatches);
            page.Filters.SearchText = "no such instrument";
            Assert.True(page.NoMatches);
            Assert.False(page.HasNoItems);
            Assert.Empty(page.Groups);

            page.Filters.ClearAllCommand.Execute(null);
            Assert.False(page.NoMatches);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Theory]
    [InlineData(-5, StatusBadgeCell.Fail)]
    [InlineData(10, StatusBadgeCell.Warning)]
    [InlineData(200, StatusBadgeCell.Pass)]
    public void The_status_badge_follows_the_calibration_state(int dueInDays, string expected)
    {
        var instrument = new TestInstrument { Name = "Meter", CalibrationDue = DateTime.Today.AddDays(dueInDays) };
        Assert.Equal(expected, TestEquipmentViewModel.StatusBadgeClass(instrument));
    }

    [Fact]
    public void The_status_badge_is_neutral_without_a_calibration_and_for_retired_instruments()
    {
        var notRecorded = new TestInstrument { Name = "Meter" };
        Assert.Equal(StatusBadgeCell.Neutral, TestEquipmentViewModel.StatusBadgeClass(notRecorded));

        var retired = new TestInstrument { Name = "Old", IsRetired = true, CalibrationDue = DateTime.Today.AddDays(-30) };
        Assert.Equal(StatusBadgeCell.Neutral, TestEquipmentViewModel.StatusBadgeClass(retired));
    }

    [AvaloniaFact]
    public void Groups_show_counts_follow_the_category_order_and_put_no_category_under_Unspecified()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            Seed();
            InstrumentManager.Save(new TestInstrument { Name = "Second chamber", Category = "Ion chamber" });
            InstrumentManager.Save(new TestInstrument { Name = "Loose item" });
            var page = new TestEquipmentViewModel();

            Assert.Equal("Unspecified (1)", page.Groups[^1].Label);
            Assert.Contains("Ion chamber (2)", page.Groups.Select(g => g.Label));
            var known = page.Groups.Select(g => g.Header).Where(h => TestInstrument.Categories.Contains(h)).ToList();
            Assert.Equal(TestInstrument.Categories.Where(known.Contains).ToList(), known);
            Assert.Equal(page.Items.Count, GroupedRows.Items(page.Groups).Count());
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_selection_survives_a_reload_and_a_filter()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            Seed();
            var page = new TestEquipmentViewModel();
            GroupedRows.Select(page.Source, page.Groups, i => i.Name == "Farmer chamber");
            Assert.Equal("Farmer chamber", page.Selected?.Name);

            page.RefreshCommand.Execute(null);
            Assert.Equal("Farmer chamber", page.Selected?.Name);

            page.Filters.SearchText = "Farmer";
            Assert.Equal("Farmer chamber", page.Selected?.Name);
            page.Filters.SearchText = "Barracuda";
            Assert.Null(page.Selected);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Test_Equipment_keeps_its_rows_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            Seed();
            var page = new TestEquipmentViewModel();
            Assert.Equal(3, page.Items.Count);
            Assert.False(page.Loading.HasError);

            db.RenameTable("TestInstruments", "TestInstruments_x");
            page.RefreshCommand.Execute(null);

            Assert.Equal(3, page.Items.Count);
            Assert.Equal(3, page.Groups.Count);
            Assert.True(page.Loading.HasError);

            db.RenameTable("TestInstruments_x", "TestInstruments");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal(3, page.Items.Count);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Test_Equipment_retry_keeps_the_instrument_chosen_after_the_failure()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            Seed();
            var page = new TestEquipmentViewModel();
            page.Selected = page.Items[0];

            db.RenameTable("TestInstruments", "TestInstruments_x");
            page.RefreshCommand.Execute(null);
            Assert.True(page.Loading.HasError);
            var chosen = page.Items[1];
            page.Selected = chosen;   // the user moves on while the banner shows

            db.RenameTable("TestInstruments_x", "TestInstruments");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal(chosen.Id, page.Selected?.Id);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Test_Equipment_view_shows_the_load_error_banner_only_after_a_failed_load()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            Seed();
            var page = new TestEquipmentViewModel();
            var window = TestWindows.Show(new TestEquipmentView { DataContext = page }, 1600, 900);

            var banner = window.GetVisualDescendants().OfType<LoadErrorBanner>().Single();
            var callout = banner.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Surface");   // the Banner's surface
            Assert.False(callout.IsVisible);
            Assert.Equal(0, banner.DesiredSize.Height);   // and it takes no room from the page (DesiredSize counts a margin)

            db.RenameTable("TestInstruments", "TestInstruments_x");
            page.RefreshCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.True(callout.IsVisible);
            Assert.NotNull(page.Loading.Error);
            Assert.Contains(callout.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == page.Loading.Error);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
