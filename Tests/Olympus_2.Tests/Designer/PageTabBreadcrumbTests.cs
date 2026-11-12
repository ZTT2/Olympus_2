using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The suite breadcrumb belongs to the Suites tab: Releases and Test Library hide it.</summary>
public sealed class PageTabBreadcrumbTests : IDisposable
{
    private readonly TestDatabase _db;

    public PageTabBreadcrumbTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    [AvaloniaFact]
    public void Only_the_Suites_tab_counts_as_the_suites_tab()
    {
        var page = new TestSuitesViewModel();
        Assert.True(page.IsSuitesTab);

        page.PageTab = 1;
        Assert.False(page.IsSuitesTab);

        page.PageTab = 2;
        Assert.False(page.IsSuitesTab);

        page.PageTab = 0;
        Assert.True(page.IsSuitesTab);
        page.Dispose();
    }
}
