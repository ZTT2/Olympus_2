using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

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
        GlobalConfig.currentUser = new UserManager().GetUsers().Single(u => u.Username == "Admin");
        try
        {
            Seed();
            var page = new TestEquipmentViewModel();
            Assert.Equal(3, page.Groups.Count);
            Assert.False(page.IsFiltering);

            page.FilterText = "piranha";
            Assert.True(page.IsFiltering);
            var group = Assert.Single(page.Groups);
            Assert.Equal("Barracuda", Assert.Single(group.Children).Name);
            Assert.Equal(3, page.Items.Count);

            page.FilterText = "zz-9";
            Assert.Equal("Farmer chamber", Assert.Single(Assert.Single(page.Groups).Children).Name);

            page.FilterText = "ION CHAMBER";
            Assert.Equal("Farmer chamber", Assert.Single(Assert.Single(page.Groups).Children).Name);

            page.ClearFilterCommand.Execute(null);
            Assert.Equal(string.Empty, page.FilterText);
            Assert.Equal(3, page.Groups.Count);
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
        GlobalConfig.currentUser = new UserManager().GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var empty = new TestEquipmentViewModel { FilterText = "anything" };
            Assert.True(empty.HasNoItems);
            Assert.False(empty.NoMatches);

            Seed();
            var page = new TestEquipmentViewModel();
            Assert.False(page.NoMatches);
            page.FilterText = "no such instrument";
            Assert.True(page.NoMatches);
            Assert.False(page.HasNoItems);
            Assert.Empty(page.Groups);

            page.ClearFilterCommand.Execute(null);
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
        Assert.Equal(expected, new TestEquipmentTreeRow(instrument.Name, instrument).StatusBadgeClass);
    }

    [Fact]
    public void The_status_badge_is_neutral_without_a_calibration_and_for_retired_instruments()
    {
        var notRecorded = new TestInstrument { Name = "Meter" };
        Assert.Equal(StatusBadgeCell.Neutral, new TestEquipmentTreeRow(notRecorded.Name, notRecorded).StatusBadgeClass);

        var retired = new TestInstrument { Name = "Old", IsRetired = true, CalibrationDue = DateTime.Today.AddDays(-30) };
        Assert.Equal(StatusBadgeCell.Neutral, new TestEquipmentTreeRow(retired.Name, retired).StatusBadgeClass);
    }

    [Fact]
    public void A_category_header_row_has_no_status_badge()
    {
        var header = new TestEquipmentTreeRow("Ion chamber");
        Assert.Null(header.StatusBadgeClass);
        Assert.Equal(string.Empty, header.StatusText);
    }
}
