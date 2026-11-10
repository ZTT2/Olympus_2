using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Every page the sidebar can open must construct without throwing. TreeDataGrid parses its column lambdas when the
/// page is built, so a column the binding parser can't handle (for example a method call on an int or DateTime,
/// such as <c>r => r.Days.ToString()</c>) only fails at the moment the user clicks the page.
/// </summary>
public class PageOpeningTests
{
    public static TheoryData<string> Pages => new()
    {
        nameof(DashboardViewModel), nameof(EquipmentManagerViewModel), nameof(ResourceViewModel), nameof(ShieldingViewModel),
        nameof(AdminViewModel), nameof(SettingsViewModel), nameof(ClientReportViewerViewModel), nameof(TestEquipmentViewModel),
        nameof(QualityControlViewModel), nameof(DosimetryViewModel), nameof(FollowUpsViewModel), nameof(UnitTestingViewModel), nameof(DicomViewerViewModel),
        nameof(TestSuitesViewModel), nameof(ReportTemplatesViewModel),
    };

    private static object Open(string page) => page switch
    {
        nameof(DashboardViewModel) => new DashboardViewModel(),
        nameof(EquipmentManagerViewModel) => new EquipmentManagerViewModel(),
        nameof(ResourceViewModel) => new ResourceViewModel(),
        nameof(ShieldingViewModel) => new ShieldingViewModel(),
        nameof(AdminViewModel) => new AdminViewModel(),
        nameof(SettingsViewModel) => new SettingsViewModel(),
        nameof(ClientReportViewerViewModel) => new ClientReportViewerViewModel(),
        nameof(TestEquipmentViewModel) => new TestEquipmentViewModel(),
        nameof(QualityControlViewModel) => new QualityControlViewModel(),
        nameof(DosimetryViewModel) => new DosimetryViewModel(),
        nameof(FollowUpsViewModel) => new FollowUpsViewModel(),
        nameof(DicomViewerViewModel) => new DicomViewerViewModel(),
        nameof(TestSuitesViewModel) => new TestSuitesViewModel(),
        nameof(ReportTemplatesViewModel) => new ReportTemplatesViewModel(),
        nameof(UnitTestingViewModel) => new UnitTestingViewModel(new DialogManager(), false, (_, _, _) => { }),
        _ => throw new ArgumentOutOfRangeException(nameof(page), page, null),
    };

    [AvaloniaTheory]
    [MemberData(nameof(Pages))]
    public void Every_page_opens_without_an_error(string page)
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            Assert.NotNull(Open(page));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
