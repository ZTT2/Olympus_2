using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The seed banner: hidden when all is well, shows a failure or the fallbacks, Try Again re-runs the seed.</summary>
public sealed class SuiteSeedBannerTests : IDisposable
{
    private readonly TestDatabase _db;

    public SuiteSeedBannerTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        SuiteSeeder.ResetState();
        _db.Dispose();
    }

    private static void SetSetting(string key, string value)
    {
        using var connection = Db.Open();
        AppSettings.Set(connection, key, value);
    }

    [AvaloniaFact]
    public void Banner_IsHidden_WhenNothingToSay()
    {
        var vm = new SuiteSeedBannerViewModel();
        Assert.False(vm.IsVisible);
    }

    [AvaloniaFact]
    public void Banner_ShowsFailure_AndTryAgainRefreshes()
    {
        SetSetting(AppSettings.SuiteSeedLastError, "disk full");
        var vm = new SuiteSeedBannerViewModel(_ =>
        {
            using var connection = Db.Open();
            AppSettings.Remove(connection, AppSettings.SuiteSeedLastError);
            return new SeedResult(SeedOutcome.Seeded);
        });
        Assert.True(vm.IsVisible);
        Assert.Contains("disk full", vm.Message);
        Assert.True(vm.CanTryAgain);

        vm.TryAgainCommand.Execute(null);
        Assert.False(vm.IsVisible);
    }

    [AvaloniaFact]
    public void Banner_ListsFallbacks_WithoutTryAgain()
    {
        SetSetting(AppSettings.SuiteSeedFallbacks, "CT|MRI");
        var vm = new SuiteSeedBannerViewModel();
        Assert.True(vm.IsVisible);
        Assert.Contains("CT, MRI", vm.Message);
        Assert.False(vm.CanTryAgain);
    }
}
