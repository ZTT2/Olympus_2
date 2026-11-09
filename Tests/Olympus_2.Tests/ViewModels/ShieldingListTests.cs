using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

public class ShieldingListTests
{
    [AvaloniaFact]
    public void HasNoSites_is_true_for_an_empty_database_and_false_with_a_site()
    {
        using (var db = TestDatabase.Create())
            Assert.True(new ShieldingViewModel().HasNoSites);

        using (var db = TestDatabase.Create())
        {
            db.AddSiteAndUnit("Site", "SN-1");
            Assert.False(new ShieldingViewModel().HasNoSites);
        }
    }

    [AvaloniaFact]
    public void Clear_filter_command_shows_the_sites_again()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Site", "SN-1");
        var vm = new ShieldingViewModel();

        vm.SiteFilterString = "no such site anywhere";
        Assert.True(vm.NoSitesMatch);
        Assert.False(vm.HasNoSites);

        vm.ClearSiteFilterCommand.Execute(null);
        Assert.False(vm.NoSitesMatch);
        Assert.Equal(string.Empty, vm.SiteFilterString);
    }

    [Theory]
    [InlineData("Approved", StatusBadgeCell.Accent)]
    [InlineData("approved", StatusBadgeCell.Accent)]
    [InlineData("Draft", StatusBadgeCell.Neutral)]
    [InlineData("", StatusBadgeCell.Neutral)]
    [InlineData(null, StatusBadgeCell.Neutral)]
    public void Design_status_badge_is_accent_only_when_approved(string? status, string expected)
    {
        Assert.Equal(expected, ShieldingViewModel.DesignStatusBadgeClass(status));
        Assert.Equal(status == "Approved" || status == "approved", ShieldingViewModel.IsApprovedStatus(status));
    }

    [AvaloniaFact]
    public void Verification_shortcuts_do_nothing_without_a_selection_or_barriers()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Site", "SN-1");
        var vm = new ShieldingViewModel();

        Assert.False(vm.HasDesignBarriers);
        Assert.False(vm.CanDeleteVerification);
        vm.NewVerificationCommand.Execute(null);
        vm.DeleteVerificationCommand.Execute(null);
        Assert.False(vm.VerificationSelected);
    }
}
