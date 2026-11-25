using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Designer;

/// <summary>The suite breadcrumb belongs to the Suites tab: Releases and Test Library hide it.</summary>
public sealed class PageTabBreadcrumbTests : AdminDatabaseTests
{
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
